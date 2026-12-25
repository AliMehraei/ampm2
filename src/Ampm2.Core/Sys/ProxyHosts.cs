using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Ampm2.Sys;

/// <summary>One address that a local web server forwards to a port: "salestoolui-m.localhost" -> 127.0.0.1:5183.</summary>
public readonly record struct ProxyHost(string Host, bool Https);

/// <summary>A clickable chip on an app row: a listening port (":5183") or a proxied address ("salestoolui-m.localhost").</summary>
public sealed record PortChip(string Label, string Url, string Tip, bool IsHost, bool IsMore = false, string Extra = "")
{
    public bool IsPort => !IsHost && !IsMore;

    /// <summary>The "+N" chip's dropdown: every address of the app as (name, url), read from <see cref="Extra"/> ("name\turl" per line).</summary>
    public List<(string Name, string Url)> Choices()
    {
        var list = new List<(string, string)>();
        foreach (var line in Extra.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            var p = line.Split('\t');
            if (p.Length == 2) list.Add((p[0], p[1]));
        }
        return list;
    }
}

/// <summary>
/// Finds the hostnames a local reverse proxy maps to a port, by reading the proxy's own config files:
/// Apache (WAMP, XAMPP, Laragon, Homebrew, macOS), nginx (Herd, Valet, Laragon, Homebrew, standalone) and Caddy.
/// Nothing is executed and nothing is changed; only forwarding to this machine (localhost / 127.0.0.1 / ::1) counts.
/// </summary>
public static class ProxyHosts
{
    private static Dictionary<int, List<ProxyHost>> _cache = new();
    private static DateTime _cacheAt;
    private const int MaxHostChips = 1;
    private const int MaxFiles = 300;
    private const long MaxFileBytes = 2_000_000;

    public static Dictionary<int, List<ProxyHost>> Snapshot()
    {
        var now = DateTime.UtcNow;
        if ((now - _cacheAt).TotalSeconds < 20) return _cache;
        _cacheAt = now;
        try { _cache = Read(Directories(), ExtraFiles()); }
        catch { _cache = new Dictionary<int, List<ProxyHost>>(); }
        return _cache;
    }

    /// <summary>The chips of one app: its ports, then the proxied addresses that lead to them.</summary>
    public static List<PortChip> Chips(IReadOnlyList<int>? ports) => Chips(ports, Snapshot());

    public static List<PortChip> Chips(IReadOnlyList<int>? ports, Dictionary<int, List<ProxyHost>> proxies)
    {
        var chips = new List<PortChip>();
        if (ports == null) return chips;
        foreach (var port in ports)
            chips.Add(new PortChip(":" + port, "http://localhost:" + port, "Open http://localhost:" + port, false));
        // One app can sit behind many names (Herd / Valet serve every alias and "www." twin): show the plainest one
        // as a chip and fold the rest into a "+N" chip, so a row never grows wider than its column.
        var found = new List<(ProxyHost h, int port)>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var port in ports)
        {
            if (!proxies.TryGetValue(port, out var hosts)) continue;
            foreach (var h in hosts) if (seen.Add(h.Host)) found.Add((h, port));
        }
        var ordered = found
            .OrderBy(f => f.h.Host.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? 1 : 0)
            .ThenBy(f => f.h.Host.Length)
            .ThenBy(f => f.h.Host, StringComparer.OrdinalIgnoreCase)
            .ToList();
        for (int i = 0; i < ordered.Count && i < MaxHostChips; i++)
        {
            var (h, port) = ordered[i];
            chips.Add(new PortChip(h.Host, (h.Https ? "https://" : "http://") + h.Host, $"Open {(h.Https ? "https" : "http")}://{h.Host} (forwarded to :{port})", true));
        }
        if (ordered.Count > MaxHostChips)
        {
            int rest = ordered.Count - MaxHostChips;
            // the dropdown lists every address, the one shown on the row included
            var extra = string.Join("\n", ordered.Select(f => f.h.Host + "\t" + (f.h.Https ? "https://" : "http://") + f.h.Host));
            chips.Add(new PortChip("+" + rest, "", $"Show all {ordered.Count} addresses", false, true, extra));
        }
        return chips;
    }

    // ---------------- where the configs live ----------------

    private static IEnumerable<string> Directories()
    {
        var dirs = new List<string>();
        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (OperatingSystem.IsWindows())
        {
            foreach (var wamp in Glob(@"C:\wamp64\bin\apache", "apache*")) { dirs.Add(Path.Combine(wamp, "conf", "extra")); dirs.Add(Path.Combine(wamp, "conf")); }
            foreach (var wamp in Glob(@"C:\wamp\bin\apache", "apache*")) { dirs.Add(Path.Combine(wamp, "conf", "extra")); dirs.Add(Path.Combine(wamp, "conf")); }
            dirs.Add(@"C:\xampp\apache\conf\extra");
            dirs.Add(@"C:\laragon\etc\apache2\sites-enabled"); dirs.Add(@"C:\laragon\etc\apache2\auto");
            dirs.Add(@"C:\laragon\etc\nginx\sites-enabled"); dirs.Add(@"C:\laragon\etc\nginx");
            dirs.Add(Path.Combine(home, ".config", "herd", "config", "valet", "Nginx"));
            dirs.Add(Path.Combine(home, ".config", "herd", "config", "nginx"));
            dirs.Add(@"C:\nginx\conf"); dirs.Add(@"C:\nginx\conf\sites-enabled"); dirs.Add(@"C:\nginx\conf\conf.d");
            dirs.Add(@"C:\Caddy");
        }
        else
        {
            dirs.Add(Path.Combine(home, "Library", "Application Support", "Herd", "config", "valet", "Nginx"));
            dirs.Add(Path.Combine(home, ".config", "herd", "config", "valet", "Nginx"));
            dirs.Add(Path.Combine(home, ".config", "valet", "Nginx"));
            dirs.Add(Path.Combine(home, ".valet", "Nginx"));
            foreach (var root in new[] { "/opt/homebrew/etc/nginx", "/usr/local/etc/nginx", "/etc/nginx" })
            { dirs.Add(root); dirs.Add(root + "/servers"); dirs.Add(root + "/conf.d"); dirs.Add(root + "/sites-enabled"); }
            foreach (var root in new[] { "/opt/homebrew/etc/httpd", "/usr/local/etc/httpd", "/etc/apache2", "/etc/httpd" })
            { dirs.Add(root); dirs.Add(root + "/extra"); dirs.Add(root + "/other"); dirs.Add(root + "/sites-enabled"); dirs.Add(root + "/conf.d"); }
            dirs.Add("/Applications/XAMPP/xamppfiles/etc/extra");
        }
        return dirs;
    }

    private static IEnumerable<string> ExtraFiles()
    {
        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (OperatingSystem.IsWindows()) return new[] { @"C:\Caddy\Caddyfile", Path.Combine(home, "Caddyfile") };
        return new[] { "/opt/homebrew/etc/Caddyfile", "/usr/local/etc/Caddyfile", "/etc/caddy/Caddyfile", Path.Combine(home, "Caddyfile") };
    }

    private static IEnumerable<string> Glob(string dir, string pattern)
    {
        try { return Directory.Exists(dir) ? Directory.GetDirectories(dir, pattern) : Array.Empty<string>(); }
        catch { return Array.Empty<string>(); }
    }

    /// <summary>Reads every config file in the given folders (one level, no subfolders) plus the single files.</summary>
    public static Dictionary<int, List<ProxyHost>> Read(IEnumerable<string> dirs, IEnumerable<string> files)
    {
        var map = new Dictionary<int, List<ProxyHost>>();
        var paths = new List<string>();
        foreach (var d in dirs.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            try
            {
                if (!Directory.Exists(d)) continue;
                foreach (var f in Directory.EnumerateFiles(d)) { paths.Add(f); if (paths.Count >= MaxFiles) break; }
            }
            catch { }
        }
        paths.AddRange(files);
        foreach (var path in paths.Distinct(StringComparer.OrdinalIgnoreCase).Take(MaxFiles))
        {
            try
            {
                var fi = new FileInfo(path);
                if (!fi.Exists || fi.Length > MaxFileBytes) continue;
                string ext = fi.Extension.ToLowerInvariant();
                if (ext is ".exe" or ".dll" or ".so" or ".log" or ".pem" or ".crt" or ".key" or ".zip" or ".gz" or ".png" or ".ico") continue;
                var text = File.ReadAllText(path, Encoding.UTF8);
                Parse(text, map);
            }
            catch { }
        }
        return map;
    }

    // ---------------- parsing ----------------

    private static readonly Regex LocalTarget = new(@"(?<scheme>https?|wss?)://(?:localhost|127\.0\.0\.1|\[::1\]|0\.0\.0\.0)(?::(?<port>\d+))?", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static void Add(Dictionary<int, List<ProxyHost>> map, int port, string host, bool https)
    {
        host = host.Trim().Trim('"', '\'', ';', ',');
        if (port <= 0 || port > 65535 || host.Length == 0 || host.Contains('*') || host.Contains('$') || host.Contains('~') || host == "_" || host.StartsWith("http", StringComparison.OrdinalIgnoreCase)) return;
        if (!map.TryGetValue(port, out var l)) map[port] = l = new List<ProxyHost>();
        if (!l.Any(h => h.Host.Equals(host, StringComparison.OrdinalIgnoreCase))) l.Add(new ProxyHost(host, https));
    }

    /// <summary>Detects the config flavour from its text and adds every host -> local port it finds.</summary>
    public static void Parse(string text, Dictionary<int, List<ProxyHost>> map)
    {
        if (text.Contains("<VirtualHost", StringComparison.OrdinalIgnoreCase)) ParseApache(text, map);
        if (Regex.IsMatch(text, @"(^|\s)server\s*\{", RegexOptions.Multiline) && text.Contains("proxy_pass")) ParseNginx(text, map);
        if (text.Contains("reverse_proxy")) ParseCaddy(text, map);
    }

    private static string[] Lines(string text) => text.Replace("\r\n", "\n").Split('\n');

    private static void ParseApache(string text, Dictionary<int, List<ProxyHost>> map)
    {
        var names = new List<string>(); var ports = new SortedSet<int>(); bool inside = false, https = false;
        foreach (var raw in Lines(text))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line[0] == '#') continue;
            if (line.StartsWith("<VirtualHost", StringComparison.OrdinalIgnoreCase)) { inside = true; names.Clear(); ports.Clear(); https = line.Contains(":443"); continue; }
            if (!inside) continue;
            if (line.StartsWith("</VirtualHost", StringComparison.OrdinalIgnoreCase))
            {
                foreach (var p in ports) foreach (var n in names) Add(map, p, n, https);
                inside = false; continue;
            }
            var parts = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length >= 2 && parts[0].Equals("ServerName", StringComparison.OrdinalIgnoreCase)) names.Add(StripPort(parts[1]));
            else if (parts.Length >= 2 && parts[0].Equals("ServerAlias", StringComparison.OrdinalIgnoreCase)) names.AddRange(parts.Skip(1).Select(StripPort));
            else if (parts.Length >= 2 && parts[0].Equals("SSLEngine", StringComparison.OrdinalIgnoreCase) && parts[1].Equals("on", StringComparison.OrdinalIgnoreCase)) https = true;
            else if (parts[0].StartsWith("ProxyPass", StringComparison.OrdinalIgnoreCase) && !parts[0].StartsWith("ProxyPassReverse", StringComparison.OrdinalIgnoreCase)
                     || parts[0].Equals("RewriteRule", StringComparison.OrdinalIgnoreCase))
            {
                var m = LocalTarget.Match(line);
                if (m.Success && int.TryParse(m.Groups["port"].Value, out var port)) ports.Add(port);
                else if (m.Success) ports.Add(m.Groups["scheme"].Value.EndsWith('s') ? 443 : 80);
            }
        }
    }

    private static string StripPort(string s)
    {
        int c = s.LastIndexOf(':');
        return c > 0 && s.IndexOf(']') < 0 && int.TryParse(s.AsSpan(c + 1), out _) ? s[..c] : s;
    }

    private static readonly Regex NginxServerName = new(@"\bserver_name\s+([^;]+);", RegexOptions.Compiled);
    private static readonly Regex NginxListen = new(@"\blisten\s+([^;]+);", RegexOptions.Compiled);
    private static readonly Regex NginxProxyPass = new(@"\bproxy_pass\s+([^;\s]+)\s*;", RegexOptions.Compiled);

    private static void ParseNginx(string text, Dictionary<int, List<ProxyHost>> map)
    {
        int depth = 0, serverDepth = -1; var names = new List<string>(); var ports = new SortedSet<int>(); bool https = false;
        foreach (var raw in Lines(text))
        {
            var line = raw; int h = line.IndexOf('#'); if (h >= 0) line = line[..h];
            line = line.Trim();
            if (line.Length == 0) continue;
            if (serverDepth < 0 && Regex.IsMatch(line, @"^server\s*\{")) { serverDepth = depth; names.Clear(); ports.Clear(); https = false; }
            if (serverDepth >= 0)
            {
                // directives are read from the whole line, so "location / { proxy_pass http://127.0.0.1:3000; }" works too
                foreach (Match m in NginxServerName.Matches(line)) names.AddRange(m.Groups[1].Value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
                foreach (Match m in NginxListen.Matches(line))
                {
                    var v = m.Groups[1].Value;
                    if (v.Contains("ssl") || Regex.IsMatch(v, @"(^|:)443(\s|$)")) https = true;
                }
                foreach (Match m in NginxProxyPass.Matches(line))
                {
                    var target = m.Groups[1].Value;
                    var lt = LocalTarget.Match(target);
                    if (lt.Success && !target.Contains('$') && int.TryParse(lt.Groups["port"].Value, out var port)) ports.Add(port);
                }
            }
            foreach (char c in line) { if (c == '{') depth++; else if (c == '}') depth--; }
            if (serverDepth >= 0 && depth <= serverDepth)
            {
                foreach (var p in ports) foreach (var n in names) Add(map, p, n, https);
                serverDepth = -1;
            }
        }
    }

    private static void ParseCaddy(string text, Dictionary<int, List<ProxyHost>> map)
    {
        int depth = 0; var hosts = new List<(string host, bool https)>(); var ports = new SortedSet<int>(); int siteDepth = -1;
        foreach (var raw in Lines(text))
        {
            var line = raw; int hh = line.IndexOf('#'); if (hh >= 0) line = line[..hh];
            line = line.Trim();
            if (line.Length == 0) continue;
            if (siteDepth < 0 && depth == 0 && line.EndsWith('{') && line.Length > 1)
            {
                siteDepth = 0; hosts.Clear(); ports.Clear();
                foreach (var a in line.TrimEnd('{').Split(new[] { ',', ' ' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    var s = a.Trim(); bool https = s.StartsWith("https://", StringComparison.OrdinalIgnoreCase);
                    s = Regex.Replace(s, @"^https?://", "", RegexOptions.IgnoreCase);
                    s = StripPort(s);
                    if (s.Length > 0 && !s.StartsWith(':')) hosts.Add((s, !a.StartsWith("http://", StringComparison.OrdinalIgnoreCase)));
                }
            }
            else if (siteDepth >= 0 && line.StartsWith("reverse_proxy", StringComparison.OrdinalIgnoreCase))
            {
                foreach (Match m in Regex.Matches(line, @"(?:localhost|127\.0\.0\.1|\[::1\])?:(\d+)", RegexOptions.IgnoreCase))
                    if (int.TryParse(m.Groups[1].Value, out var port)) ports.Add(port);
            }
            foreach (char c in line) { if (c == '{') depth++; else if (c == '}') depth--; }
            if (siteDepth >= 0 && depth == 0)
            {
                foreach (var p in ports) foreach (var (host, https) in hosts) Add(map, p, host, https);
                siteDepth = -1;
            }
        }
    }
}
