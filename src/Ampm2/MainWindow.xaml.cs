using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using Ampm2.Sys;
using Ampm2.Ui;

namespace Ampm2;

public partial class MainWindow : Window
{
    private readonly MainViewModel _vm;
    private bool _loadingSettings;

    public MainWindow(MainViewModel vm)
    {
        _vm = vm;
        DataContext = vm;
        InitializeComponent();
        Icon = Logo.Image();
        LogoImage.Source = Logo.Image();
        AboutLogo.Source = Logo.Image();
        Width = vm.Settings.Width;
        Height = vm.Settings.Height;
        DetailColumn.Width = new GridLength(Math.Clamp(vm.Settings.DetailWidth, 320, 900));

        SourceInitialized += (_, _) => ThemeManager.ApplyChrome(this);
        vm.LogsAppended += force => { if (force) _forceScroll = true; ScrollLogsToEnd(); };
        vm.RequestTab += tab => { if (tab == "logs") TabLogs.IsChecked = true; else TabOverview.IsChecked = true; };
        vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(MainViewModel.SettingsOpen) && vm.SettingsOpen) LoadSettingsUi();
            if (e.PropertyName == nameof(MainViewModel.ViewMode)) (vm.IsSavedView ? ViewSaved : ViewProcesses).IsChecked = true;
            if (e.PropertyName == nameof(MainViewModel.HasDialog) && vm.HasDialog)
                Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Input,
                    () =>
                    {
                        if (vm.Dialog?.HasInput == true) { DialogInput.Focus(); DialogInput.SelectAll(); }
                        else if (vm.Dialog?.Danger == true) DialogCancel.Focus();
                        else DialogOk.Focus();
                    });
        };
        StateChanged += (_, _) =>
        {
            if (WindowState == WindowState.Minimized)
            {
                // Settings ▸ Minimize button hides to the tray: drop the taskbar button, keep only the tray icon
                if (vm.Settings.MinimizeToTray) { App.HideMainWindow(); return; }
                vm.SetVisible(false);
                Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle, Native.TrimSelf);
            }
            else
            {
                RestoreState = WindowState;
                vm.SetVisible(IsVisible);
            }
        };
        PreviewKeyDown += OnPreviewKeyDown;
    }

    /// <summary>Normal or Maximized: what a window minimized (or hidden to the tray) comes back as.</summary>
    public WindowState RestoreState { get; private set; } = WindowState.Normal;

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (_vm.HasDialog)
        {
            // Escape cancels. Enter/Space press only the FOCUSED dialog button, and destructive dialogs
            // open with Cancel focused, so a stray Enter typed while ampm2 grabs focus never confirms a delete.
            if (e.Key == Key.Escape) { _vm.CloseDialog(false); e.Handled = true; }
            else if (DialogInput.IsKeyboardFocusWithin)
            {
                // a prompt: Enter confirms, Tab moves on to the buttons, every other key types
                if (e.Key == Key.Enter) { _vm.CloseDialog(true); e.Handled = true; }
                else if (e.Key == Key.Tab) { DialogOk.Focus(); e.Handled = true; }
            }
            else if (e.Key is Key.Enter or Key.Space)
            {
                if (Keyboard.FocusedElement == DialogOk) _vm.CloseDialog(true);
                else if (Keyboard.FocusedElement == DialogCancel) _vm.CloseDialog(false);
                e.Handled = true;
            }
            else if (e.Key == Key.Tab)
            {
                UIElement next = DialogOk.IsKeyboardFocused ? DialogCancel
                    : DialogCancel.IsKeyboardFocused && _vm.Dialog?.HasInput == true ? DialogInput : DialogOk;
                next.Focus();
                e.Handled = true;
            }
            return;
        }
        if (_vm.AboutOpen && e.Key == Key.Escape) { _vm.AboutOpen = false; e.Handled = true; return; }
        if (_vm.SettingsOpen && e.Key == Key.Escape) { _vm.CloseSettingsCommand.Execute(null); e.Handled = true; return; }
        if (DefinitionBox.IsKeyboardFocused && e.Key == Key.S && Keyboard.Modifiers == ModifierKeys.Control)
        {
            if (_vm.SaveDefinitionCommand.CanExecute(null)) _vm.SaveDefinitionCommand.Execute(null);
            e.Handled = true;
            return;
        }
        if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control)
        {
            var box = _vm.IsSavedView ? SavedSearchBox : SearchBox;
            box.Focus(); box.SelectAll(); e.Handled = true;
        }
        else if (e.Key == Key.Escape && SearchBox.IsKeyboardFocused) { _vm.SearchText = ""; ProcessList.Focus(); e.Handled = true; }
        else if (e.Key == Key.Escape && SavedSearchBox.IsKeyboardFocused) { _vm.SavedSearch = ""; SavedList.Focus(); e.Handled = true; }
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        SaveBounds();
        if (!App.Exiting && _vm.Settings.CloseToTray)
        {
            e.Cancel = true;
            App.HideMainWindow();
            return;
        }
        if (!App.Exiting)
        {
            e.Cancel = true;
            App.ExitApp();
        }
        base.OnClosing(e);
    }

    private void SaveBounds()
    {
        if (WindowState == WindowState.Normal) { _vm.Settings.Width = ActualWidth; _vm.Settings.Height = ActualHeight; }
        _vm.Settings.DetailWidth = DetailColumn.ActualWidth;
        _vm.Settings.Save();
    }

    // ---------- list ----------

    /// <summary>A chip on a row: opens its port (localhost:5183) or its proxied address (salestoolui-m.localhost) in the default browser.</summary>
    private void PortChip_Click(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        if (sender is FrameworkElement { DataContext: PortChip chip }) OpenInBrowser(chip.Url);
    }

    private static void OpenInBrowser(string url)
    {
        if (string.IsNullOrEmpty(url)) return;
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true }); }
        catch { }
    }

    /// <summary>The "+N" chip: a dropdown with every address of the app; each one opens in the browser.</summary>
    private void MoreChip_Click(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        if (sender is not FrameworkElement { DataContext: PortChip chip } fe) return;
        var menu = new ContextMenu { PlacementTarget = fe, Placement = PlacementMode.Bottom };
        foreach (var (name, url) in chip.Choices())
        {
            var item = new MenuItem { Header = name, ToolTip = url };
            var target = url;
            item.Click += (_, _) => OpenInBrowser(target);
            menu.Items.Add(item);
        }
        if (menu.Items.Count > 0) menu.IsOpen = true;
    }

    private void Filter_Checked(object sender, RoutedEventArgs e)
    {
        if (sender is RadioButton { Tag: string t }) _vm.StatusFilter = t;
    }

    private void SavedFilter_Checked(object sender, RoutedEventArgs e)
    {
        if (sender is RadioButton { Tag: string t } && _vm != null) _vm.SavedFilter = t;
    }

    private void SavedSort_Checked(object sender, RoutedEventArgs e)
    {
        if (sender is RadioButton { Tag: string t } && _vm != null) _vm.SavedSort = t;
    }

    private void ProcessList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        // Ctrl+A / Shift+click must not pick up rows of a collapsed category: bulk actions act on the selection
        if (_vm.ProcessesGrouped)
            foreach (var hidden in e.AddedItems.OfType<ProcessItem>().Where(p => _vm.IsProcessGroupCollapsed(p.GroupName)).ToList())
                ProcessList.SelectedItems.Remove(hidden);
        _vm.UpdateSelectionCount();
    }

    private void View_Checked(object sender, RoutedEventArgs e)
    {
        if (sender is RadioButton { Tag: string t } && IsInitialized) _vm.ViewMode = t;
    }

    private void SavedList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        // Ctrl+A / Shift+click must not pick up rows of a collapsed category: bulk actions act on the selection
        if (_vm.SavedGrouped)
            foreach (var hidden in e.AddedItems.OfType<SavedApp>().Where(a => _vm.IsCategoryCollapsed(a.GroupName)).ToList())
                SavedList.SelectedItems.Remove(hidden);
        _vm.UpdateSavedSelectionCount();
    }

    private void SavedList_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Delete && _vm.RemoveSavedCommand.CanExecute(null)) { _vm.RemoveSavedCommand.Execute(null); e.Handled = true; }
    }

    private void ProcessList_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Delete && _vm.DeleteCommand.CanExecute(null)) { _vm.DeleteCommand.Execute(null); e.Handled = true; }
        else if (e.Key == Key.Enter && _vm.Selected != null) { TabLogs.IsChecked = true; e.Handled = true; }
    }

    private void ProcessList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject d && FindParent<ButtonBase>(d) != null) return;
        if (_vm.Selected != null) TabLogs.IsChecked = !TabLogs.IsChecked;
        if (TabLogs.IsChecked != true) TabOverview.IsChecked = true;
    }

    private static T? FindParent<T>(DependencyObject d) where T : DependencyObject
    {
        while (d != null)
        {
            if (d is T t) return t;
            d = d is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d);
        }
        return null;
    }

    private void MoreButton_Click(object sender, RoutedEventArgs e)
    {
        var cm = MoreButton.ContextMenu;
        cm.DataContext = _vm;
        cm.PlacementTarget = MoreButton;
        cm.Placement = PlacementMode.Bottom;
        cm.IsOpen = true;
    }

    /// <summary>Logs tab ▸ Clear logs: "Clear view" (screen only) or "Clear log files…" (pm2 flush of the process shown).</summary>
    private void ClearLogsButton_Click(object sender, RoutedEventArgs e)
    {
        var cm = ClearLogsButton.ContextMenu;
        cm.DataContext = _vm;
        // the process whose logs are shown, never the list selection: several rows may be selected
        ClearLogFilesItem.CommandParameter = ClearLogsButton.DataContext;
        cm.PlacementTarget = ClearLogsButton;
        cm.Placement = PlacementMode.Bottom;
        cm.IsOpen = true;
    }

    // ---------- Saved list categories ----------

    /// <summary>Fills a menu with the category choices for these apps: each category (the current one checked), No category, New category….</summary>
    private void FillCategoryMenu(ItemsControl menu, List<SavedApp> apps)
    {
        menu.Items.Clear();
        if (apps.Count == 0) { menu.Items.Add(new MenuItem { Header = "Select an app first", IsEnabled = false }); return; }
        var current = apps.Select(a => a.Category).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        string? only = current.Count == 1 ? current[0] : null;
        foreach (var c in _vm.SavedCategoryNames)
        {
            var name = c;
            var mi = new MenuItem { Header = name, IsCheckable = false, IsChecked = only != null && only.Equals(name, StringComparison.OrdinalIgnoreCase) };
            mi.Click += (_, _) => _vm.SetCategory(apps, name);
            menu.Items.Add(mi);
        }
        if (menu.Items.Count > 0) menu.Items.Add(new Separator());
        var add = new MenuItem { Header = "New category…", Tag = "" };
        add.Click += async (_, _) => await _vm.NewCategoryAsync(apps);
        menu.Items.Add(add);
        // the actions on the apps' own category, when they share a named one
        if (!string.IsNullOrEmpty(only))
        {
            var cat = only;
            var rename = new MenuItem { Header = $"Rename '{cat}'…", Tag = "" };
            rename.Click += async (_, _) => await _vm.RenameCategoryAsync(cat);
            menu.Items.Add(rename);
            var leave = new MenuItem { Header = apps.Count == 1 ? $"Remove from '{cat}'" : $"Remove {apps.Count} apps from '{cat}'", Tag = "" };
            leave.Click += (_, _) => _vm.SetCategory(apps, "");
            menu.Items.Add(leave);
            var delete = new MenuItem { Header = $"Delete category '{cat}'", Tag = "", ToolTip = "Takes every app out of this category. The apps stay in the Saved list." };
            delete.Click += (_, _) => _vm.RemoveCategory(cat);
            menu.Items.Add(delete);
        }
        else if (current.Any(c => c.Length > 0))
        {
            var leave = new MenuItem { Header = "Remove from their categories", Tag = "" };
            leave.Click += (_, _) => _vm.SetCategory(apps, "");
            menu.Items.Add(leave);
        }
    }

    /// <summary>Row context menu ▸ Category: acts on the row, or on the whole selection when the row is part of it.</summary>
    private void CategoryMenu_SubmenuOpened(object sender, RoutedEventArgs e)
    {
        if (sender is not MenuItem mi || !ReferenceEquals(e.OriginalSource, mi)) return;
        FillCategoryMenu(mi, _vm.CategoryTargets(mi.DataContext as SavedApp));
    }

    /// <summary>Detail pane "Category: …" and the bulk bar's "Category…" button: the same choices in a drop-down.</summary>
    private void CategoryButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button b) return;
        var cm = new ContextMenu { PlacementTarget = b, Placement = PlacementMode.Bottom };
        FillCategoryMenu(cm, _vm.CategoryTargets(b.DataContext as SavedApp));
        cm.IsOpen = true;
    }

    /// <summary>The category headings are shared: this one belongs to the Processes list (else the Saved list).</summary>
    private bool InProcessList(DependencyObject d)
    {
        for (var p = d; p != null; p = System.Windows.Media.VisualTreeHelper.GetParent(p))
            if (p is ListBox lb) return ReferenceEquals(lb, ProcessList);
        return false;
    }

    private static string GroupNameOf(object? dataContext) => (dataContext as CollectionViewGroup)?.Name?.ToString() ?? "";

    private void CategoryHeader_Loaded(object sender, RoutedEventArgs e)
    {
        if (sender is not ToggleButton t) return;
        var g = GroupNameOf(t.DataContext);
        t.IsChecked = !(InProcessList(t) ? _vm.IsProcessGroupCollapsed(g) : _vm.IsCategoryCollapsed(g));
    }

    private void CategoryHeader_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not ToggleButton t) return;
        if (InProcessList(t)) _vm.SetProcessGroupCollapsed(GroupNameOf(t.DataContext), t.IsChecked != true);
        else _vm.SetCategoryCollapsed(GroupNameOf(t.DataContext), t.IsChecked != true);
    }

    /// <summary>The heading's category as stored: "" for the No category heading.</summary>
    private static string StoredCategory(string groupName) => groupName == SavedCategories.NoCategory ? "" : groupName;

    /// <summary>
    /// Heading menu: Start all / Resume only while something of the category can start, Stop all / Pause only while something
    /// runs; the No category heading has nothing to rename or remove, so those two are hidden there.
    /// </summary>
    private void CategoryHeaderMenu_Opened(object sender, RoutedEventArgs e)
    {
        if (sender is not ContextMenu cm || cm.PlacementTarget is not FrameworkElement head) return;
        var category = StoredCategory(GroupNameOf(head.DataContext));
        var (canStart, canStop) = _vm.CategoryRunState(category, InProcessList(head));
        foreach (var i in cm.Items.OfType<FrameworkElement>())
        {
            switch (i.Name)
            {
                case "CatStart" or "CatResume": i.IsEnabled = canStart; break;
                case "CatStop" or "CatPause": i.IsEnabled = canStop; break;
                case "CatNamedSeparator" or "CatRename" or "CatRemove": i.Visibility = category.Length > 0 ? Visibility.Visible : Visibility.Collapsed; break;
            }
        }
    }

    private async void CategoryRun_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not MenuItem { Parent: ContextMenu { PlacementTarget: FrameworkElement head } } mi) return;
        var verb = mi.Name switch { "CatStart" => "start", "CatStop" => "stop", "CatPause" => "pause", "CatResume" => "resume", _ => "" };
        if (verb.Length > 0) await _vm.CategoryActionAsync(StoredCategory(GroupNameOf(head.DataContext)), InProcessList(head), verb);
    }

    private static string HeaderGroupOf(object sender) =>
        GroupNameOf(((sender as MenuItem)?.Parent as ContextMenu)?.PlacementTarget is FrameworkElement fe ? fe.DataContext : null);

    private async void RenameCategory_Click(object sender, RoutedEventArgs e)
    {
        var g = HeaderGroupOf(sender);
        if (g.Length > 0 && g != SavedCategories.NoCategory) await _vm.RenameCategoryAsync(g);
    }

    private void RemoveCategory_Click(object sender, RoutedEventArgs e)
    {
        var g = HeaderGroupOf(sender);
        if (g.Length > 0 && g != SavedCategories.NoCategory) _vm.RemoveCategory(g);
    }

    private void Splitter_DragCompleted(object sender, DragCompletedEventArgs e) => _vm.Settings.DetailWidth = DetailColumn.ActualWidth;

    // ---------- detail / logs ----------

    private void Tab_Checked(object sender, RoutedEventArgs e)
    {
        if (sender is RadioButton { Tag: string t }) _vm.DetailTab = t;
    }

    private void Stream_Checked(object sender, RoutedEventArgs e)
    {
        if (sender is RadioButton { Tag: string t }) _vm.LogStream = t;
    }

    private void Pause_Changed(object sender, RoutedEventArgs e)
    {
        _vm.PauseLogs = PauseToggle.IsChecked == true;
        if (!_vm.PauseLogs) ScrollLogsToEnd();
    }

    private ScrollViewer? _logScroll;
    private void ScrollLogsToEnd()
    {
        if (_vm.PauseLogs || LogList.Items.Count == 0) return;
        _logScroll ??= FindChild<ScrollViewer>(LogList);
        if (_logScroll != null)
        {
            // Follow only while the user is at (or near) the bottom.
            bool atBottom = _logScroll.VerticalOffset >= _logScroll.ScrollableHeight - 40 || _logScroll.ScrollableHeight == 0;
            if (!atBottom && !_forceScroll) return;
            _forceScroll = false;
            Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, () => _logScroll.ScrollToEnd());
        }
        else LogList.ScrollIntoView(LogList.Items[^1]);
    }
    private bool _forceScroll = true;

    private static T? FindChild<T>(DependencyObject root) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var c = VisualTreeHelper.GetChild(root, i);
            if (c is T t) return t;
            var r = FindChild<T>(c);
            if (r != null) return r;
        }
        return null;
    }

    private void LogList_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.C && Keyboard.Modifiers == ModifierKeys.Control)
        {
            var sb = new StringBuilder();
            foreach (var l in LogList.SelectedItems.Cast<LogLine>().OrderBy(l => LogList.Items.IndexOf(l))) sb.AppendLine(l.Text);
            try { Clipboard.SetText(sb.ToString()); } catch { }
            e.Handled = true;
        }
        else if (e.Key == Key.A && Keyboard.Modifiers == ModifierKeys.Control) { LogList.SelectAll(); e.Handled = true; }
        else if (e.Key == Key.End) { _forceScroll = true; ScrollLogsToEnd(); }
    }

    // ---------- dialog ----------

    private void DialogOk_Click(object sender, RoutedEventArgs e) => _vm.CloseDialog(true);
    private void DialogCancel_Click(object sender, RoutedEventArgs e) => _vm.CloseDialog(false);

    // ---------- settings ----------

    private void LoadSettingsUi()
    {
        _loadingSettings = true;
        var s = _vm.Settings;
        (s.Theme switch { "Dark" => ThemeDark, "Light" => ThemeLight, _ => ThemeSystem }).IsChecked = true;
        Select(MetricsBox, s.MetricsIntervalSec.ToString(), 1);
        Select(ListIntervalBox, s.ListIntervalSec.ToString(), 1);
        ElevatedTaskSwitch.IsChecked = false;
        _ = RefreshTaskSwitch();
        _loadingSettings = false;
    }

    private async System.Threading.Tasks.Task RefreshTaskSwitch() => ElevatedTaskSwitch.IsChecked = await Elevation.ElevatedTaskIsMineAsync();

    private static void Select(ComboBox box, string tag, int fallback)
    {
        foreach (ComboBoxItem i in box.Items) if ((string)i.Tag == tag) { box.SelectedItem = i; return; }
        box.SelectedIndex = fallback;
    }

    private void Theme_Checked(object sender, RoutedEventArgs e)
    {
        if (_loadingSettings || sender is not RadioButton { Tag: string t }) return;
        _vm.Settings.Theme = t;
        ThemeManager.Apply(t);
    }

    private void Interval_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_loadingSettings || MetricsBox == null || ListIntervalBox == null) return;
        if (MetricsBox.SelectedItem is ComboBoxItem { Tag: string m }) _vm.Settings.MetricsIntervalSec = int.Parse(m);
        if (ListIntervalBox.SelectedItem is ComboBoxItem { Tag: string l }) _vm.Settings.ListIntervalSec = int.Parse(l);
        _vm.ApplyIntervals();
    }

    private async void ElevatedTask_Click(object sender, RoutedEventArgs e)
    {
        bool want = ElevatedTaskSwitch.IsChecked == true;
        var r = want ? await Elevation.RegisterElevatedTaskAsync() : await Elevation.UnregisterElevatedTaskAsync();
        if (!r.Ok) App.Toast("Could not update the task", r.Output, ToastKind.Error);
        else App.Toast(want ? "Elevated launch enabled" : "Elevated launch removed",
            want ? "Starting ampm2 normally now opens it as administrator without a prompt." : "ampm2 starts non-elevated again.", ToastKind.Success);
        await RefreshTaskSwitch();
    }

    private void Overlay_MouseDown(object sender, MouseButtonEventArgs e) => _vm.CloseSettingsCommand.Execute(null);
    private void AboutOverlay_MouseDown(object sender, MouseButtonEventArgs e) => _vm.AboutOpen = false;
    private void Card_MouseDown(object sender, MouseButtonEventArgs e) => e.Handled = true;
}
