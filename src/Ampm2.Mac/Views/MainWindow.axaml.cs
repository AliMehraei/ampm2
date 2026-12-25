using System;
using System.ComponentModel;
using System.Linq;
using System.Text;
using Ampm2.Mac.ViewModels;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Avalonia.Layout;
using Avalonia;
using Avalonia.Input.Platform;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;

namespace Ampm2.Mac.Views;

public partial class MainWindow : Window
{
    private readonly MainViewModel _vm;

    public MainWindow() : this(new MainViewModel(new MacSettings())) { }   // designer

    public MainWindow(MainViewModel vm)
    {
        _vm = vm;
        DataContext = vm;
        InitializeComponent();
        Width = vm.Settings.Width;
        Height = vm.Settings.Height;
        ContentGrid.ColumnDefinitions[2].Width = new GridLength(Math.Clamp(vm.Settings.DetailWidth, 320, 900));
        DetailSplitter.DragCompleted += (_, _) => { _vm.Settings.DetailWidth = ContentGrid.ColumnDefinitions[2].ActualWidth; _vm.Settings.Save(); };
        ListCard.SizeChanged += (_, e) => FitListToolbar(e.NewSize.Width);
        // the header's room changes with the window; the bar's own width with the CPU / RAM text (no loop: the bar's size never triggers a fit)
        StatsHost.SizeChanged += (_, _) => FitHeaderStats();
        vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(MainViewModel.TotalCpuText) or nameof(MainViewModel.TotalMemText) or nameof(MainViewModel.IsConnected))
                Dispatcher.UIThread.Post(FitHeaderStats, DispatcherPriority.Background);
        };
        ContentGrid.SizeChanged += (_, e) => FitDetailPane(e.NewSize.Width);
        if (OperatingSystem.IsMacOS())
        {
            // modern macOS look: content runs under the title bar, next to the traffic-light buttons
            ExtendClientAreaToDecorationsHint = true;
            ExtendClientAreaTitleBarHeightHint = -1;
            HeaderBar.Padding = new Avalonia.Thickness(86, 18, 20, 12);
            HeaderBar.PointerPressed += (_, e) =>
            {
                if (e.GetCurrentPoint(HeaderBar).Properties.IsLeftButtonPressed && e.Source == HeaderBar) BeginMoveDrag(e);
            };
            HeaderBar.DoubleTapped += (_, e) =>
            {
                if (e.Source == HeaderBar) WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
            };
        }
        // category headings in the Saved list: styled apart and kept out of keyboard focus (they are not apps)
        ProcessList.ContainerPrepared += (_, e) =>
        {
            if (e.Container is not ListBoxItem li) return;
            bool head = e.Index >= 0 && e.Index < vm.ShownProcesses.Count && vm.ShownProcesses[e.Index] is SavedGroup;
            li.Classes.Set("grouphead", head);
            li.Focusable = !head;
        };
        SavedList.ContainerPrepared += (_, e) =>
        {
            if (e.Container is not ListBoxItem li) return;
            bool head = e.Index >= 0 && e.Index < vm.ShownSaved.Count && vm.ShownSaved[e.Index] is SavedGroup;
            li.Classes.Set("grouphead", head);
            li.Focusable = !head;
        };
        // the detail pane's Category box commits on Enter (also after picking a suggestion) and when focus leaves it,
        // always for the app that was selected when editing began
        CategoryBox.GotFocus += (_, _) => _categoryRow ??= vm.SelectedSaved;
        CategoryBox.LostFocus += (_, _) =>
        {
            if (CategoryBox.IsKeyboardFocusWithin) return;
            var row = _categoryRow; _categoryRow = null;
            vm.CommitCategory(row, CategoryBox.Text);
        };
        CategoryBox.AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key == Key.Enter) { vm.CommitCategory(_categoryRow ?? vm.SelectedSaved, CategoryBox.Text); e.Handled = true; }
            else if (e.Key == Key.Escape && !CategoryBox.IsDropDownOpen) { CategoryBox.Text = vm.SelectedCategoryText; }
        }, RoutingStrategies.Bubble, handledEventsToo: true);
        vm.LogsAppended += force => Dispatcher.UIThread.Post(() => ScrollLogs(force), DispatcherPriority.Background);
        vm.PropertyChanged += OnVmChanged;
        KeyDown += OnKeyDown;
        Activated += (_, _) => vm.SetVisible(true);
        PropertyChanged += (_, e) =>
        {
            if (e.Property != WindowStateProperty) return;
            // Settings ▸ Minimizing hides ampm2 to the menu bar: hide instead of going to the Dock
            if (WindowState == WindowState.Minimized && vm.Settings.MinimizeToMenuBar)
            {
                // wait until macOS has finished its minimize animation: undoing it halfway left a blank grey window on restore
                // (live 2026-12-18, a screen recording from a MacBook)
                DispatcherTimer.RunOnce(() =>
                {
                    if (WindowState != WindowState.Minimized) return;
                    App.HideMainWindow();
                }, TimeSpan.FromMilliseconds(900));
                return;
            }
            if (WindowState != WindowState.Minimized) RestoreState = WindowState;
            vm.SetVisible(WindowState != WindowState.Minimized && IsVisible);
        };
    }

    /// <summary>Normal or Maximized: what the window comes back as after it was hidden from a minimize.</summary>
    private WindowState RestoreState { get; set; } = WindowState.Normal;

    private void OnVmChanged(object? sender, PropertyChangedEventArgs e)
    {
        // destructive dialogs open with Cancel focused, so a stray Enter never confirms a delete
        if (e.PropertyName == nameof(MainViewModel.HasDialog) && _vm.HasDialog)
            Dispatcher.UIThread.Post(() =>
            {
                if (_vm.Dialog?.HasInput == true) { DialogInput.Focus(); DialogInput.SelectAll(); }
                else if (_vm.Dialog?.Danger == true) DialogCancel.Focus();
                else DialogOk.Focus();
            }, DispatcherPriority.Input);
    }

    private SavedRow? _categoryRow;

    /// <summary>
    /// The menu on screen. macOS can leave a popup menu floating over other apps when ampm2 goes to the background while it
    /// is open (live 2026-12-16: a category menu stayed over Slack), so every menu is shown through <see cref="ShowMenu"/>
    /// and closed by <see cref="CloseMenus"/> when ampm2 loses focus or hides.
    /// </summary>
    private Avalonia.Controls.Primitives.PopupFlyoutBase? _openMenu;

    private void ShowMenu(Avalonia.Controls.Primitives.PopupFlyoutBase menu, Control target)
    {
        CloseMenus();
        _openMenu = menu;
        menu.Closed += (_, _) => { if (ReferenceEquals(_openMenu, menu)) _openMenu = null; };
        menu.ShowAt(target, showAtPointer: true);
    }

    /// <summary>
    /// A window shown again after it was hidden can come back as an empty grey frame on macOS (live 2026-12-18). Ask for a repaint.
    /// (1.9.10 also nudged the window width by a pixel; that was the only code touching the native window size and was removed in
    /// 1.9.13 after ampm2 quit on launch on two Macs.)
    /// </summary>
    public void Redraw()
    {
        Dispatcher.UIThread.Post(() =>
        {
            try { InvalidateVisual(); (Content as Visual)?.InvalidateVisual(); } catch { }
        }, DispatcherPriority.Background);
    }

    /// <summary>Closes every menu this window has open.</summary>
    public void CloseMenus()
    {
        var menu = _openMenu;
        _openMenu = null;
        try { menu?.Hide(); } catch { }
        try { ClearLogsButton.Flyout?.Hide(); } catch { }
    }

    private static MenuItem MenuEntry(string header, System.Windows.Input.ICommand command, object? parameter, string? tip = null)
    {
        var mi = new MenuItem { Header = header, Command = command, CommandParameter = parameter };
        if (tip != null) ToolTip.SetTip(mi, tip);
        return mi;
    }

    /// <summary>
    /// Right-click on a Saved row: Start in pm2 · Export… · Show working folder · Category ▸ · Remove from Saved list….
    /// The menu is built new at every right-click (live 2026-12-08: a menu attached in XAML and refilled in its Opening
    /// event showed a category created a moment before only after a few right-clicks).
    /// </summary>
    private void SavedRow_ContextRequested(object? sender, ContextRequestedEventArgs e)
    {
        if (sender is not Control target || target.DataContext is not SavedRow row) return;
        e.Handled = true;
        var menu = new MenuFlyout();
        menu.Items.Add(MenuEntry("Start in pm2", _vm.StartSavedCommand, row));
        menu.Items.Add(MenuEntry("Export…", _vm.ExportSavedCommand, row));
        menu.Items.Add(MenuEntry("Show working folder", _vm.OpenFolderCommand, row.Cwd));
        menu.Items.Add(new Separator());
        var sub = new MenuItem { Header = "Category" };
        FillCategoryMenu(sub, row);
        menu.Items.Add(sub);
        menu.Items.Add(new Separator());
        menu.Items.Add(MenuEntry("Remove from Saved list…", _vm.RemoveSavedCommand, row));
        ShowMenu(menu, target);
    }

    /// <summary>Right-click on a process: Start · Stop · Restart · Logs (the other actions are the row buttons and the details pane).</summary>
    private void ProcessRow_ContextRequested(object? sender, ContextRequestedEventArgs e)
    {
        if (sender is not Control target || target.DataContext is not ProcessRow row) return;
        e.Handled = true;
        var menu = new MenuFlyout();
        var start = MenuEntry("Start", _vm.StartCommand, row);
        start.IsEnabled = row.CanStart;
        var stop = MenuEntry("Stop", _vm.StopCommand, row);
        stop.IsEnabled = row.CanStop;
        menu.Items.Add(start);
        menu.Items.Add(stop);
        menu.Items.Add(MenuEntry("Restart", _vm.RestartCommand, row));
        menu.Items.Add(MenuEntry("Logs", _vm.ShowLogsCommand, row));
        ShowMenu(menu, target);
    }

    /// <summary>Row menu ▸ Category: every category (the current one checked), New category…, and the row's own category actions.</summary>
    private void FillCategoryMenu(MenuItem sub, SavedRow row)
    {
        var targets = _vm.SavedTargets(row);
        foreach (var cat in _vm.CategorySuggestions)
        {
            var c = cat;
            var mi = new MenuItem { Header = c, ToggleType = MenuItemToggleType.Radio, IsChecked = row.Category.Equals(c, StringComparison.Ordinal) };
            mi.Click += (_, _) => _vm.SetCategory(targets, c);
            sub.Items.Add(mi);
        }
        if (sub.Items.Count > 0) sub.Items.Add(new Separator());
        var add = new MenuItem { Header = "New category…" };
        add.Click += async (_, _) => await _vm.NewCategoryAsync(targets);
        sub.Items.Add(add);
        // the actions on the row's own category
        if (row.HasCategory)
        {
            var cat = row.Category;
            var rename = new MenuItem { Header = $"Rename '{cat}'…" };
            rename.Click += async (_, _) => await _vm.RenameCategoryAsync(cat);
            sub.Items.Add(rename);
            var leave = new MenuItem { Header = $"Remove from '{cat}'" };
            leave.Click += (_, _) => _vm.SetCategory(targets, "");
            sub.Items.Add(leave);
            var delete = new MenuItem { Header = $"Delete category '{cat}'" };
            ToolTip.SetTip(delete, "Takes every app out of this category. The apps stay in the Saved list.");
            delete.Click += (_, _) => _vm.DeleteCategory(cat);
            sub.Items.Add(delete);
        }
    }

    /// <summary>
    /// Right-click on a category heading (Saved list and Processes page): Start all · Stop all · Pause · Resume on every app
    /// of the category, then Rename… and Remove category (not on No category). Pause = Stop and Resume = Start: pm2 has no
    /// pause of its own (owner decision 2026-12-08).
    /// </summary>
    private void GroupHead_ContextRequested(object? sender, ContextRequestedEventArgs e)
    {
        if (sender is not Control target || target.DataContext is not SavedGroup g) return;
        e.Handled = true;
        var (canStart, canStop) = _vm.CategoryRunState(g.Category, g.ForProcesses);
        var menu = new MenuFlyout();
        menu.Items.Add(Run("Start all", "start", canStart, g.ForProcesses ? "Starts the stopped processes of this category" : "Starts the apps of this category that are not running, also the ones not in pm2 yet"));
        menu.Items.Add(Run("Stop all", "stop", canStop, "Stops the running processes of this category. pm2 keeps them in its list"));
        if (g.IsNamed)
        {
            menu.Items.Add(new Separator());
            menu.Items.Add(MenuEntry("Rename category…", _vm.RenameCategoryCommand, g));
            menu.Items.Add(MenuEntry("Remove category", _vm.RemoveCategoryCommand, g, "Its apps keep running and stay in the Saved list, with no category"));
        }
        ShowMenu(menu, target);

        MenuItem Run(string header, string verb, bool enabled, string tip)
        {
            var mi = new MenuItem { Header = header, IsEnabled = enabled };
            ToolTip.SetTip(mi, tip);
            mi.Click += async (_, _) => await _vm.CategoryActionAsync(g.Category, g.ForProcesses, verb);
            return mi;
        }
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && _vm.Dialog?.HasInput == true && DialogInput.IsFocused)
        {
            _vm.CloseDialog(true);
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            // Esc in a search box with text clears it (the × does the same)
            if (SearchBox.IsFocused && !string.IsNullOrEmpty(SearchBox.Text)) { _vm.SearchText = ""; e.Handled = true; }
            else if (SavedSearchBox.IsFocused && !string.IsNullOrEmpty(SavedSearchBox.Text)) { _vm.SavedSearch = ""; e.Handled = true; }
            else if (_vm.HasDialog) { _vm.CloseDialog(false); e.Handled = true; }
            else if (_vm.AboutOpen) { _vm.AboutOpen = false; e.Handled = true; }
            else if (_vm.SettingsOpen) { _vm.CloseSettingsCommand.Execute(null); e.Handled = true; }
        }
        else if (e.Key == Key.S && (e.KeyModifiers & (KeyModifiers.Meta | KeyModifiers.Control)) != 0 && DefinitionBox.IsFocused)
        {
            if (_vm.SaveDefinitionCommand.CanExecute(null)) _vm.SaveDefinitionCommand.Execute(null);
            e.Handled = true;
        }
    }

    /// <summary>
    /// Fits the list card to its width (the details pane is resizable): drops the less important row columns, shrinks
    /// the search boxes, and below 640 px moves the processes' bulk actions under the tabs. The Saved list's sync switch
    /// is short enough to stay.
    /// </summary>
    private void FitListToolbar(double width)
    {
        ListCard.Classes.Set("compact", width < 720);   // the row columns no longer fit: drop ID / row buttons
        ListCard.Classes.Set("narrow", width < 600);    // then Uptime and Restarts
        // the search boxes give way to the filter buttons beside them (about 250 px), between 120 and 300 px
        SearchBox.Width = SavedSearchBox.Width = Math.Clamp(width - 28 - 12 - 255, 120, 300);
        bool narrow = width < 640;
        Grid.SetRow(ProcessActions, narrow ? 1 : 0);
        Grid.SetColumn(ProcessActions, narrow ? 0 : 1);
        Grid.SetColumnSpan(ProcessActions, narrow ? 2 : 1);
        ProcessActions.HorizontalAlignment = narrow ? Avalonia.Layout.HorizontalAlignment.Left : Avalonia.Layout.HorizontalAlignment.Right;
        ProcessActions.Margin = narrow ? new Avalonia.Thickness(0, 10, 0, 0) : default;
    }

    /// <summary>The details pane never takes the list's minimum width: in a smaller window it gets narrower, not cut off.</summary>
    /// <summary>
    /// The header's summary bar never runs under the title or the buttons: with too little room it drops CPU / RAM,
    /// then the "online / stopped / errored" words, and finally hides.
    /// </summary>
    private void FitHeaderStats()
    {
        double room = StatsHost.Bounds.Width;
        if (room <= 0) return;
        Control[] labels = { StatLabelOnline, StatLabelStopped, StatLabelErrored };
        // (CPU / RAM, labels) from the fullest to the smallest
        foreach (var (metrics, words) in new[] { (true, true), (false, true), (false, false) })
        {
            StatBar.IsVisible = true;
            StatMetrics.IsVisible = metrics;
            foreach (var l in labels) l.IsVisible = words;
            // a child's visibility does not invalidate its ancestors' measure until the next layout pass: do it here,
            // or Measure returns the size of the previous step
            foreach (var c in labels.Append(StatMetrics))
                for (Visual? v = c; v != null && v != StatsHost; v = v.GetVisualParent())
                    (v as Layoutable)?.InvalidateMeasure();
            StatBar.Measure(Avalonia.Size.Infinity);
            if (StatBar.DesiredSize.Width <= room) return;
        }
        StatBar.IsVisible = false;
    }

    private void FitDetailPane(double gridWidth)
    {
        var col = ContentGrid.ColumnDefinitions[2];
        double max = Math.Clamp(gridWidth - 14 - ContentGrid.ColumnDefinitions[0].MinWidth, col.MinWidth, 900);
        col.MaxWidth = max;
        if (col.Width.IsAbsolute && col.Width.Value > max) col.Width = new GridLength(max);
    }

    protected override void OnClosing(WindowClosingEventArgs e)
    {
        if (WindowState == WindowState.Normal) { _vm.Settings.Width = Width; _vm.Settings.Height = Height; }
        if (ContentGrid.ColumnDefinitions[2].ActualWidth > 0) _vm.Settings.DetailWidth = ContentGrid.ColumnDefinitions[2].ActualWidth;
        _vm.Settings.Save();
        if (!App.Quitting && _vm.Settings.CloseToMenuBar)
        {
            e.Cancel = true;
            App.HideMainWindow();
            return;
        }
        if (!App.Quitting) { e.Cancel = true; App.Quit(); }
        base.OnClosing(e);
    }

    private void ScrollLogs(bool force)
    {
        if (_vm.PauseLogs || _vm.Logs.Count == 0) return;
        var sv = LogList.Scroll as ScrollViewer;
        if (!force && sv != null && sv.Offset.Y < sv.Extent.Height - sv.Viewport.Height - 40) return;   // user scrolled up: don't jump
        LogList.ScrollIntoView(_vm.Logs.Count - 1);
    }

    private async void LogList_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.C && (e.KeyModifiers & (KeyModifiers.Meta | KeyModifiers.Control)) != 0 && LogList.SelectedItems is { Count: > 0 } sel)
        {
            var sb = new StringBuilder();
            foreach (var l in sel.OfType<LogLine>().OrderBy(l => _vm.Logs.IndexOf(l))) sb.AppendLine(l.Text);
            if (Clipboard != null) await Clipboard.SetTextAsync(sb.ToString());
            e.Handled = true;
        }
    }

    /// <summary>A chip on a row: opens its port (localhost:5183) or its proxied address (salestoolui-m.localhost) in the default browser.</summary>
    private void PortChip_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        e.Handled = true;
        if (sender is Control { DataContext: Ampm2.Sys.PortChip chip }) MainViewModel.OpenUrl(chip.Url);
    }

    /// <summary>The "+N" chip: a dropdown with every address of the app; each one opens in the browser.</summary>
    private void MoreChip_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        e.Handled = true;
        if (sender is not Control { DataContext: Ampm2.Sys.PortChip chip } anchor) return;
        var items = new System.Collections.Generic.List<MenuItem>();
        foreach (var (name, url) in chip.Choices())
        {
            var item = new MenuItem { Header = name };
            ToolTip.SetTip(item, url);
            var target = url;
            item.Click += (_, _) => MainViewModel.OpenUrl(target);
            items.Add(item);
        }
        if (items.Count == 0) return;
        new ContextMenu { ItemsSource = items }.Open(anchor);
    }

    private void ProcessList_DoubleTapped(object? sender, TappedEventArgs e)
    {
        if (_vm.Selected != null) _vm.SetTabCommand.Execute(_vm.LogsVisible ? "overview" : "logs");
    }

    private void Overlay_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is Control { Tag: "about" }) _vm.AboutOpen = false;
        else if (sender is Control { Tag: "settings" }) _vm.CloseSettingsCommand.Execute(null);
    }

    private void Card_PointerPressed(object? sender, PointerPressedEventArgs e) => e.Handled = true;
}
