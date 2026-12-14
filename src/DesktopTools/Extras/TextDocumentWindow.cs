using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using DesktopTools.Core;
using DesktopTools.Localization;
using DesktopTools.UI;
using DesktopTools.Native;
using Microsoft.Win32;

namespace DesktopTools.Extras;

internal sealed partial class TextDocumentWindow : Window
{
    private LocalTextFile file = new();
    private readonly TextBox editor = new()
    {
        Name = "DocumentText", AcceptsReturn = true, AcceptsTab = true, TextWrapping = TextWrapping.Wrap, FontSize = 15,
        Padding = new Thickness(12, 10, 16, 16), VerticalContentAlignment = VerticalAlignment.Top,
        BorderThickness = new Thickness(0), Background = Brushes.Transparent, IsInactiveSelectionHighlightEnabled = true,
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto, UndoLimit = 100, FocusVisualStyle = null
    };
    private readonly TextBlock position = Ui.Text("", 12, muted: true);
    private readonly TextBlock format = Ui.Text("", 12, muted: true);
    private readonly TextBlock count = Ui.Text("", 12, muted: true);
    private readonly TextBlock name = Ui.Text("", 14, true);
    private readonly MarkdownSurface surface;
    private readonly DocumentLineNumbers lines;
    private readonly Button zoomReset, wrap;
    private int zoom = 100;
    private bool Dirty => editor.Text != file.Text;

    internal TextDocumentWindow()
    {
        var area = SystemParameters.WorkArea;
        MinWidth = Math.Min(420, area.Width); MinHeight = Math.Min(320, area.Height);
        Width = Math.Clamp(area.Width * .78, MinWidth, 1080);
        Height = Math.Clamp(area.Height * .83, MinHeight, 860);
        Icon = Ui.AppWindowIcon();
        UtilityWindowChrome.EnableBackdrop(this);
        UseLayoutRounding = true;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        SetResourceReference(BackgroundProperty, "Surface");
        var layout = new DockPanel();
        layout.SetResourceReference(Panel.BackgroundProperty, "Surface");
        void Add(UIElement part, Dock dock = Dock.Top)
        {
            DockPanel.SetDock(part, dock);
            layout.Children.Add(part);
        }

        name.TextWrapping = TextWrapping.NoWrap;
        name.TextTrimming = TextTrimming.CharacterEllipsis;
        name.Margin = new Thickness(0, 0, 12, 0);
        var caption = UtilityWindowChrome.Header(this, "", Close, L.T("Close"), allowMinimize: true,
            allowMaximize: true, icon: "File", titleBlock: name);
        caption.Name = "DocumentCaption";
        caption.Height = 52;
        caption.Margin = new Thickness(16, 0, 6, 0);
        Add(caption);

        var source = new DockPanel();
        editor.SetResourceReference(Control.FontFamilyProperty, "MonoFont");
        Motion.SetFeedback(editor, false);
        AutomationProperties.SetName(editor, L.T("Text"));
        lines = new DocumentLineNumbers(editor);
        source.Children.Add(lines);
        source.Children.Add(editor);
        var mode = new StackPanel { Orientation = Orientation.Horizontal };
        surface = new MarkdownSurface(editor, source, mode);
        Add(Commands(mode));
        Add(BuildFindBar());
        zoomReset = StatusButton("100%", L.T("Reset zoom") + " (Ctrl+0)", () => SetZoom(100));
        zoomReset.Name = "DocumentZoom";
        wrap = StatusButton("↩", L.T("Word wrap") + " (Alt+Z)", ToggleWrap);
        wrap.Name = "DocumentWrap";
        wrap.FontSize = 16;
        wrap.SetResourceReference(Control.BackgroundProperty, "Selected");
        Add(Status(), Dock.Bottom);
        var paper = new Border
        {
            Child = surface, Margin = new Thickness(12, 0, 12, 0), CornerRadius = DesignTokens.PanelRadius,
            Padding = new Thickness(4, 5, 4, 5), BorderThickness = new Thickness(1)
        };
        paper.SetResourceReference(Border.BackgroundProperty, "Card");
        paper.SetResourceReference(Border.BorderBrushProperty, "Divider");
        layout.Children.Add(paper);
        Content = layout;
        AllowDrop = true;
        PreviewDragOver += (_, e) =>
        {
            if (!e.Data.GetDataPresent(DataFormats.FileDrop, false)) return;
            e.Effects = DragDropEffects.Copy; e.Handled = true;
        };
        PreviewDrop += (_, e) =>
        {
            if (!e.Data.GetDataPresent(DataFormats.FileDrop, false)) return;
            e.Handled = true;
            if (e.Data.GetData(DataFormats.FileDrop, false) is string[] { Length: 1 } paths) Open(paths[0]);
        };
        PreviewKeyDown += OnEditorKey;
        surface.PreviewMouseWheel += (_, e) =>
        {
            if (Keyboard.Modifiers != ModifierKeys.Control || e.Delta == 0) return;
            e.Handled = true;
            SetZoom(zoom + Math.Sign(e.Delta) * 10);
        };
        Closing += (_, e) =>
        {
            if (shutdownReview?.Committed == true) return;
            if (shutdownReview != null || !CanDiscard()) e.Cancel = true;
        };
        shutdownReview?.Pause(this);
        editor.TextChanged += (_, _) => UpdateTitle();
        editor.SelectionChanged += (_, _) => UpdatePosition();
        editor.IsVisibleChanged += (_, _) =>
        {
            if (surface.IsPreview && findBar.IsVisible) HideFind();
            UpdatePosition();
        };
        Loaded += (_, _) => { if (editor.IsVisible) editor.Focus(); };
        PreviewMouseWheel += (_, e) =>
        {
            if (!Keyboard.Modifiers.HasFlag(ModifierKeys.Control) || e.Delta == 0) return;
            SetZoom(zoom + (e.Delta > 0 ? 10 : -10));
            e.Handled = true;
        };
        SetZoom(100);
        UpdateTitle();
    }

    private FrameworkElement Commands(StackPanel mode)
    {
        var bar = new DockPanel { Margin = new Thickness(14, 2, 14, 10) };
        DockPanel.SetDock(mode, Dock.Right);
        bar.Children.Add(mode);
        var tools = new StackPanel { Orientation = Orientation.Horizontal };
        var space = new Border { Child = tools };
        bar.Children.Add(space);
        var labels = new List<(UIElement Label, double Width)>();
        Button Command(string glyph, string text, string? shortcut, Action run)
        {
            var button = Ui.ActionButton(glyph, text, run, ButtonKind.Ghost);
            DesignTokens.SetButtonRadius(button, DesignTokens.CompactRadius);
            button.Padding = new Thickness(9, 4, 9, 4);
            button.Margin = new Thickness(0, 0, 2, 0);
            button.MinHeight = 32;
            Ui.Tip(button, shortcut == null ? text : text + " (" + shortcut + ")");
            var label = ((StackPanel)button.Content).Children[1];
            label.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            labels.Add((label, label.DesiredSize.Width));
            label.Visibility = Visibility.Collapsed;
            tools.Children.Add(button);
            return button;
        }
        void Separator()
        {
            var rule = new Border { Width = 1, Height = 17, Margin = new Thickness(6, 0, 6, 0) };
            rule.SetResourceReference(Border.BackgroundProperty, "Stroke");
            tools.Children.Add(rule);
        }
        Command("Plus", L.T("New"), "Ctrl+N", () => new TextDocumentWindow { Topmost = Topmost }.Show());
        Command("Folder", L.T("Open"), "Ctrl+O", Browse);
        Command("Save", L.T("Save"), "Ctrl+S", () => Save(false));
        Command("File", L.T("Save as"), "Ctrl+Shift+S", () => Save(true));
        Separator();
        var undo = Tool("Undo", L.T("Undo") + " (Ctrl+Z)", () => ApplyHistory(false));
        var redo = Tool("Redo", L.T("Redo") + " (Ctrl+Y / Ctrl+Shift+Z)", () => ApplyHistory(true));
        tools.Children.Add(undo);
        tools.Children.Add(redo);
        Separator();
        var find = Command("Search", L.T("Find text"), "Ctrl+F", () => ShowFind(false));
        find.Name = "DocumentFind";
        var association = Command("Settings", L.T("Default app for .md files"), null,
            () => MarkdownDefaultDialog.ChooseDefault(this));
        association.Name = "MarkdownDefault";
        void Fit()
        {
            // Reserve room for every icon first. Reveal translated labels only when the group fits.
            double available = space.ActualWidth - (association.Visibility == Visibility.Visible ? 315 : 280);
            double files = labels.Take(4).Sum(entry => entry.Width);
            bool showFiles = available >= files;
            for (int i = 0; i < 4; i++) labels[i].Label.Visibility = showFiles ? Visibility.Visible : Visibility.Collapsed;
            available -= files;
            foreach (var (label, width) in labels.Skip(4))
            {
                available -= width;
                label.Visibility = available >= 0 ? Visibility.Visible : Visibility.Collapsed;
            }
        }
        void RefreshAssociation()
        {
            association.Visibility = MarkdownAssociation.IsDefault() ? Visibility.Collapsed : Visibility.Visible;
            Fit();
        }
        void RefreshHistory()
        {
            undo.IsEnabled = editor.CanUndo;
            redo.IsEnabled = editor.CanRedo;
        }
        editor.TextChanged += (_, _) => Dispatcher.InvokeAsync(RefreshHistory);
        space.SizeChanged += (_, _) => Fit();
        Activated += (_, _) => RefreshAssociation();
        RefreshAssociation();
        RefreshHistory();
        return bar;
    }

    private static Button StatusButton(string text, string label, Action click)
    {
        var button = Ui.Button(text, click, ButtonKind.Ghost);
        button.MinHeight = button.Height = 25;
        button.MinWidth = 28;
        button.Margin = new Thickness(1, 0, 1, 0);
        button.Padding = new Thickness(6, 0, 6, 0);
        button.FontSize = 12;
        button.SetResourceReference(Control.ForegroundProperty, "Muted");
        DesignTokens.SetButtonRadius(button, DesignTokens.CompactRadius);
        Ui.SetGlyph(button, null);
        Ui.Tip(button, label);
        AutomationProperties.SetName(button, label);
        return button;
    }

    private FrameworkElement Status()
    {
        var status = new DockPanel { Margin = new Thickness(20, 5, 16, 6) };
        var controls = new StackPanel { Orientation = Orientation.Horizontal };
        DockPanel.SetDock(controls, Dock.Right);
        status.Children.Add(controls);
        var minus = StatusButton("−", L.T("Zoom out") + " (Ctrl+−)", () => SetZoom(zoom - 10));
        var plus = StatusButton("+", L.T("Zoom in") + " (Ctrl++)", () => SetZoom(zoom + 10));
        minus.FontSize = plus.FontSize = 16;
        controls.Children.Add(wrap);
        controls.Children.Add(minus);
        controls.Children.Add(zoomReset);
        controls.Children.Add(plus);
        format.Margin = new Thickness(8, 0, 12, 0);
        DockPanel.SetDock(format, Dock.Right);
        status.Children.Add(format);
        position.Margin = new Thickness(0, 0, 16, 0);
        DockPanel.SetDock(position, Dock.Left);
        status.Children.Add(position);
        status.Children.Add(count);
        foreach (var item in new[] { position, count, format })
        {
            item.TextWrapping = TextWrapping.NoWrap;
            item.TextTrimming = TextTrimming.CharacterEllipsis;
        }
        status.SizeChanged += (_, _) =>
        {
            minus.Visibility = plus.Visibility = status.ActualWidth >= 500 ? Visibility.Visible : Visibility.Collapsed;
            count.Visibility = status.ActualWidth >= 590 || surface.IsPreview ? Visibility.Visible : Visibility.Collapsed;
        };
        return status;
    }

    private void SetZoom(int percent)
    {
        zoom = Math.Clamp(percent, 60, 200);
        editor.FontSize = 15 * zoom / 100d;
        System.Windows.Documents.Block.SetLineHeight(editor, 23 * zoom / 100d);
        surface.SetZoom(zoom);
        lines.Refresh();
        zoomReset.Content = zoom + "%";
    }

    private void ToggleWrap()
    {
        bool on = editor.TextWrapping == TextWrapping.NoWrap;
        editor.TextWrapping = on ? TextWrapping.Wrap : TextWrapping.NoWrap;
        editor.HorizontalScrollBarVisibility = on ? ScrollBarVisibility.Disabled : ScrollBarVisibility.Auto;
        wrap.SetResourceReference(Control.BackgroundProperty, on ? "Selected" : "Surface");
        lines.Refresh();
        editor.Focus();
    }

    private void OnEditorKey(object sender, KeyEventArgs e)
    {
        var modifiers = Keyboard.Modifiers;
        bool inFind = findBar.IsKeyboardFocusWithin;
        if (e.Key == Key.Escape && findBar.IsVisible) HideFind();
        else if (e.Key == Key.F3 && modifiers is ModifierKeys.None or ModifierKeys.Shift) FindNext(modifiers == ModifierKeys.Shift);
        else if (modifiers == ModifierKeys.Alt && e.SystemKey == Key.Z && !surface.IsPreview) ToggleWrap();
        else if (modifiers == (ModifierKeys.Control | ModifierKeys.Shift))
        {
            if (e.Key == Key.S) Save(true);
            else if (!inFind && e.Key == Key.Z) ApplyHistory(true);
            else if (e.Key == Key.E && surface.Enabled) surface.ToggleSplit();
            else if (e.Key == Key.X && editor.IsKeyboardFocusWithin && surface.Enabled) surface.InsertMarkup("~~", "~~");
            else return;
        }
        else if (modifiers == ModifierKeys.Control)
        {
            switch (e.Key)
            {
                case Key.N: new TextDocumentWindow { Topmost = Topmost }.Show(); break;
                case Key.S: Save(false); break;
                case Key.O: Browse(); break;
                case Key.F: ShowFind(false); break;
                case Key.H: ShowFind(true); break;
                case Key.E when surface.Enabled: surface.TogglePreview(); break;
                case Key.Add or Key.OemPlus: SetZoom(zoom + 10); break;
                case Key.Subtract or Key.OemMinus: SetZoom(zoom - 10); break;
                case Key.D0 or Key.NumPad0: SetZoom(100); break;
                case Key.Z or Key.Y when !inFind: ApplyHistory(e.Key == Key.Y); break;
                case Key.B when editor.IsKeyboardFocusWithin && surface.Enabled: surface.InsertMarkup("**", "**"); break;
                case Key.I when editor.IsKeyboardFocusWithin && surface.Enabled: surface.InsertMarkup("*", "*"); break;
                case Key.K when editor.IsKeyboardFocusWithin && surface.Enabled: surface.InsertMarkup("[", "]()"); break;
                default: return;
            }
        }
        else return;
        e.Handled = true;
    }

    internal void ApplyHistory(bool redo)
    {
        if (redo ? !editor.CanRedo : !editor.CanUndo) return;
        if (!editor.IsVisible) surface.ShowPreview(false);
        editor.Focus();
        if (redo) editor.Redo(); else editor.Undo();
    }

    private static Button Tool(string icon, string label, Action click)
    {
        var button = Ui.IconButton(icon, label, click);
        button.Width = button.Height = button.MinHeight = 30;
        button.Padding = new Thickness(7);
        button.Margin = new Thickness(1, 0, 1, 0);
        button.Content = Ui.Icon(icon, 16);
        return button;
    }

    private void UpdateTitle()
    {
        bool dirty = Dirty;
        name.Text = (dirty ? "●  " : "") + (Path.GetFileName(file.FileName) ?? L.T("Text editor"));
        AutomationProperties.SetItemStatus(name, dirty ? L.T("Unsaved changes") : "");
        name.ToolTip = file.FileName;
        Title = name.Text + " — DesktopTools";
        string type = Path.GetExtension(file.FileName)?.TrimStart('.').ToUpperInvariant() ?? "MD";
        format.Text = $"{type}   ·   {file.LineEnding}   ·   {file.EncodingName}";
        count.Text = L.F($"{editor.Text.Length:N0} characters");
        UpdatePosition();
    }

    private void UpdatePosition()
    {
        wrap.Visibility = position.Visibility = surface.IsPreview ? Visibility.Collapsed : Visibility.Visible;
        count.Visibility = surface.IsPreview || ActualWidth >= 626 ? Visibility.Visible : Visibility.Collapsed;
        if (surface.IsPreview) return;
        var (line, column) = lines.Position(editor.CaretIndex);
        position.Text = L.F($"Ln {line}, Col {column}");
    }

    // WPF ignores Closing cancellation once Application.Shutdown has started.
    // Review every draft first. Keep even discarded drafts open until the whole
    // transaction succeeds, including the installer handshake on an update.
    private static ShutdownReview? shutdownReview;
    internal static ShutdownReview? ReviewShutdown()
    {
        if (shutdownReview != null) return null;
        var review = shutdownReview = new ShutdownReview();
        try
        {
            foreach (var document in Application.Current.Windows.OfType<TextDocumentWindow>().ToArray())
            {
                if (document.Dirty)
                {
                    if (document.WindowState == WindowState.Minimized) document.WindowState = WindowState.Normal;
                    document.Activate();
                    if (!document.CanDiscard()) { review.Dispose(); return null; }
                }
                review.Pause(document);
            }
            return review;
        }
        catch { review.Dispose(); throw; }
    }

    internal sealed class ShutdownReview : IDisposable
    {
        private readonly List<TextDocumentWindow> paused = [];
        internal bool Committed { get; private set; }
        internal void Pause(TextDocumentWindow document)
        {
            if (!document.IsEnabled) return;
            paused.Add(document);
            document.IsEnabled = false;
        }
        internal void Shutdown()
        {
            Committed = true;
            try { Application.Current.Shutdown(); }
            catch { Committed = false; throw; }
        }
        public void Dispose()
        {
            if (Committed || shutdownReview != this) return;
            shutdownReview = null;
            foreach (var document in paused) document.IsEnabled = true;
        }
    }

    private bool CanDiscard()
    {
        if (!Dirty) return true;
        var dialog = new AutomationSaveChangesWindow(
            () => Save(false) ? null : L.T("Could not save your changes"),
            Path.GetFileName(file.FileName) ?? "") { Owner = this };
        dialog.ShowDialog();
        return dialog.Choice is AutomationSaveChoice.Saved or AutomationSaveChoice.Discard;
    }

    private void Browse()
    {
        var picker = new OpenFileDialog { Filter = "MD, TXT, LOG|*.md;*.txt;*.log", DereferenceLinks = false };
        if (picker.ShowDialog(this) == true) Open(picker.FileName);
    }

    // Keep consent in memory only, scoped to this path and exact file contents.
    private static readonly Dictionary<string, string> accepted = new(StringComparer.OrdinalIgnoreCase);
    private static bool ConfirmSource(string path, Window? owner)
    {
        if (!LocalTextFile.NeedsSourceWarning(path)) return true;
        string? fingerprint = LocalTextFile.Fingerprint(path);
        if (fingerprint != null && accepted.TryGetValue(path, out var previous) && previous == fingerprint) return true;
        var prompt = new ConfirmationDialog(L.T("Text editor"), TrustMessage(path), L.T("Open"), "File", "Folder")
        {
            Owner = owner, ShowInTaskbar = owner == null, Icon = Ui.AppWindowIcon(),
            WindowStartupLocation = owner == null ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner
        };
        prompt.ShowDialog();
        if (!prompt.Accepted) return false;
        if (fingerprint != null)
        {
            if (accepted.Count >= 64) accepted.Clear();
            accepted[path] = fingerprint;
        }
        return true;
    }

    private static string TrustMessage(string path) =>
        L.T("Only open files from sources you trust. Continue?") + "\n\n" + path;

    internal static void OpenFromShell(string path)
    {
        // A cancelled Explorer activation should not leave a blank, focused editor.
        if (!ConfirmSource(path, null)) return;
        var document = new TextDocumentWindow();
        document.Show();
        if (!document.LoadFile(path)) document.Close();
        else DesktopTools.Native.NativeWindowService.ShowForeground(document);
    }

    internal void Open(string path)
    {
        if (ConfirmSource(path, this) && CanDiscard()) LoadFile(path);
    }

    private bool LoadFile(string path)
    {
        try
        {
            var next = LocalTextFile.Read(path);
            HideFind();
            search.Clear();
            replacement.Clear();
            file = next;
            bool markdown = Path.GetExtension(path).Equals(".md", StringComparison.OrdinalIgnoreCase);
            surface.Enabled = markdown;
            editor.IsUndoEnabled = false;
            try { editor.Text = file.Text; }
            finally { editor.IsUndoEnabled = true; }
            editor.Select(0, 0); editor.ScrollToHome();
            if (markdown) surface.ShowPreview(true);
            if (editor.IsVisible) editor.Focus();
            UpdateTitle();
            return true;
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            MessageBox.Show(this, L.T("Cannot open file. Use local MD, TXT or LOG, up to 1 MB, UTF-8 or UTF-16 with BOM and consistent line endings."), Title);
            return false;
        }
    }

    private bool Save(bool saveAs)
    {
        string? path = file.FileName;
        if (saveAs || path == null)
        {
            var picker = new SaveFileDialog { FileName = Path.GetFileName(path) ?? "", Filter = "Markdown|*.md|TXT|*.txt|LOG|*.log",
                FilterIndex = Path.GetExtension(path)?.ToLowerInvariant() switch { ".txt" => 2, ".log" => 3, _ => 1 },
                OverwritePrompt = true, DereferenceLinks = false };
            if (picker.ShowDialog(this) != true) return false;
            path = picker.FileName;
        }
        try
        {
            file.Save(path, editor.Text);
            bool markdown = Path.GetExtension(path).Equals(".md", StringComparison.OrdinalIgnoreCase);
            if (surface.Enabled != markdown) surface.Enabled = markdown;
            UpdateTitle();
            return true;
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            MessageBox.Show(this, L.T("Could not save your changes") + "\n" + L.T("Save as") + "…", Title);
            return false;
        }
    }
}
