using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using DesktopTools.Core;
using DesktopTools.Localization;
using DesktopTools.Native;

namespace DesktopTools.UI;

internal sealed partial class SetupWindow
{
    private static readonly string[] Categories = ["Capture tools", "Presentation tools", "Presentation aids", "Utilities"];
    private int toolCategory, shortcutCategory;
    private Button? sharingButton;
    private Button? sidebarButton;
    private double appearanceOffset;
    private bool editingSidebar;
    private Action? refreshPalettes;

    private FrameworkElement PaletteChoices()
    {
        var panel = new StackPanel { Margin = new Thickness(0, 0, 0, 10) };
        panel.Children.Add(Ui.Text(L.T("Palette"), 14, true));
        var grid = new UniformGrid { Columns = 4, Margin = new Thickness(-4, 6, -4, 0) };
        panel.Children.Add(grid);
        grid.SizeChanged += (_, e) => grid.Columns = e.NewSize.Width < 540 ? 2 : 4;
        var updates = new List<Action>();
        refreshPalettes = () => updates.ForEach(update => update());
        foreach (var name in AppSettings.CaptureDeskPalettes)
        {
            var button = Ui.Button(L.T(name), () =>
            {
                if (controller.UpdateSettings(x => x.SelectPalette(name))) refreshPalettes?.Invoke();
            });
            button.Tag = "setup-palette-" + name;
            CornerPicker.UsePreviewFrame(button);
            button.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            button.Margin = new Thickness(4, 0, 4, 6);
            button.Padding = new Thickness(7);
            AutomationProperties.SetName(button, L.T(name));
            var face = new StackPanel();
            var layout = new DockPanel { Margin = new Thickness(6) };
            var rail = new Border { Width = 24, CornerRadius = new CornerRadius(4) };
            var action = new Border { Width = 34, Height = 10, HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Bottom, CornerRadius = new CornerRadius(5) };
            layout.Children.Add(rail);
            layout.Children.Add(action);
            var sample = new Border { Child = layout, Height = 36, CornerRadius = new CornerRadius(7) };
            face.Children.Add(sample);
            var caption = new DockPanel { Margin = new Thickness(3, 5, 3, 0) };
            var check = Ui.Icon("Check", 14);
            DockPanel.SetDock(check, Dock.Right);
            caption.Children.Add(check);
            caption.Children.Add(Ui.Text(L.T(name), 12, true));
            face.Children.Add(caption);
            button.Content = face;
            grid.Children.Add(button);
            updates.Add(() =>
            {
                var theme = WorkspaceTheme.Preset(name, controller.Dark);
                sample.Background = new SolidColorBrush(theme.Surface);
                rail.Background = new SolidColorBrush(WorkspaceTheme.Mix(theme.Surface, theme.Accent, .24));
                action.Background = new SolidColorBrush(theme.Accent);
                bool selected = controller.Settings.ThemePreset != "Custom" && controller.Settings.CaptureDeskPalette == name;
                Motion.Retarget(check, OpacityProperty, selected ? 1 : 0, Motion.HoverDuration, Motion.Enabled && check.IsVisible);
                AutomationProperties.SetItemStatus(button, selected ? L.T("Selected") : "");
            });
        }
        refreshPalettes();
        return panel;
    }

    private FrameworkElement ThemeChoices()
    {
        var choices = new UniformGrid { Rows = 1, Margin = new Thickness(-4, 0, -4, 12) };
        var choicesByTheme = new Dictionary<string, (Button Button, FrameworkElement Check)>();
        void Mark()
        {
            foreach (var (name, choice) in choicesByTheme)
            {
                bool selected = controller.Settings.Theme == name;
                bool animate = Motion.Enabled && choice.Check.IsVisible;
                Motion.Retarget(choice.Check, OpacityProperty, selected ? 1 : 0, Motion.HoverDuration, animate);
                var scale = (ScaleTransform)choice.Check.RenderTransform;
                Motion.Retarget(scale, ScaleTransform.ScaleXProperty, selected ? 1 : .72, Motion.IndicatorDuration, animate);
                Motion.Retarget(scale, ScaleTransform.ScaleYProperty, selected ? 1 : .72, Motion.IndicatorDuration, animate);
                AutomationProperties.SetItemStatus(choice.Button, selected ? L.T("Selected") : "");
            }
        }
        foreach (var name in new[] { "System", "Light", "Dark" })
        {
            var button = Ui.Button(L.T(name), () =>
            {
                if (controller.Settings.Theme == name) return;
                if (controller.UpdateSettings(x => x.Theme = name)) { Mark(); refreshPalettes?.Invoke(); }
            });
            button.Tag = "setup-theme-" + name;
            CornerPicker.UsePreviewFrame(button);
            button.Margin = new Thickness(4, 0, 4, 0);
            button.Padding = new Thickness(7);
            button.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            var tile = new StackPanel();
            var light = new SolidColorBrush(Color.FromRgb(241, 243, 246));
            var dark = new SolidColorBrush(Color.FromRgb(27, 28, 31));
            var split = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, .4) };
            split.GradientStops.Add(new GradientStop(light.Color, .5));
            split.GradientStops.Add(new GradientStop(dark.Color, .5));
            var miniature = new DockPanel { Margin = new Thickness(8) };
            var rail = new Border { Width = 24, Background = Brushes.Gray, Opacity = .38, CornerRadius = new CornerRadius(4) };
            miniature.Children.Add(rail);
            var rows = new StackPanel { Margin = new Thickness(8, 2, 0, 0) };
            foreach (int height in new[] { 6, 14, 14 })
                rows.Children.Add(new Border { Background = Brushes.Gray, Opacity = height == 6 ? .8 : .3,
                    Height = height, CornerRadius = new CornerRadius(3), Margin = new Thickness(0, 0, 0, 5) });
            miniature.Children.Add(rows);
            tile.Children.Add(new Border { Background = name == "System" ? split : name == "Light" ? light : dark,
                CornerRadius = new CornerRadius(8), Height = 66, Child = miniature });
            var caption = new DockPanel { Margin = new Thickness(5, 7, 5, 2) };
            var mark = Ui.Icon("Check", 15);
            mark.RenderTransformOrigin = new Point(.5, .5);
            mark.RenderTransform = new ScaleTransform();
            mark.IsHitTestVisible = false;
            choicesByTheme.Add(name, (button, mark));
            DockPanel.SetDock(mark, Dock.Right);
            caption.Children.Add(mark);
            caption.Children.Add(Ui.Text(L.T(name), 13, true));
            tile.Children.Add(caption);
            button.Content = tile;
            choices.Children.Add(button);
        }
        Mark();
        return choices;
    }

    private void EditSetupSidebar()
    {
        if (editingSidebar) return;
        appearanceOffset = scroll.VerticalOffset;
        editingSidebar = true;
        pageHost.Children.Clear();
        content = new StackPanel { Margin = new Thickness(2, 4, 12, 12) };
        var title = Ui.Text(L.T("Left sidebar"), FirstRun ? 32 : 27, true);
        title.Focusable = true;
        title.HorizontalAlignment = HorizontalAlignment.Left;
        KeyboardNavigation.SetIsTabStop(title, false);
        AutomationProperties.SetHeadingLevel(title, AutomationHeadingLevel.Level1);
        content.Children.Add(title);
        var hint = Ui.Text(L.T("Drag to move") + " · Alt+↑ / Alt+↓", 13, muted: true);
        hint.Margin = new Thickness(0, 7, 0, 16);
        content.Children.Add(hint);

        var editor = new SidebarEditor(controller, MainWindow.DeskTabs.Skip(1).Select(t => (t.Page, t.Label, t.Icon)), setup: true);
        var panes = new Grid();
        panes.ColumnDefinitions.Add(new ColumnDefinition());
        panes.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(14) });
        panes.ColumnDefinitions.Add(new ColumnDefinition());
        static ScrollViewer ListViewport(StackPanel list)
        {
            var viewport = new ScrollViewer
            {
                Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false
            };
            SmoothScroll.Enable(viewport);
            return viewport;
        }
        var pinned = DialogPresentation.Panel(ListViewport(editor.Pinned), new Thickness(12), "Field");
        var available = DialogPresentation.Panel(ListViewport(editor.Available), new Thickness(12));
        Grid.SetColumn(available, 2);
        panes.Children.Add(pinned);
        panes.Children.Add(available);
        // Keep both drop targets on screen even when one list is much longer.
        void FitPanes(object? sender, EventArgs args) =>
            panes.Height = Math.Max(150, Math.Floor(scroll.ActualHeight - title.ActualHeight -
                hint.ActualHeight - hint.Margin.Top - hint.Margin.Bottom - 18));
        panes.Loaded += (_, _) => { FitPanes(null, EventArgs.Empty); scroll.SizeChanged += FitPanes; };
        panes.Unloaded += (_, _) => scroll.SizeChanged -= FitPanes;
        content.Children.Add(panes);
        pageHost.Children.Add(content);
        skip.Visibility = Visibility.Hidden;
        next.Content = FooterAction(L.T("Done"), forward: true, done: true);
        AutomationProperties.SetName(next, L.T("Done"));
        title.Focus();
        SmoothScroll.ScrollToOffset(scroll, 0);
        Motion.PageTransition(content);
    }

    internal bool TryLeaveSetupSidebar()
    {
        if (!editingSidebar) return false;
        editingSidebar = false;
        skip.Visibility = controller.Settings.UpgradeSetupRequired ? Visibility.Collapsed : Visibility.Visible;
        content = new StackPanel();
        RenderStep();
        SmoothScroll.ScrollToOffset(scroll, appearanceOffset);
        sidebarButton?.Focus();
        Motion.PageTransition(content);
        return true;
    }

    private static int Category(string id) => id switch
    {
        "capture" or "record" or "pin" or "images" or "video" or "color" or "ocr" => 0,
        "draw" or "laser" or "spotlight" or "freeze" or "prompter" => 1,
        _ when id.StartsWith("aid-", StringComparison.Ordinal) => 2,
        _ => 3
    };

    private void AddCategories(string[] labels, int active, Action<int> select)
    {
        var tabs = new Grid { Margin = new Thickness(0, 0, 0, 12) };
        for (int i = 0; i < labels.Length; i++)
        {
            int index = i;
            var text = Ui.Text(L.T(labels[i]), 12, true);
            text.ClearValue(TextBlock.ForegroundProperty);
            text.TextAlignment = TextAlignment.Center;
            text.TextWrapping = TextWrapping.Wrap;
            text.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            tabs.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(text.DesiredSize.Width + 22, GridUnitType.Star) });
            var tab = new RadioButton
            {
                Content = text, IsChecked = active == i, Tag = "setup-category-" + i,
                Padding = new Thickness(4, 7, 4, 7), Margin = new Thickness(2, 0, 2, 0),
                MinWidth = 0, MinHeight = 34, BorderThickness = new Thickness(0),
                HorizontalContentAlignment = HorizontalAlignment.Center
            };
            Grid.SetColumn(tab, i);
            AutomationProperties.SetName(tab, text.Text);
            tab.SetResourceReference(StyleProperty, "ModeTab");
            tab.Checked += (_, _) => select(index);
            tabs.Children.Add(tab);
        }
        content.Children.Add(tabs);
    }

    private void BuildTools()
    {
        var list = new UniformGrid { Columns = body.ActualWidth >= 740 ? 2 : 1, Margin = new Thickness(-4, 0, -4, 0) };
        list.SizeChanged += (_, e) => list.Columns = e.NewSize.Width >= 724 ? 2 : 1;
        void Select(int index)
        {
            toolCategory = index;
            list.Children.Clear();
            foreach (var feature in FeatureAvailability.All.Where(f => Category(f.Id) == index))
            {
                string id = feature.Id;
                var row = new DockPanel();
                var symbol = DialogPresentation.Symbol(FeatureIcon(id), 36, "AccentOnSurface");
                symbol.Margin = new Thickness(0, 0, 12, 0);
                DockPanel.SetDock(symbol, Dock.Left);
                row.Children.Add(symbol);
                var copy = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                copy.Children.Add(Ui.Text(L.T(FeatureTitle(id)), 14, true));
                if (index != 2) copy.Children.Add(Ui.Text(L.T(FeatureDescription(id)), 12, muted: true));
                row.Children.Add(copy);
                var card = DialogPresentation.Panel(row, new Thickness(10));
                card.Margin = new Thickness(4, 0, 4, 8);
                list.Children.Add(card);
            }
            if (list.IsLoaded) Motion.PageTransition(list);
        }
        AddCategories(Categories, toolCategory, Select);
        Select(toolCategory);
        content.Children.Add(list);
    }

    private string? markdownDraft;

    private void BuildMarkdown()
    {
        string example = "## " + L.T("Weekend plans") + "\r\n\r\n- [x] " + L.T("Pack the camera") +
            "\r\n- [ ] " + L.T("Choose a hiking trail");
        var sample = new TextBox
        {
            Name = "SetupMarkdownSource", Text = markdownDraft ?? example, MaxLength = 2000,
            AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, Padding = new Thickness(12, 10, 12, 10),
            VerticalContentAlignment = VerticalAlignment.Top, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            FontSize = 14, BorderThickness = new Thickness(0), Background = Brushes.Transparent, FocusVisualStyle = null
        };
        sample.SetResourceReference(Control.FontFamilyProperty, "MonoFont");
        System.Windows.Documents.Block.SetLineHeight(sample, 23);
        AutomationProperties.SetName(sample, L.T("Edit example"));
        var output = new FlowDocumentScrollViewer
        {
            Name = "SetupMarkdownPreview", IsToolBarVisible = false, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            BorderThickness = new Thickness(0), Background = Brushes.Transparent, FocusVisualStyle = null
        };
        AutomationProperties.SetName(output, L.T("Markdown preview"));
        void UpdatePreview()
        {
            var document = DesktopTools.Extras.MarkdownSurface.Render(sample.Text) ??
                new FlowDocument(new Paragraph(new Run(L.T("Too large for preview."))));
            document.PagePadding = new Thickness(14, 9, 14, 10);
            document.FontSize = 15;
            output.Document = document;
        }
        var refresh = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(85) };
        refresh.Tick += (_, _) => { refresh.Stop(); UpdatePreview(); };
        sample.TextChanged += (_, _) =>
        {
            markdownDraft = sample.Text;
            refresh.Stop();
            refresh.Start();
        };
        sample.Unloaded += (_, _) => refresh.Stop();
        UpdatePreview();
        var panels = new Grid { Height = 212, Margin = new Thickness(0, 0, 0, 18) };
        panels.ColumnDefinitions.Add(new ColumnDefinition());
        panels.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(14) });
        panels.ColumnDefinitions.Add(new ColumnDefinition());
        DesktopTools.Extras.DocumentScroll.Attach(panels, sample, output);
        void AddPanel(int column, string icon, string label, FrameworkElement child)
        {
            var panel = new DockPanel();
            var header = new DockPanel { Margin = new Thickness(14, 8, 12, 4), MinHeight = 32 };
            if (column == 0)
            {
                var reset = Ui.IconButton("Refresh", L.T("Reset example"), () =>
                {
                    sample.Text = example;
                    sample.CaretIndex = 0;
                    sample.Focus();
                });
                reset.Name = "ResetMarkdownExample";
                reset.Margin = new Thickness(0);
                reset.Width = reset.Height = reset.MinHeight = 30;
                reset.Padding = new Thickness(7);
                DockPanel.SetDock(reset, Dock.Right);
                header.Children.Add(reset);
            }
            var caption = Ui.IconLabel(icon, L.T(label), 16, textSize: 13);
            caption.VerticalAlignment = VerticalAlignment.Center;
            header.Children.Add(caption);
            DockPanel.SetDock(header, Dock.Top);
            panel.Children.Add(header);
            panel.Children.Add(child);
            var card = DialogPresentation.Panel(panel, new Thickness(4), column == 0 ? "Field" : "Card");
            Grid.SetColumn(card, column);
            panels.Children.Add(card);
        }
        AddPanel(0, "Pen", "Edit example", sample);
        AddPanel(2, "Notes", "Markdown preview", output);
        content.Children.Add(panels);
        var defaults = Ui.Button(L.T("Windows Settings"), () => MarkdownDefaultDialog.ChooseDefault(Window.GetWindow(content) ?? this));
        defaults.Tag = "setup-markdown-default";
        var current = Ui.IconLabel("Check", "DesktopTools", 16, textSize: 14);
        current.Name = "MarkdownDefaultSelected";
        var choice = new Grid { Children = { defaults, current } };
        void RefreshDefault(object? sender, EventArgs e)
        {
            bool selected = MarkdownAssociation.IsDefault();
            defaults.Visibility = selected ? Visibility.Collapsed : Visibility.Visible;
            current.Visibility = selected ? Visibility.Visible : Visibility.Collapsed;
        }
        RefreshDefault(null, EventArgs.Empty);
        Window? host = null;
        choice.Loaded += (_, _) =>
        {
            host = Window.GetWindow(choice);
            if (host != null) host.Activated += RefreshDefault;
        };
        choice.Unloaded += (_, _) => { if (host != null) host.Activated -= RefreshDefault; host = null; };
        content.Children.Add(Ui.Row(L.T("Default app for .md files"),
            L.T("Choose which app opens Markdown files when you double-click them."), choice));
    }

    private void BuildShortcuts()
    {
        var groups = Enumerable.Range(0, Categories.Length + 1).Select(_ => new StackPanel()).ToArray();
        void Select(int index)
        {
            shortcutCategory = index;
            for (int i = 0; i < groups.Length; i++)
                groups[i].Visibility = i == index ? Visibility.Visible : Visibility.Collapsed;
            if (content.IsLoaded) Motion.PageTransition(groups[index]);
        }
        AddCategories([.. Categories, "While drawing"], shortcutCategory, Select);
        foreach (var entry in FeatureShortcutCatalog.All)
        {
            var row = ShortcutCatalogView.Row(controller, entry, () =>
            {
                if (controller.UnavailableShortcuts.Count != 0) RenderStep();
            });
            row.Margin = new Thickness(0, 5, 0, 5);
            groups[Category(entry.FeatureId)].Children.Add(row);
        }
        var drawing = groups[^1];
        foreach (var action in controller.Settings.DrawingShortcuts.Keys)
        {
            var edit = Ui.Button(controller.Settings.DrawingShortcuts[action], () => { controller.RecordDrawingShortcut(action); RenderStep(); });
            drawing.Children.Add(Ui.Row(L.T(action == "FinishText" ? "Finish text" : action), null, edit));
        }
        drawing.Children.Add(Ui.Row(L.T("Cancel / hide"), L.T("Always available as an emergency exit."), Ui.Shortcut("Esc")));
        drawing.Children.Add(Ui.Row(L.T("Snap shapes"), L.T("Hold while drawing a shape."), Ui.Shortcut("Shift")));
        foreach (var group in groups) content.Children.Add(group);
        Select(shortcutCategory);
    }

    private void BuildReady()
    {
        ready = new StackPanel { MaxWidth = 580 };
        sharing = new StackPanel { Visibility = Visibility.Collapsed, MaxWidth = 824 };
        content.Children.Add(ready);
        content.Children.Add(sharing);
        var title = Ui.Text(L.T("You're ready"), FirstRun ? 42 : 34, true);
        title.TextAlignment = TextAlignment.Center;
        ready.Children.Add(title);
        var summary = Ui.Text(L.T("Your choices are saved. Open a tool from Home, or use one of your enabled shortcuts."), 15, muted: true);
        summary.TextAlignment = TextAlignment.Center;
        summary.MaxWidth = 460;
        summary.Margin = new Thickness(0, 10, 0, 30);
        ready.Children.Add(summary);
        ready.Children.Add(finishSlot);
        sharingButton = Ui.ActionButton("Shield", L.T("Screen sharing"), () => ShowSharing(true), ButtonKind.Ghost);
        sharingButton.Tag = "setup-sharing";
        sharingButton.HorizontalAlignment = HorizontalAlignment.Center;
        sharingButton.Margin = new Thickness(0, 38, 0, 4);
        ready.Children.Add(sharingButton);
        const string caution = "Hiding depends on the recording or sharing app. These windows might still be visible. Check what your viewers see.";
        var warning = Ui.Text(L.T(caution), 12, muted: true);
        warning.TextAlignment = TextAlignment.Center;
        warning.MaxWidth = 460;
        ready.Children.Add(warning);

        var heading = new DockPanel();
        var done = Ui.Button(L.T("Done"), () => ShowSharing(false), true);
        done.Tag = "setup-sharing-done";
        DockPanel.SetDock(done, Dock.Right);
        heading.Children.Add(done);
        heading.Children.Add(Ui.Text(L.T("Screen sharing"), 26, true));
        sharing.Children.Add(heading);
        var explanation = Ui.Text(L.T("Choose which windows to hide from supported sharing and recording apps."), 14);
        explanation.Margin = new Thickness(0, 10, 0, 4);
        sharing.Children.Add(explanation);
        sharing.Children.Add(Ui.Text(L.T(caution), 13, muted: true));
        var choices = new UniformGrid { Columns = 2, Margin = new Thickness(0, 14, 0, 0) };
        var s = controller.Settings;
        void Add(string key, CheckBox toggle)
        {
            var row = Ui.Row(L.T(key), null, toggle);
            row.Margin = new Thickness(0, 5, 26, 5);
            choices.Children.Add(row);
        }
        Add("Hide main app", Ui.Toggle(s.HideMainWindowFromCapture ?? false, hide => Change(x => x.HideMainWindowFromCapture = hide)));
        foreach (string key in AppCapturePrivacy.FeatureGroups.Concat(AppCapturePrivacy.IndividualTools))
        {
            var toggle = Ui.Toggle(AppCapturePrivacy.ShouldHideFeature(key, s), hide => Change(x => x.CaptureVisibilityOverrides[key] = hide));
            toggle.Tag = "setup-privacy-" + key;
            AutomationProperties.SetHelpText(toggle, L.T("Hide this tool from supported screen sharing and recordings."));
            Add(key, toggle);
        }
        sharing.Children.Add(choices);
    }

    private void RevealReady()
    {
        // Keep the approved finish effect anchored even on an immediate click.
        foreach (FrameworkElement part in ready.Children)
            if (part != finishSlot) Motion.Reveal(part);
    }

    private void ShowSharing(bool show)
    {
        if (finishing) return;
        ready.Visibility = show ? Visibility.Collapsed : Visibility.Visible;
        sharing.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        pageHost.VerticalAlignment = show ? VerticalAlignment.Top : VerticalAlignment.Center;
        if (show) Motion.PageTransition(sharing);
        else RevealReady();
        next.IsDefault = !show;
        SmoothScroll.ScrollToOffset(scroll, 0);
        if (show) sharing.MoveFocus(new System.Windows.Input.TraversalRequest(System.Windows.Input.FocusNavigationDirection.First));
        else sharingButton?.Focus();
    }
}
