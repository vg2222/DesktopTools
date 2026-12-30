using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using DesktopTools.Core;
using DesktopTools.Localization;
using DesktopTools.Native;
using Microsoft.Win32;

namespace DesktopTools.UI;

// Hosted inside the existing effects dialog. Edits take effect immediately,
// so closing the dialog from the backdrop never discards a selection.
internal sealed class SnowExceptionsView : DockPanel
{
    private readonly TextBox input = new() { MinHeight = 34, Padding = new Thickness(34, 4, 36, 4),
        Tag = "snow-app-name", VerticalContentAlignment = VerticalAlignment.Center };
    private readonly StackPanel rows = new();
    private readonly ScrollViewer scroll = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false };
    private readonly TextBlock placeholder = Ui.Text(L.T("Search or enter an .exe name"), 13, muted: true);
    private readonly Button add;
    private readonly Dictionary<string, SnowApp> apps;
    private readonly Dictionary<string, (string Label, BitmapSource? Icon)> details = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<SnowWindowPreview> previews = [];
    private Window? host;
    private bool pendingLayout;
    internal int LivePreviews => previews.Count(p => p.Live);
    private readonly Func<string[], bool> commit;
    private string[] names;
    private string? singleMatch;

    internal SnowExceptionsView(string[] names, SnowApp[] running, Func<string[], bool> commit, Action back)
    {
        this.names = names;
        apps = running.ToDictionary(a => a.Name, StringComparer.OrdinalIgnoreCase);
        this.commit = commit;
        Margin = new Thickness(20, 16, 20, 16);
        var top = new StackPanel();
        SetDock(top, Dock.Top);
        Children.Add(top);
        var header = new DockPanel();
        var done = Ui.Button(L.T("Done"), back);
        WinterEffectsMenu.Compact(done);
        done.Tag = "snow-app-done";
        done.Margin = new Thickness(12, 0, 0, 0);
        SetDock(done, Dock.Right);
        header.Children.Add(done);
        header.Children.Add(Ui.Text(L.T("App exceptions"), 19, true));
        top.Children.Add(header);
        var hint = Ui.Text(L.T("While an excluded app is active, snow pauses on its display, even in fullscreen."), 13, muted: true);
        hint.Margin = new Thickness(0, 5, 0, 12);
        top.Children.Add(hint);

        var tools = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
        var browse = Ui.Button(L.T("Browse"), Browse);
        browse.Tag = "snow-app-browse";
        add = Ui.Button(L.T("Add"), AddTyped, true);
        add.Tag = "snow-app-add";
        foreach (var button in new[] { browse, add })
        {
            WinterEffectsMenu.Compact(button);
            button.Margin = new Thickness(8, 0, 0, 0);
            SetDock(button, Dock.Right);
            tools.Children.Add(button);
        }
        var search = new Grid();
        placeholder.IsHitTestVisible = false;
        placeholder.Margin = new Thickness(35, 0, 8, 0);
        var glass = Ui.Icon("Search", 14);
        glass.HorizontalAlignment = HorizontalAlignment.Left;
        glass.Margin = new Thickness(12, 0, 0, 0);
        AutomationProperties.SetName(input, placeholder.Text);
        search.Children.Add(input);
        search.Children.Add(glass);
        search.Children.Add(placeholder);
        search.Children.Add(Ui.SearchClearButton(input));
        tools.Children.Add(search);
        top.Children.Add(tools);
        scroll.Content = rows;
        Children.Add(scroll);
        input.TextChanged += (_, _) => Render();
        input.KeyDown += (_, e) =>
        {
            if (e.Key != Key.Enter) return;
            e.Handled = true;
            if (add.IsEnabled) AddTyped();
            else if (singleMatch != null) Change([.. names, singleMatch]);
        };
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.Escape || Keyboard.Modifiers != ModifierKeys.None) return;
            e.Handled = true;
            if (input.Text.Length > 0) input.Clear();
            else back();
        };
        scroll.ScrollChanged += (_, _) => QueuePreviews();
        Loaded += (_, _) =>
        {
            host = Window.GetWindow(this);
            if (host != null)
            {
                host.SizeChanged += LayoutChanged;
                host.StateChanged += LayoutChanged;
                host.Activated += LayoutChanged;
                host.DpiChanged += LayoutChanged;
            }
            input.Focus();
            QueuePreviews();
            ReadDetails(apps.Values.ToArray());
        };
        IsVisibleChanged += (_, _) => QueuePreviews();
        Unloaded += (_, _) => ReleasePreviews();
        Render();
    }

    private void LayoutChanged(object? sender, EventArgs e) => QueuePreviews();

    private void QueuePreviews()
    {
        if (pendingLayout || host == null) return;
        pendingLayout = true;
        Dispatcher.InvokeAsync(() =>
        {
            pendingLayout = false;
            if (host == null || !IsLoaded) return;
            foreach (var preview in previews) preview.Sync(host, scroll);
        }, DispatcherPriority.Loaded);
    }

    internal void ReleasePreviews()
    {
        if (host != null)
        {
            host.SizeChanged -= LayoutChanged;
            host.StateChanged -= LayoutChanged;
            host.Activated -= LayoutChanged;
            host.DpiChanged -= LayoutChanged;
            host = null;
        }
        foreach (var preview in previews) preview.Dispose();
    }

    private async void ReadDetails(SnowApp[] source)
    {
        if (source.Length == 0) return;
        // Shell icons and version resources can involve disk I/O. Never do
        // that work on a snow frame or while handling a search keystroke.
        var loaded = await Task.Run(() => source.Select(app => (app.Name, Details: app.ReadDetails())).ToArray());
        if (host == null) return;
        foreach (var item in loaded) details[item.Name] = item.Details;
        Render(resetScroll: false);
    }

    private void Browse()
    {
        var picker = new OpenFileDialog
        {
            Title = L.T("App exceptions"), Filter = L.T("Applications") + " (*.exe)|*.exe",
            Multiselect = true, CheckFileExists = true
        };
        if (picker.ShowDialog(Window.GetWindow(this)) != true) return;
        var selected = new List<SnowApp>();
        foreach (string path in picker.FileNames)
        {
            if (SnowAppNames.Parse(path) is not { } name || apps.ContainsKey(name)) continue;
            var app = new SnowApp(name, ImagePath: path);
            apps.Add(name, app);
            selected.Add(app);
        }
        Change([.. names, .. picker.SafeFileNames]);
        ReadDetails(selected.ToArray());
    }

    private void AddTyped()
    {
        if (SnowAppNames.Parse(input.Text, allowBareName: true) is { } name) Change([.. names, name]);
    }

    private void Change(string[] next)
    {
        next = SnowAppNames.Normalize(next);
        if (!names.SequenceEqual(next, StringComparer.OrdinalIgnoreCase) && !commit(next)) return;
        names = next;
        if (input.Text.Length != 0) input.Clear();
        else Render();
        input.Focus();
    }

    private void Render(bool resetScroll = true)
    {
        string filter = input.Text.Trim();
        placeholder.Visibility = input.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        var selected = new HashSet<string>(names, StringComparer.OrdinalIgnoreCase);
        foreach (var preview in previews) preview.Dispose();
        previews.Clear();
        rows.Children.Clear();
        bool Matches(string name) => name.Contains(filter, StringComparison.OrdinalIgnoreCase) ||
            details.TryGetValue(name, out var item) && item.Label.Contains(filter, StringComparison.CurrentCultureIgnoreCase);
        var excluded = names.Where(Matches).ToArray();
        var matches = apps.Values.Where(app => app.Handle != 0 && !selected.Contains(app.Name) && Matches(app.Name))
            .Select(app => app.Name).ToArray();
        singleMatch = filter.Length > 0 && excluded.Length == 0 && matches.Length == 1 ? matches[0] : null;
        Section(L.T("Excluded apps"), excluded, true);
        Section(L.T("Running apps"), matches, false);
        // A search result already has one explicit action. Offer a manual
        // executable name only when no listed app matches the typed text.
        string? typed = SnowAppNames.Parse(filter, allowBareName: true);
        add.IsEnabled = rows.Children.Count == 0 && typed != null && !selected.Contains(typed);
        add.Visibility = add.IsEnabled ? Visibility.Visible : Visibility.Collapsed;
        if (rows.Children.Count == 0)
        {
            var empty = Ui.Text(add.IsEnabled ? typed! : L.T(filter.Length == 0 ? "No apps excluded" : "No results"), 13, muted: true);
            empty.Margin = new Thickness(4, 16, 4, 0);
            rows.Children.Add(empty);
        }
        if (resetScroll) scroll.ScrollToTop();
        QueuePreviews();
    }

    private void Section(string title, string[] entries, bool excluded)
    {
        if (entries.Length == 0) return;
        var heading = Ui.Text($"{title}  ·  {entries.Length}", 12, true, true);
        heading.Margin = new Thickness(1, 10, 0, 6);
        rows.Children.Add(heading);
        var list = new StackPanel();
        var card = new Border { Child = list, CornerRadius = DesignTokens.PanelRadius, Padding = new Thickness(10, 4, 10, 4) };
        card.SetResourceReference(Border.BackgroundProperty, "Card");
        rows.Children.Add(card);
        foreach (var name in entries)
        {
            var row = new DockPanel { MinHeight = 58 };
            string action = L.T(excluded ? "Remove" : "Add");
            var button = Ui.Button(action,
                () => Change(excluded ? names.Where(n => n != name).ToArray() : [.. names, name]));
            WinterEffectsMenu.Compact(button);
            AutomationProperties.SetName(button, action + " · " + name);
            button.Tag = excluded ? "snow-app-remove" : "snow-app-select";
            button.Margin = new Thickness(8, 0, 0, 0);
            if (excluded) button.Background = Brushes.Transparent;
            SetDock(button, Dock.Right);
            row.Children.Add(button);
            var app = apps.GetValueOrDefault(name) ?? new SnowApp(name);
            details.TryGetValue(name, out var info);
            var preview = new SnowWindowPreview(app, info.Icon);
            previews.Add(preview);
            SetDock(preview, Dock.Left);
            row.Children.Add(preview);
            var labels = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var label = Ui.Text(info.Label ?? Path.GetFileNameWithoutExtension(name), 14, true);
            var file = Ui.Text(name, 12, muted: true);
            file.Margin = new Thickness(0, 2, 0, 0);
            foreach (var text in new[] { label, file })
            {
                text.TextWrapping = TextWrapping.NoWrap;
                text.TextTrimming = TextTrimming.CharacterEllipsis;
                labels.Children.Add(text);
            }
            Ui.Tip(labels, name);
            row.Children.Add(labels);
            list.Children.Add(row);
        }
    }
}
