using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;

namespace Ampm2.Sys;

/// <summary>
/// Which TCP ports each process is listening on (pid -> ports). Used to show "this app serves on :5175"
/// for dev servers (npm run dev, php artisan serve, ...) whose port is only known once they are up.
/// Windows reads the kernel's TCP table directly (no child process); macOS/Linux asks lsof, cached for a few seconds.
/// </summary>
public static class ListeningPorts
{
    private static Dictionary<int, List<int>> _cache = new();
    private static DateTime _cacheAt;

    public static Dictionary<int, List<int>> Snapshot()
    {
        try
        {
            if (OperatingSystem.IsWindows()) return Windows();
            var now = DateTime.UtcNow;
            if ((now - _cacheAt).TotalSeconds < 4) return _cache;
            _cache = Unix();
            _cacheAt = now;
            return _cache;
        }
        catch { return new Dictionary<int, List<int>>(); }
    }

    /// <summary>"5175" / "5175, 5176" / "5175, 5176 +2": at most <paramref name="max"/> ports are spelled out.</summary>
    public static string Format(IReadOnlyList<int>? ports, int max = 3)
    {
        if (ports == null || ports.Count == 0) return "";
        var sb = new StringBuilder();
        for (int i = 0; i < ports.Count && i < max; i++)
        {
            if (i > 0) sb.Append(", ");
            sb.Append(':').Append(ports[i].ToString(CultureInfo.InvariantCulture));
        }
        if (ports.Count > max) sb.Append(" +").Append(ports.Count - max);
        return sb.ToString();
    }

    private static void Add(Dictionary<int, List<int>> map, int pid, int port)
    {
        if (pid <= 0 || port <= 0 || port > 65535) return;
        if (!map.TryGetValue(pid, out var l)) map[pid] = l = new List<int>(2);
        if (!l.Contains(port)) l.Add(port);
    }

    // ---------------- Windows ----------------

    [DllImport("iphlpapi.dll", SetLastError = true)]
    private static extern uint GetExtendedTcpTable(IntPtr table, ref int size, bool sort, int af, int tableClass, uint reserved);

    private const int TcpTableOwnerPidListener = 3;

    private static Dictionary<int, List<int>> Windows()
    {
        var map = new Dictionary<int, List<int>>();
        ReadTable(map, 2, rowSize: 24, portOffset: 8, pidOffset: 20);      // AF_INET:  MIB_TCPROW_OWNER_PID
        ReadTable(map, 23, rowSize: 56, portOffset: 20, pidOffset: 52);    // AF_INET6: MIB_TCP6ROW_OWNER_PID
        foreach (var l in map.Values) l.Sort();
        return map;
    }

    private static void ReadTable(Dictionary<int, List<int>> map, int af, int rowSize, int portOffset, int pidOffset)
    {
        int size = 0;
        GetExtendedTcpTable(IntPtr.Zero, ref size, false, af, TcpTableOwnerPidListener, 0);
        for (int attempt = 0; attempt < 3 && size > 0; attempt++)
        {
            var buf = Marshal.AllocHGlobal(size);
            try
            {
                uint rc = GetExtendedTcpTable(buf, ref size, false, af, TcpTableOwnerPidListener, 0);
                if (rc == 122) { size += 4096; continue; }   // ERROR_INSUFFICIENT_BUFFER: the table grew between the calls
                if (rc != 0) return;
                int n = Marshal.ReadInt32(buf);
                for (int i = 0; i < n; i++)
                {
                    var row = IntPtr.Add(buf, 4 + i * rowSize);
                    int rawPort = Marshal.ReadInt32(row, portOffset);
                    int port = ((rawPort & 0xFF) << 8) | ((rawPort >> 8) & 0xFF);   // network byte order
                    Add(map, Marshal.ReadInt32(row, pidOffset), port);
                }
                return;
            }
            finally { Marshal.FreeHGlobal(buf); }
        }
    }

    // ---------------- macOS / Linux ----------------

    private static Dictionary<int, List<int>> Unix()
    {
        var map = new Dictionary<int, List<int>>();
        var psi = new ProcessStartInfo(ResolveLsof())
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
        };
        foreach (var a in new[] { "-nP", "-iTCP", "-sTCP:LISTEN", "-Fpn" }) psi.ArgumentList.Add(a);
        psi.Environment["LC_ALL"] = "C";
        using var p = Process.Start(psi);
        if (p == null) return map;
        int pid = 0;
        string? line;
        while ((line = p.StandardOutput.ReadLine()) != null)
        {
            if (line.Length < 2) continue;
            if (line[0] == 'p') { int.TryParse(line.AsSpan(1), out pid); }
            else if (line[0] == 'n') ParseName(map, pid, line.Substring(1));
        }
        if (!p.WaitForExit(3000)) { try { p.Kill(); } catch { } }
        foreach (var l in map.Values) l.Sort();
        return map;
    }

    /// <summary>lsof -Fn name: "*:5173", "127.0.0.1:5173", "[::1]:5173".</summary>
    public static void ParseName(Dictionary<int, List<int>> map, int pid, string name)
    {
        int c = name.LastIndexOf(':');
        if (c < 0) return;
        if (int.TryParse(name.AsSpan(c + 1), NumberStyles.None, CultureInfo.InvariantCulture, out var port)) Add(map, pid, port);
    }

    private static string ResolveLsof()
    {
        foreach (var p in new[] { "/usr/sbin/lsof", "/usr/bin/lsof" })
            if (System.IO.File.Exists(p)) return p;
        return "lsof";
    }
}
