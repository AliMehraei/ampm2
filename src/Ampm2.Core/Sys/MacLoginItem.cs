using System;
using System.IO;
using System.Security;
using System.Text;

namespace Ampm2.Sys;

/// <summary>
/// macOS "Open ampm2 at login": a per-user LaunchAgent, ~/Library/LaunchAgents/&lt;bundle id&gt;[.&lt;profile&gt;].plist,
/// that runs <c>/usr/bin/open -a &lt;ampm2.app&gt; --args --autostart</c> once at login (RunAtLoad).
/// Going through <c>open</c> lets LaunchServices start the app: one instance only (an ampm2 that already runs is just
/// activated), and the job ends as soon as <c>open</c> returns, so launchd never owns or restarts ampm2. The plist names
/// the bundle by its path, so it keeps working after the in-app updater swaps a new ampm2.app in at the same place.
/// </summary>
public static class MacLoginItem
{
    /// <summary>CFBundleIdentifier of ampm2.app (tools/mac-bundle.py).</summary>
    public const string BundleId = "com.alimehraei.ampm2";

    /// <summary>The argument the login item passes: start hidden, menu bar icon only.</summary>
    public const string AutostartArg = "--autostart";

    private static string? ProfileName => Environment.GetEnvironmentVariable("AMPM2_PROFILE") is { Length: > 0 } p ? p : null;

    /// <summary>launchd label: the bundle id, plus ".&lt;profile&gt;" for a test profile so it never replaces the real one.</summary>
    public static string Label => LabelFor(ProfileName);

    public static string LabelFor(string? profile)
    {
        if (string.IsNullOrEmpty(profile)) return BundleId;
        var sb = new StringBuilder();
        foreach (var ch in profile) sb.Append(char.IsAsciiLetterOrDigit(ch) || ch is '-' or '_' ? ch : '-');
        return BundleId + "." + sb;
    }

    public static string PlistPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
        "Library", "LaunchAgents", Label + ".plist");

    /// <summary>The running ampm2.app, or null when ampm2 does not run from an app bundle (a test run on Windows, a dev build).</summary>
    public static string? CurrentBundle => OperatingSystem.IsMacOS() ? BundleFromBaseDirectory(AppContext.BaseDirectory) : null;

    /// <summary>".../ampm2.app/Contents/MacOS/" → ".../ampm2.app"; null when the folder is not inside an .app bundle.</summary>
    public static string? BundleFromBaseDirectory(string? baseDir)
    {
        if (string.IsNullOrEmpty(baseDir)) return null;
        var dir = baseDir.Replace('\\', '/').TrimEnd('/');
        const string tail = "/Contents/MacOS";
        if (!dir.EndsWith(tail, StringComparison.Ordinal)) return null;
        var app = dir[..^tail.Length];
        return app.EndsWith(".app", StringComparison.OrdinalIgnoreCase) && app.Length > 4 ? app : null;
    }

    /// <summary>The LaunchAgent's text. Pure, so the self-test can check it.</summary>
    public static string BuildPlist(string label, string appPath, string? profile)
    {
        static string X(string s) => SecurityElement.Escape(s) ?? "";
        var sb = new StringBuilder();
        sb.Append("<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n");
        sb.Append("<!DOCTYPE plist PUBLIC \"-//Apple//DTD PLIST 1.0//EN\" \"http://www.apple.com/DTDs/PropertyList-1.0.dtd\">\n");
        sb.Append("<plist version=\"1.0\">\n<dict>\n");
        sb.Append($"    <key>Label</key><string>{X(label)}</string>\n");
        sb.Append("    <key>ProgramArguments</key>\n    <array>\n");
        sb.Append("        <string>/usr/bin/open</string>\n");
        if (!string.IsNullOrEmpty(profile))
        {
            // the app is started by LaunchServices, so the profile has to travel through open
            sb.Append("        <string>--env</string>\n");
            sb.Append($"        <string>AMPM2_PROFILE={X(profile)}</string>\n");
        }
        sb.Append("        <string>-a</string>\n");
        sb.Append($"        <string>{X(appPath)}</string>\n");
        sb.Append("        <string>--args</string>\n");
        sb.Append($"        <string>{AutostartArg}</string>\n");
        sb.Append("    </array>\n");
        sb.Append("    <key>RunAtLoad</key><true/>\n");
        sb.Append("    <key>LimitLoadToSessionType</key><string>Aqua</string>\n");
        sb.Append("    <key>ProcessType</key><string>Interactive</string>\n");
        sb.Append("</dict>\n</plist>\n");
        return sb.ToString();
    }

    /// <summary>True when a LaunchAgent's text starts the given bundle with --autostart.</summary>
    public static bool PointsAt(string? plistText, string appPath) =>
        plistText != null
        && plistText.Contains($"<string>{SecurityElement.Escape(appPath)}</string>", StringComparison.Ordinal)
        && plistText.Contains($"<string>{AutostartArg}</string>", StringComparison.Ordinal)
        && plistText.Contains("<key>RunAtLoad</key><true/>", StringComparison.Ordinal);

    /// <summary>Whether ampm2 can manage the login item here (macOS, running from an .app bundle).</summary>
    public static bool Available => CurrentBundle != null;

    /// <summary>On when the LaunchAgent exists and starts this ampm2.app.</summary>
    public static bool IsEnabled
    {
        get
        {
            var app = CurrentBundle;
            if (app == null) return false;
            try { return File.Exists(PlistPath) && PointsAt(File.ReadAllText(PlistPath), app); }
            catch { return false; }
        }
    }

    /// <summary>
    /// Writes (on) or deletes (off) the LaunchAgent. Nothing is loaded now: RunAtLoad applies at the next login, so no
    /// second copy of ampm2 starts. Throws with a readable message when the file cannot be written.
    /// </summary>
    public static void SetEnabled(bool on)
    {
        var path = PlistPath;
        if (!on)
        {
            if (File.Exists(path)) File.Delete(path);
            return;
        }
        var app = CurrentBundle ?? throw new InvalidOperationException("ampm2 is not running from ampm2.app, so it cannot open itself at login.");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, BuildPlist(Label, app, ProfileName), new UTF8Encoding(false));
        File.Move(tmp, path, true);
    }
}
