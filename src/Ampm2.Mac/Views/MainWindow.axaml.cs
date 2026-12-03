using System;
using System.ComponentModel;
using System.Linq;
using System.Text;
using Ampm2.Mac.ViewModels;
using Avalonia.Controls;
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
                Dispatcher.UIThread.Post(() => { WindowState = RestoreState; App.HideMainWindow(); });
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

    /// <summary>Row menu ▸ Category: every category (the current one checked), No category, New category….</summary>
    private void SavedRowMenu_Opening(object? sender, CancelEventArgs e)
    {
        if (sender is not ContextMenu menu || menu.DataContext is not SavedRow row) return;
        var sub = menu.Items.OfType<MenuItem>().FirstOrDefault(m => m.Tag as string == "category");
        if (sub == null) return;
        var targets = _vm.SavedTargets(row);
        sub.Items.Clear();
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

    /// <summary>The No category heading has nothing to rename or remove.</summary>
    private void GroupMenu_Opening(object? sender, CancelEventArgs e)
    {
        if (sender is ContextMenu { DataContext: SavedGroup { IsNamed: false } }) e.Cancel = true;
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

    protected override void OnClosing(WindowClosingEventArgs e)
    {
        if (WindowState == WindowState.Normal) { _vm.Settings.Width = Width; _vm.Settings.Height = Height; }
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
