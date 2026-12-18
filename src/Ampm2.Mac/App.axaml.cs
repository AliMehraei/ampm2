using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Ampm2.Mac.ViewModels;
using Ampm2.Mac.Views;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using Avalonia.Threading;

namespace Ampm2.Mac;

public partial class App : Application
{
    public static MainViewModel? Vm { get; private set; }
    private static MainWindow? _window;
    public static bool Quitting { get; private set; }

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
        // A tooltip stays attached to the button under the pointer; close it on click, before the UI changes.
        Button.ClickEvent.AddClassHandler<Button>((b, _) => ToolTip.SetIsOpen(b, false), Avalonia.Interactivity.RoutingStrategies.Bubble, true);
        // Never let an unexpected error close the app: report it, keep running.
        Dispatcher.UIThread.UnhandledException += (_, e) => { ReportError(e.Exception); e.Handled = true; };
        AppDomain.CurrentDomain.UnhandledException += (_, e) => LogError(e.ExceptionObject as Exception);
        TaskScheduler.UnobservedTaskException += (_, e) => { LogError(e.Exception); e.SetObserved(); };
    }

    /// <summary>Logs an unexpected error to errors.log and shows it (error toasts stay 9 s).</summary>
    public static void ReportError(Exception ex)
    {
        LogError(ex);
        Toast("Unexpected error", ex.Message + "\nDetails were written to errors.log (Settings shows the folder).", ToastKind.Error);
    }

    public static void LogError(Exception? ex)
    {
        if (ex == null) return;
        try
        {
            System.IO.Directory.CreateDirectory(Ampm2.Sys.DataPaths.Dir);
            System.IO.File.AppendAllText(System.IO.Path.Combine(Ampm2.Sys.DataPaths.Dir, "errors.log"),
                $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] ampm2 {Ampm2.AppInfo.Version} {Ampm2.AppInfo.Platform}\n{ex}\n\n");
        }
        catch { }
    }

    public override void OnFrameworkInitializationCompleted()
    {
        Ampm2.Sys.Updater.Target = Ampm2.Sys.UpdateTarget.MacBundle;
        var settings = MacSettings.Load();
        ApplyTheme(settings.Theme);
        Vm = new MainViewModel(settings);
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;   // stays in the menu bar when the window is closed
            _window = new MainWindow(Vm);
            desktop.MainWindow = _window;
            // Open ampm2 at login (Settings) starts it with --autostart: menu bar icon only, no window
            if (desktop.Args?.Contains(Ampm2.Sys.MacLoginItem.AutostartArg) == true) Vm.SetVisible(false);
            else _window.Show();
            desktop.Exit += (_, _) => { settings.Save(); Vm?.FlushRunHistory(); };
            if (desktop.Args?.Contains("--updated") == true) Toast("Updated", $"ampm2 was updated to {AppInfo.Version}.", ToastKind.Success);
        }
        // Dock icon clicked while the window is hidden
        if (TryGetFeature(typeof(IActivatableLifetime)) is IActivatableLifetime act)
            act.Activated += (_, e) => { if (e.Kind == ActivationKind.Reopen) ShowMainWindow(); };
        // ampm2 goes to the background (Cmd+Tab, another app clicked): an open menu must not stay floating over that app
        if (TryGetFeature(typeof(IActivatableLifetime)) is IActivatableLifetime bg)
            bg.Deactivated += (_, e) => { if (e.Kind == ActivationKind.Background) _window?.CloseMenus(); };
        _ = Vm.ConnectAsync();
        Vm.Update.StartAutoCheck(TimeSpan.FromSeconds(8));   // banner at the top when a newer release is out
        base.OnFrameworkInitializationCompleted();
    }

    public static void ApplyTheme(string theme)
    {
        if (Current == null) return;
        Current.RequestedThemeVariant = theme switch { "Dark" => ThemeVariant.Dark, "Light" => ThemeVariant.Light, _ => ThemeVariant.Default };
    }

    // ---------------- window ----------------

    public static void ShowMainWindow()
    {
        if (_window == null) return;
        _window.Show();
        if (_window.WindowState == WindowState.Minimized) _window.WindowState = WindowState.Normal;
        _window.Activate();
        Vm?.SetVisible(true);
        _window.Redraw();
    }

    public static void EnsureMainWindowVisible()
    {
        if (_window != null && (!_window.IsVisible || _window.WindowState == WindowState.Minimized)) ShowMainWindow();
    }

    public static void HideMainWindow()
    {
        _window?.CloseMenus();
        _window?.Hide();
        Vm?.SetVisible(false);
    }

    public static void Quit()
    {
        Quitting = true;
        Vm?.Settings.Save();
        Vm?.FlushRunHistory();
        if (Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime d) d.Shutdown();
    }

    public static async Task ShowAddWindowAsync()
    {
        if (_window == null || Vm == null) return;
        ShowMainWindow();
        await new AddProcessWindow(Vm).ShowDialog(_window);
    }

    private static HelpWindow? _help;

    /// <summary>Opens (or focuses) the help window, optionally on a topic id from Ampm2.Help.HelpContent.</summary>
    public static void ShowHelp(string? topic = null)
    {
        if (_help == null)
        {
            _help = new HelpWindow();
            _help.Closed += (_, _) => _help = null;
            _help.Show();
        }
        else
        {
            if (_help.WindowState == WindowState.Minimized) _help.WindowState = WindowState.Normal;
            _help.Activate();
        }
        _help.ShowTopic(topic);
    }

    public static void UpdateTrayTooltip()
    {
        var vm = Vm;
        if (vm == null || Current == null) return;
        var icons = TrayIcon.GetIcons(Current);
        if (icons == null) return;
        var tip = vm.IsConnected
            ? $"ampm2 · {vm.OnlineCount} online" + (vm.StoppedCount > 0 ? $" · {vm.StoppedCount} stopped" : "") + (vm.ErroredCount > 0 ? $" · {vm.ErroredCount} errored" : "")
            : "ampm2 · " + vm.StateText;
        // only when the text really changed: rewriting the tooltip of the menu bar icon while macOS shows it can leave it
        // floating over other apps (live 2026-12-18, "ampm2 · 10 online · 19 stopped" stuck over Outlook)
        if (tip == _trayTip) return;
        _trayTip = tip;
        foreach (var t in icons) t.ToolTipText = tip;
    }

    private static string? _trayTip;

    // ---------------- menu bar menu: running processes ----------------

    private const int TrayMaxProcesses = 15;
    private static DispatcherTimer? _trayTimer;
    private static string _traySignature = "";
    private static readonly List<NativeMenuItemBase> _trayProcessItems = new();

    /// <summary>
    /// Rebuilds the process section of the menu bar menu soon (at most every 0.6 s however often pm2's list changes).
    /// The section is only replaced when a name or status changed, so an open menu does not flicker.
    /// </summary>
    public static void ScheduleTrayMenu()
    {
        if (_trayTimer == null)
        {
            _trayTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(600) };
            _trayTimer.Tick += (_, _) =>
            {
                _trayTimer.Stop();
                try { BuildTrayProcesses(); UpdateTrayTooltip(); } catch (Exception ex) { LogError(ex); }
            };
        }
        if (!_trayTimer.IsEnabled) _trayTimer.Start();
    }

    private record TrayApp(string Name, string Status, int Count);

    private static List<TrayApp> TrayApps(MainViewModel vm) => vm.AllProcesses
        .GroupBy(p => p.Name, StringComparer.Ordinal)
        .Select(g => new TrayApp(g.Key,
            g.Any(p => p.IsOnline) ? "online" : g.Any(p => p.IsErrored) ? "errored" : g.Any(p => p.StatusKey == "Launching") ? "launching" : "stopped",
            g.Count()))
        .OrderBy(a => a.Status == "online" ? 0 : 1)
        .ThenBy(a => a.Name, StringComparer.OrdinalIgnoreCase)
        .ToList();

    private static void BuildTrayProcesses()
    {
        var vm = Vm;
        var menu = Current == null ? null : TrayIcon.GetIcons(Current)?.FirstOrDefault()?.Menu;
        if (vm == null || menu == null) return;

        var apps = vm.IsConnected ? TrayApps(vm) : new List<TrayApp>();
        var sig = vm.IsConnected ? string.Join("\n", apps.Select(a => $"{a.Name}\t{a.Status}\t{a.Count}")) : "state:" + vm.State;
        if (sig == _traySignature && _trayProcessItems.Count > 0) return;
        _traySignature = sig;

        foreach (var old in _trayProcessItems) menu.Items.Remove(old);
        _trayProcessItems.Clear();

        var items = new List<NativeMenuItemBase>();
        if (!vm.IsConnected)
            items.Add(new NativeMenuItem(vm.State == ConnState.NotRunning ? "pm2 is not running" : vm.StateText) { IsEnabled = false });
        else if (apps.Count == 0)
            items.Add(new NativeMenuItem("No processes") { IsEnabled = false });
        else
        {
            foreach (var a in apps.Take(TrayMaxProcesses)) items.Add(TrayProcessItem(a));
            if (apps.Count > TrayMaxProcesses)
            {
                var more = new NativeMenuItem($"{apps.Count - TrayMaxProcesses} more…");
                more.Click += (_, _) => { ShowMainWindow(); vm.SetViewCommand.Execute("processes"); };
                items.Add(more);
            }
        }
        items.Add(new NativeMenuItemSeparator());

        // right after "Open ampm2" and its separator
        int at = Math.Min(2, menu.Items.Count);
        foreach (var it in items) menu.Items.Insert(at++, it);
        _trayProcessItems.AddRange(items);
    }

    private static NativeMenuItem TrayProcessItem(TrayApp a)
    {
        var dot = a.Status switch { "online" => "●", "errored" => "⚠", "launching" => "◐", _ => "○" };
        var item = new NativeMenuItem($"{dot}  {a.Name}{(a.Count > 1 ? $" ×{a.Count}" : "")}  ·  {a.Status}");
        var sub = new NativeMenu();
        var restart = new NativeMenuItem("Restart");
        restart.Click += (_, _) => _ = RunTrayAction(a.Name, "restart");
        var toggle = new NativeMenuItem(a.Status == "online" || a.Status == "launching" ? "Stop" : "Start");
        var verb = a.Status == "online" || a.Status == "launching" ? "stop" : "start";
        toggle.Click += (_, _) => _ = RunTrayAction(a.Name, verb);
        var logs = new NativeMenuItem("Logs");
        logs.Click += (_, _) => { ShowMainWindow(); Vm?.ShowLogsFor(a.Name); };
        sub.Items.Add(restart);
        sub.Items.Add(toggle);
        sub.Items.Add(new NativeMenuItemSeparator());
        sub.Items.Add(logs);
        item.Menu = sub;
        return item;
    }

    private static async Task RunTrayAction(string name, string verb)
    {
        try { if (Vm != null) await Vm.ActOnNameAsync(name, verb); }
        catch (Exception ex) { ReportError(ex); }
    }

    // ---------------- toasts / clipboard / files ----------------

    public static void Toast(string title, string message, ToastKind kind)
    {
        var vm = Vm;
        if (vm == null) return;
        Dispatcher.UIThread.Post(async () =>
        {
            var t = new Toast(title, message, kind);
            vm.Toasts.Add(t);
            while (vm.Toasts.Count > 4) vm.Toasts.RemoveAt(0);
            await Task.Delay(kind == ToastKind.Error ? 9000 : 4000);
            vm.Toasts.Remove(t);
        });
    }

    public static async Task CopyText(string text, string toast)
    {
        var cb = _window?.Clipboard;
        if (cb == null) return;
        await cb.SetTextAsync(text);
        Toast("Copied", toast, ToastKind.Info);
    }

    public static async Task<string?> PickOpenFileAsync(string title, string[] patterns, Window? owner = null)
    {
        var top = owner ?? (Window?)_window;
        if (top == null) return null;
        var files = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = title,
            AllowMultiple = false,
            FileTypeFilter = new List<FilePickerFileType> { new("Supported files") { Patterns = patterns }, FilePickerFileTypes.All },
        });
        return files.FirstOrDefault()?.TryGetLocalPath();
    }

    public static async Task<string?> PickFolderAsync(string title, Window? owner = null)
    {
        var top = owner ?? (Window?)_window;
        if (top == null) return null;
        var dirs = await top.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = title, AllowMultiple = false });
        return dirs.FirstOrDefault()?.TryGetLocalPath();
    }

    public static async Task<string?> PickSaveFileAsync(string title, string suggested)
    {
        if (_window == null) return null;
        var f = await _window.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = title,
            SuggestedFileName = suggested,
            DefaultExtension = "json",
            FileTypeChoices = new List<FilePickerFileType> { new("pm2 ecosystem (JSON)") { Patterns = new[] { "*.json" } } },
        });
        return f?.TryGetLocalPath();
    }

    // ---------------- menus ----------------

    private void Tray_Clicked(object? sender, EventArgs e)
    {
        if (_window is { IsVisible: true, IsActive: true }) HideMainWindow(); else ShowMainWindow();
    }
    private void Open_Click(object? sender, EventArgs e) => ShowMainWindow();
    private void RestartAll_Click(object? sender, EventArgs e) { ShowMainWindow(); Vm?.RestartAllCommand.Execute(null); }
    private void StopAll_Click(object? sender, EventArgs e) { ShowMainWindow(); Vm?.StopAllCommand.Execute(null); }
    private void Save_Click(object? sender, EventArgs e) => Vm?.SaveCommand.Execute(null);
    private void About_Click(object? sender, EventArgs e) { ShowMainWindow(); Vm?.OpenAboutCommand.Execute(null); }
    private void Settings_Click(object? sender, EventArgs e) { ShowMainWindow(); Vm?.OpenSettingsCommand.Execute(null); }
    private void Quit_Click(object? sender, EventArgs e) => Quit();
    private void Help_Click(object? sender, EventArgs e) => ShowHelp();
}
