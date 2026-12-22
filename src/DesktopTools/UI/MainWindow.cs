using DesktopTools.Localization;
using System.Windows;

using System.Windows.Controls;

using System.Windows.Input;

using System.Windows.Media;

using DesktopTools.Core;

using DesktopTools.Native;



namespace DesktopTools.UI;



internal sealed partial class MainWindow : Window

{

    private readonly AppController controller;

    private readonly StackPanel page = new();

    private readonly Dictionary<string, Button> navigation = [];
    private readonly ScrollViewer scroller;

    internal static string VersionLabel => "DesktopTools " + (typeof(MainWindow).Assembly.GetName().Version?.ToString(3) ?? "1.0.0");

    private string currentPage = "Home";

    private string settingsTab = "Appearance";

    private static readonly string[] AidNames = ["Click indicators", "Shortcut display", "Stopwatch", "Countdown", "Screen ruler", "Screen blackout"];

    private string? presentationSection;

    public MainWindow(AppController controller)

    {

        this.controller = controller;
        ContourBorder.SetProfile(this, controller.Settings.CornerStyle);
        RoundedWindowRegion.SetProfile(this, controller.Settings.CornerStyle);
        Title = "DesktopTools";
        Icon = Ui.AppWindowIcon();
        Width = 1280; Height = 800; MinWidth = 850; MinHeight = 540;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        WindowStyle = WindowStyle.None;
        UtilityWindowChrome.SetFrame(this, DeskHeaderHeight, new Thickness(6, 4, 6, 6));
        UseLayoutRounding = true;
        Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/DesktopTools;component/UI/CaptureDesk.xaml", UriKind.Relative) });
        Resources.MergedDictionaries.Add(deskPageResources);
        ApplyCaptureDeskPalette();
        SetResourceReference(BackgroundProperty, "DeskShell");

        page.MaxWidth = 1440;
        page.HorizontalAlignment = HorizontalAlignment.Stretch;
        scroller = new ScrollViewer
        {
            Content = page, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Padding = new Thickness(28, 22, 28, 26)
        };
        scroller.SizeChanged += (_, _) =>
        {
            double pad = scroller.ActualWidth >= 1440 ? 40 : scroller.ActualWidth < 920 ? 18 : 28;
            scroller.Padding = new Thickness(pad, 22, pad, 26);
        };
        scroller.SetResourceReference(StyleProperty, "PageScroller");
        SmoothScroll.Enable(scroller);
        var shell = BuildCaptureDeskShell();
        Content = shell;
        // Borderless maximized HWNDs can overhang the work area by the resize
        // frame. Measure the actual client origin rather than assuming a DPI.
        void FitWorkArea()
        {
            if (WindowState != WindowState.Maximized) { shell.Margin = new Thickness(0); return; }
            if (PresentationSource.FromVisual(this) == null) return;
            var area = MonitorService.GetForWindow(this).WorkingArea;
            var topLeft = PointFromScreen(area.TopLeft);
            var bottomRight = PointFromScreen(area.BottomRight);
            shell.Margin = new Thickness(Math.Clamp(topLeft.X, 0, 32), Math.Clamp(topLeft.Y, 0, 32),
                Math.Clamp(ActualWidth - bottomRight.X, 0, 32), Math.Clamp(ActualHeight - bottomRight.Y, 0, 32));
        }
        StateChanged += (_, _) => Dispatcher.InvokeAsync(FitWorkArea, System.Windows.Threading.DispatcherPriority.Loaded);
        SizeChanged += (_, _) => FitWorkArea();
        DpiChanged += (_, _) => Dispatcher.InvokeAsync(FitWorkArea, System.Windows.Threading.DispatcherPriority.Loaded);

        Loaded += (_, _) => UtilityWindowChrome.ClipContent(this);
        Loaded += (_, _) => RestoreWinterOptions();
        SizeChanged += (_, _) => UtilityWindowChrome.ClipContent(this);
        StateChanged += (_, _) => UtilityWindowChrome.ClipContent(this);

        controller.Hud.Changed += OnAidChanged;

        Closing += (_, e) => { if (!controller.IsExiting && !Application.Current.Dispatcher.HasShutdownStarted) { e.Cancel = true; CloseToTray(); } };

        SourceInitialized += (_, _) => NativeWindowService.ApplyBackdrop(this, controller.Dark, controller.Settings.Transparency);
        Loaded += (_, _) => DesktopTools.Presentation.WindowDismissal.Attach(this, () => Motion.Enabled);

        controller.NewsChanged += OnNewsChanged;
        controller.CaptureHistory.Changed += OnCaptureDeskHistoryChanged;
        controller.SettingsChanged += OnSettingsChanged;
        Closed += (_, _) =>
        {
            StopDesktopEffects();
            cancelPageEntrance?.Invoke();
            animationTestNotice?.Close();
            controller.Hud.Changed -= OnAidChanged;
            controller.NewsChanged -= OnNewsChanged;
            controller.CaptureHistory.Changed -= OnCaptureDeskHistoryChanged;
            controller.SettingsChanged -= OnSettingsChanged;
        };
        IsVisibleChanged += (_, _) =>
        {
            if (!IsVisible)
            {
                cancelPageEntrance?.Invoke();
                animationTestNotice?.Close();
                return;
            }
            if (!IsToolWorkspace) Navigate(currentPage);
            Dispatcher.InvokeAsync(TryIntroduceWinterEffects, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            var host = deskSearchFrame.IsVisible ? (FrameworkElement)deskSearchFrame :
                IsToolWorkspace ? deskToolHost : currentPage == "Home" ? deskHome : page;
            cancelPageEntrance?.Invoke();
            cancelPageEntrance = Motion.PresentPage(host, backwards: false, rapid: false);
        };
        PreviewKeyDown += (_, e) =>
        {
            if (modalLayers.Count != 0) return;
            if (e.Key == Key.K && Keyboard.Modifiers == ModifierKeys.Control)
            {
                OpenSearch(); e.Handled = true;
            }
            else if (e.Key == Key.Escape && searchShade.IsVisible)
            {
                CloseSearch(); e.Handled = true;
            }
        };
        Navigate("Home");

    }



    private void CloseToTray() { DesktopTools.Presentation.WindowDismissal.Hide(this, () => Motion.Enabled); controller.ShowFirstTrayHint(); }
    private void HideImmediatelyForCapture()
    {
        using (DesktopTools.Presentation.WindowDismissal.Suppress())
            DesktopTools.Presentation.WindowDismissal.Hide(this, () => Motion.Enabled);
    }
    private readonly List<Action> stateRefreshers = [];
    private HashSet<string>? visibleFeatureSections;
    private void RefreshState() { foreach (var refresh in stateRefreshers.ToArray()) refresh(); }
    private void OnAidChanged() => Dispatcher.BeginInvoke(RefreshState);
    private void OnSettingsChanged() => Dispatcher.BeginInvoke(() =>
    {
        SyncNavigationFromSettings();
        TryIntroduceWinterEffects();
    });

    // Keep only the two capture views warm. Detached controls cannot receive input
    // or participate in layout, and history changes discard their image references.
    private sealed record CaptureView(UIElement[] Children, Action[] Refreshers, Action? History);
    private readonly Dictionary<string, CaptureView> captureViews = [];
    private AppSettings? captureViewSettings;
    private long lastNavigation;
    private Action? cancelPageEntrance;

    private void LeaveCaptureView(bool changing)
    {
        if (!ReferenceEquals(captureViewSettings, controller.Settings))
        {
            captureViews.Clear();
            captureViewSettings = controller.Settings;
        }
        else if (changing && currentPage is "Home" or "Screenshot library")
        {
            Panel host = currentPage == "Home" ? deskHome : page;
            if (host.Children.Count != 0)
                captureViews[currentPage] = new(host.Children.Cast<UIElement>().ToArray(),
                    stateRefreshers.Where(refresh => refresh != RefreshDeskSearchState).ToArray(),
                    currentPage == "Home" ? refreshDeskHistory : refreshDeskLibrary);
        }
    }

    public void Navigate(string destination)

    {

        if (destination == "Present") destination = "Presentation tools";
        if (destination == "Diagnostics") { settingsTab = "Diagnostics"; destination = "Settings"; }
        if (destination == "News") destination = "Notifications";

        double previousOffset = scroller.VerticalOffset;

        bool refreshing = currentPage == destination;
        bool pageChanged = !refreshing;
        if (pageChanged || !Motion.Enabled)
        {
            cancelPageEntrance?.Invoke();
            cancelPageEntrance = null;
        }
        var routes = controller.Settings.SidebarPages;
        int nextIndex = Array.IndexOf(routes, destination);
        bool backwards = destination == "Home" || nextIndex >= 0 && nextIndex < Array.IndexOf(routes, currentPage);

        try

        {

            presentationSection = null; visibleFeatureSections = null;
            LeaveCaptureView(pageChanged);
            bool leavingEditor = currentPage == "SidebarEditor" && destination != currentPage;
            currentPage = destination;
            if (leavingEditor)
            {
                railEditor!.ReleaseRail();
                ArrangeRail();
                FitDeskRail(force: true);
            }
            refreshDeskHistory = refreshDeskLibrary = null;
            deskHome.Children.Clear();
            stateRefreshers.Clear(); page.Children.Clear();
            if (pageChanged)
            {
                CloseSearch();
                SmoothScroll.ScrollToOffset(scroller, 0);
            }
            UpdateDeskContent();
            RefreshAttachedWorkspace();
            if (!pageChanged) UpdateDeskSearch();
            stateRefreshers.Add(RefreshDeskSearchState);
            UpdateDeskNavigation();
            if (destination != "Notifications") RefreshNewsUi();
            if (IsToolWorkspace) return;
            if (captureViews.Remove(destination, out var cached))
            {
                Panel host = destination == "Home" ? deskHome : page;
                foreach (var child in cached.Children) host.Children.Add(child);
                if (destination == "Home") refreshDeskHistory = cached.History;
                else refreshDeskLibrary = cached.History;
                stateRefreshers.AddRange(cached.Refreshers);
                RefreshState();
                return;
            }

            if (AidNames.Contains(destination))

            {

                

                var back = Ui.Button(L.T("‹  Presentation tools"), () => Navigate("Presentation tools")); back.HorizontalAlignment = HorizontalAlignment.Left; back.Margin = new Thickness(0, 0, 0, 18); page.Children.Add(back);

                PageBanner(destination, "Presentation aids", destination is "Countdown" or "Stopwatch" ? "Timer" : "Present"); ToolAvailability("aid-" + destination); AidSettings(destination); return;

            }

            if (destination is "Laser pointer" or "Cursor spotlight" or "Freeze frame")

            {

                

                var back = Ui.Button(L.T("‹  Presentation tools"), () => Navigate("Presentation tools")); back.HorizontalAlignment = HorizontalAlignment.Left; back.Margin = new Thickness(0, 0, 0, 18); page.Children.Add(back);

                PageBanner(destination, "Presentation aids", destination == "Laser pointer" ? "Laser" : destination == "Cursor spotlight" ? "Spotlight" : "Freeze");
                ToolAvailability(destination == "Laser pointer" ? "laser" : destination == "Cursor spotlight" ? "spotlight" : "freeze");
                presentationSection = L.T(destination); Present(); return;

            }

            if (destination == "Home") { Home(); return; }
            if (destination == "SidebarEditor") { OpenNavigationEditor(); return; }
            if (destination == "Edit favorites") { EditFavorites(); return; }
            if (destination == "All tools") { DashboardAllTools(); return; }
            if (destination == "About") { About(); return; }
            if (destination == "Screenshot library")
            {
                PageBanner("Screenshot library", "Your recent screenshots appear here until you quit.", "Image");
                RecentScreenshotList();
                return;
            }
            if (DashboardGroups.Contains(destination)) { DashboardCategory(destination); return; }
            if (destination.StartsWith("Feature:", StringComparison.Ordinal)) { FeatureSettings(destination[8..]); return; }

            PageBanner(destination, destination switch { "Notifications" => "Announcements and important update notices.", "Draw" => "Set up your drawing tools and floating palette.", "Capture" => "Choose what to capture and what happens next.", "Utilities" => "Files, notes, and application audio in one place.", "Shortcuts" => "Set global shortcuts and learn the drawing controls.", "Settings" => "Appearance, startup, and display preferences.", "Diagnostics" => "Check dependencies and shortcuts on this PC.", _ => "An open-source toolkit for Windows." }, destination);

            switch (destination) { case "Utilities": Utilities(); break; case "Notifications": News(); break; case "Draw": Draw(); break; case "Capture": Capture(); break; case "Shortcuts": ShortcutsCatalog(); break; case "Settings": General(); break; case "Diagnostics": Diagnostics(); break; }

        }

        finally

        {

            if (refreshing) { scroller.UpdateLayout(); SmoothScroll.ScrollToOffset(scroller, previousOffset); }
            else if (pageChanged)
            {
                FrameworkElement host = IsToolWorkspace ? deskToolHost : destination == "Home" ? deskHome : page;
                long now = Environment.TickCount64;
                // Shorten the trip during rapid navigation without dropping the transition.
                bool rapid = lastNavigation != 0 && now - lastNavigation < 165;
                lastNavigation = now;
                if (IsVisible) cancelPageEntrance = Motion.PresentPage(host, backwards, rapid);
                else Motion.PageTransition(host, false);
            }

        }

    }

    private void Change(Action<AppSettings> change) { if (!controller.UpdateSettings(change)) Navigate(currentPage); else RefreshState(); }

    private Button UtilityButton(string label, Action action, Func<bool> enabled)
    {
        var button = Ui.Button(L.T(label), () => { if (enabled()) action(); });
        void Refresh() => button.IsEnabled = enabled();
        stateRefreshers.Add(Refresh);
        Refresh();
        return button;
    }

    private void Utilities()

    {

        var s = controller.Settings;

        Group(L.T("Text tools"),
            Ui.Row(L.T("Open text tools"), L.T("Review, copy or translate recognized text."), UtilityButton(L.T("Open"), controller.OpenTextToolsWindow, () => controller.Settings.TranslationEnabled || controller.Settings.ScreenTextEnabled)),
            Ui.Row(L.T("Translation direction"), null, new TranslationLanguagePicker(s.TranslationDirection, v => Change(x => x.TranslationDirection = v))));
        Group(L.T("Screen recorder"), Ui.Row(L.T("Screen recorder"), L.T("Record a monitor or region to MP4."), ToolLaunchButton("record", "Open", controller.OpenScreenRecorder)));
        var wheelRows = new List<UIElement> { Ui.Row(L.T("Using the wheel"), L.T("Hold the shortcut, point to an action, then release. Escape or the center cancels."), ToolLaunchButton("wheel", "Open", () => controller.OpenQuickWheel())) };
        for (int index = 0; index < 8; index++)
        {
            int slot = index;
            var row = Ui.Row(L.F($"Slot {index+1}"), L.T(index == 0 ? "Clockwise from the top" : null),
                Ui.Choice(QuickWheelActions.Available, s.QuickWheelItems[index], value => Change(x => x.QuickWheelItems[slot] = value), display: QuickWheelActions.DisplayLabel));
            SetResetMenu(row, () => { Change(x => x.QuickWheelItems[slot] = new AppSettings().QuickWheelItems[slot]); Navigate(currentPage); });
            wheelRows.Add(row);
        }
        Group(L.T("Quick actions wheel"), wheelRows.ToArray());
        Group(L.T("Teleprompter"), Ui.Row(L.T("Open script"), L.T("Floating script with playback and adjustable speed."), ToolLaunchButton("prompter", "Open teleprompter", controller.OpenTeleprompter)));
        Group(L.T("Pin active window"), Ui.Row(L.T("How it works"), L.T("Focus any application window and use the shortcut to pin or unpin it."), Ui.Text(L.T("Original state is restored when DesktopTools closes."), 12, muted: true)));
        Group(L.T("QR Generator"), Ui.Row(L.T("Generator"), L.T("Generate locally from text or links."), ToolLaunchButton("qr", "Open QR Generator", controller.OpenQrCodes)));
        Group(L.T("Screen eyedropper"), Ui.Row(L.T("Sample"), L.T("Click selects; Escape cancels."), ToolLaunchButton("color", "Pick screen color", () => _ = controller.PickScreenColorAsync())));
        Group(L.T("Video Editor"), Ui.Row(L.T("Editor"), L.T("Trim, cut, crop, rotate and export MP4."), ToolLaunchButton("video", "Open Video Editor", controller.OpenVideoEditor)));
        Group(L.T("Image Editor"), Ui.Row(L.T("Editor"), L.T("Resize, rotate, mirror and export PNG, JPEG or BMP."), ToolLaunchButton("images", "Open Image Editor", controller.OpenImageTools)));
        Group(L.T("File shelf"), Ui.Row(L.T("Keep above other windows"), null, Ui.Toggle(s.FileShelfTopmost, v => Change(x => x.FileShelfTopmost = v))), Ui.Row(L.T("Open shelf"), L.T("Drop files and folders into a temporary shelf. Originals stay in place."), ToolLaunchButton("files", "Open file shelf", controller.OpenFileShelf)));

        Group(L.T("Floating notes"), Ui.Row(L.T("Always on top"), L.T("Applies to the notes window and floating notes."), Ui.Toggle(s.NotesTopmost, v => Change(x => x.NotesTopmost = v))), Ui.Row(L.T("Manage notes"), L.T("Closing a note keeps its text saved."), ToolLaunchButton("notes", "Open notes", controller.OpenFloatingNotes)));

        Group(L.T("Audio controls"), Ui.Row(L.T("Application mixer"), L.T("Apps appear when they create an audio session."), ToolLaunchButton("audio", "Open audio controls", controller.OpenAudioControls)));

    }

    private void Group(string title, params UIElement[] rows)

    {

        if (presentationSection != null && presentationSection != title) return;
        if (visibleFeatureSections != null && !visibleFeatureSections.Contains(title)) return;

        var p = new StackPanel();
        var groupHeader = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
        var groupIcon = Ui.Icon(SectionIcon(title), 17); groupIcon.Margin = new Thickness(0, 0, 10, 0); groupIcon.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, "Muted"); DockPanel.SetDock(groupIcon, Dock.Left); groupHeader.Children.Add(groupIcon);
        groupHeader.Children.Add(Ui.Text(title, 15.5, true)); p.Children.Add(groupHeader);

        var shortcutRows = FeatureShortcutRows(title).ToArray();
        for (int i = 0; i < shortcutRows.Length; i++)
        {
            if (i > 0) p.Children.Add(SettingsDivider(false));
            p.Children.Add(shortcutRows[i]);
        }
        if (shortcutRows.Length > 0 && rows.Length > 0) p.Children.Add(SettingsDivider(true));

        for (int i = 0; i < rows.Length; i++)

        {

            if (i > 0) p.Children.Add(SettingsDivider(rows[i - 1] is FrameworkElement previous && Equals(previous.Tag, "feature-shortcut-row")));

            BindSetting(title, rows[i]);
            p.Children.Add(rows[i]);

        }

        var section = Ui.Card(p, 18); section.Padding = new Thickness(20, 16, 20, 14); section.Margin = new Thickness(0, 0, 0, 14); page.Children.Add(section);

    }

    private static Border SettingsDivider(bool afterShortcut)
    {
        var line = new Border
        {
            Tag = afterShortcut ? "settings-shortcut-divider" : "settings-row-divider",
            Height = afterShortcut ? 2 : 1,
            Margin = afterShortcut ? new Thickness(0, 10, 0, 8) : new Thickness(0, 5, 0, 5),
            Opacity = afterShortcut ? 1 : .72,
            IsHitTestVisible = false
        };
        line.SetResourceReference(Border.BackgroundProperty, "Divider");
        return line;
    }

    private CheckBox AidToggle(string name)
    {
        bool synchronizing = false;
        var toggle = Ui.Toggle(AidActive(name), _ => { if (!synchronizing) ToggleAid(name); });
        toggle.IsEnabled = FeatureAvailability.IsAvailable(controller.Settings, "aid-" + name);
        stateRefreshers.Add(() => { synchronizing = true; try { toggle.IsChecked = AidActive(name); toggle.IsEnabled = FeatureAvailability.IsAvailable(controller.Settings, "aid-" + name); } finally { synchronizing = false; } });
        return toggle;
    }

    private bool AidActive(string name) => name switch { "Click indicators" => controller.Hud.IsClickIndicatorsEnabled, "Shortcut display" => controller.Hud.IsKeystrokesEnabled, "Stopwatch" => controller.Hud.IsTimerVisible, "Countdown" => controller.Hud.IsCountdownVisible, "Screen ruler" => controller.Hud.IsRulerVisible, _ => controller.Hud.IsBlackoutVisible };

    private void ToggleAid(string name)

    {

        switch (name)

        {

            case "Click indicators": controller.Hud.ToggleClickIndicators(); break;

            case "Shortcut display": controller.Hud.ToggleKeystrokes(); break;

            case "Stopwatch": controller.Hud.ToggleTimer(); break;

            case "Countdown": controller.Hud.ToggleCountdown(); break;

            case "Screen ruler": controller.Hud.ToggleRuler(); break;

            case "Screen blackout": if (!controller.Hud.IsBlackoutVisible) Hide(); controller.Hud.ToggleBlackout(); break;

        }

    }

    private void AidRows()

    {

        foreach (var name in AidNames)

        {

            var row = new Grid { Margin = new Thickness(0, 3, 0, 3) }; row.ColumnDefinitions.Add(new ColumnDefinition()); row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var open = Ui.Button(L.F($"{L.T(name)} settings"), () => Navigate(name)); open.Background = Brushes.Transparent; open.BorderThickness = new Thickness(0); open.Padding = new Thickness(8, 12, 14, 12); open.HorizontalContentAlignment = HorizontalAlignment.Stretch;

            var content = new DockPanel(); var arrow = Ui.Icon("Chevron", 13); DockPanel.SetDock(arrow, Dock.Right); content.Children.Add(arrow); content.Children.Add(Ui.Text(L.T(name), 14, true)); open.Content = content; row.Children.Add(open);

            var toggle = AidToggle(name); System.Windows.Automation.AutomationProperties.SetName(toggle, L.F($"Activate {L.T(name)}")); Grid.SetColumn(toggle, 1); row.Children.Add(toggle); page.Children.Add(row);

        }

    }

    private void BlackoutSettings()
    {
        Group(L.T("Screen blackout"),
            Ui.Row(L.T("Only hide from screen sharing (experimental)"), L.T("Keep your desktop visible locally. Off: cover all displays in black for you too. Changing this stops active blackout."),
                Ui.Toggle(controller.Settings.BlackoutSharingOnly, value => Change(s => s.BlackoutSharingOnly = value))),
            Ui.Text(L.T("Warning: your screen may still be visible in screen-sharing apps. We recommend checking the viewer's output before use. Sharing an individual application window may bypass this mode."), 13, true),
            Ui.Text(L.T("Applies to all connected displays. Press Escape to stop. This is not a security guarantee."), 12, muted: true));
    }

    private void AidSettings(string name)

    {

        var s = controller.Settings;

        var feature = FeatureAvailability.All.Single(f => f.Id == "aid-" + name);
        Group(L.T("Controls"),
            ShortcutCatalogView.Row(controller, FeatureShortcutCatalog.All.Single(entry => entry.FeatureId == feature.Id)),
            Ui.Row(L.T("Active"),L.T(name == "Screen blackout" ? "Press Escape to restore your desktop." : "Use this switch or the tool’s close button to stop it."), AidToggle(name)));

        switch (name)

        {

            case "Shortcut display":

                Group(L.T("Display"), Ui.Row(L.T("Visible duration"),L.T("Seconds after the last shortcut"), Slider(s.ShortcutDisplaySeconds, .5, 5, v => Change(x => x.ShortcutDisplaySeconds = v))), Ui.Row(L.T("Animate shortcuts"),L.T("Entrance, replacement, and dismissal; respects reduced motion."), Ui.Toggle(s.ShortcutAnimations, v => Change(x => x.ShortcutAnimations = v))), Ui.Text(L.T("Only shortcuts and navigation keys are displayed. Ordinary typing stays private."), 13, muted: true)); break;

            case "Click indicators":

                Group(L.T("Appearance"), Ui.Row(L.T("Color"), null, Ui.ColorButton(s.ClickColor, () => { controller.ShowControlDialog(new ColorPickerWindow(s.ClickColor, value => controller.UpdateSettings(x => x.ClickColor = value)) { Owner = this }); Navigate(name); })), Ui.Row(L.T("Diameter"),L.T("Logical pixels"), Slider(s.ClickSize, 24, 128, v => Change(x => x.ClickSize = v))), Ui.Row(L.T("Fade duration"),L.T("Milliseconds"), Slider(s.ClickDurationMilliseconds, 150, 1500, v => Change(x => x.ClickDurationMilliseconds = v)))); break;

            case "Countdown": Group(L.T("Defaults"), Ui.Row(L.T("Duration"),L.T("Minutes; changing this resets an active countdown."), Slider(s.CountdownMinutes, 1, 120, v => Change(x => x.CountdownMinutes = Math.Round(v))))); break;

            case "Screen ruler": Group(L.T("Defaults"), Ui.Row(L.T("Length"),L.T("Logical pixels, limited to the available display area."), Slider(s.RulerLength, 100, 1600, v => Change(x => x.RulerLength = Math.Round(v))))); break;

            case "Stopwatch": Group(L.T("Using the stopwatch"), Ui.Text(L.T("Start, pause, or reset using its floating controls. Drag the time display to move it."), 13)); break;

            case "Screen blackout": BlackoutSettings(); break;

        }


    }

    private static FrameworkElement Slider(double value, double min, double max, Action<double> change)

    {

        var p = new StackPanel { Width = 165 }; var label = Ui.Text(value.ToString("0.##"), 12, muted: true); label.HorizontalAlignment = HorizontalAlignment.Right;

        var slider = new System.Windows.Controls.Slider { Minimum = min, Maximum = max, Value = value }; slider.ValueChanged += (_, _) => { label.Text = slider.Value.ToString("0.##"); Motion.Transition(label); };

        slider.PreviewMouseLeftButtonUp += (_, _) => change(slider.Value); slider.KeyUp += (_, _) => change(slider.Value); p.Children.Add(label); p.Children.Add(slider); return p;

    }

    private void Draw()

    {

        var s = controller.Settings;

        Group(L.T("Drawing defaults"),

            Ui.Row(L.T("Default tool"), null, Ui.Choice(new[] { "Pen", "Highlighter", "Arrow", "Line", "Rectangle", "Ellipse", "Text", "Number", "Select", "Eraser" }, s.DefaultTool, v => { Change(x => x.DefaultTool = v); controller.SetTool(v); })),

            Ui.Row(L.T("Color"), null, Ui.ColorButton(s.Color, () => { controller.PickColor(); Navigate(currentPage); })),

            Ui.Row(L.T("Arrowhead size"),L.T("Relative to the stroke width"), Slider(s.ArrowHeadSize, .5, 3, v => Change(x => x.ArrowHeadSize = v))),

            Ui.Row(L.T("Stroke thickness"),L.T("Logical pixels"), Slider(s.Thickness, 1, 24, v => Change(x => x.Thickness = v))),

            Ui.Row(L.T("Opacity"), null, Slider(s.Opacity, .1, 1, v => Change(x => x.Opacity = v))),

            Ui.Row(L.T("Text size"),L.T(AnnotationTypography.DefaultFamily), Slider(s.FontSize, 12, 96, v => Change(x => x.FontSize = v))),

            Ui.Row(L.T("Filled shapes"),L.T("Fill rectangles and ellipses with the selected color."), Ui.Toggle(s.FillShapes, v => Change(x => x.FillShapes = v))),

            Ui.Row(L.T("Shape snapping"),L.T("Hold Shift for straight angles and equal sides."), Ui.Toggle(s.ShapeSnapping, v => Change(x => x.ShapeSnapping = v))));

        Group(L.T("Drawing controls"), Ui.Row(L.T("Hide controls from supported captures"),L.T("Support varies by capture method. Use the hide-palette shortcut as a fallback."), Ui.Toggle(AppCapturePrivacy.ShouldHideFeature("Drawing palette", s), v => Change(x => x.CaptureVisibilityOverrides["Drawing palette"] = v))),

            Ui.Row(L.T("Palette position"), null, Ui.Button(L.T("Reset position"), () => { Change(x => { x.PaletteX = null; x.PaletteY = null; }); controller.Report("Palette position resets on the next drawing session."); })));

    }

    private void Capture()

    {

        var s = controller.Settings;

        Group(L.T("Capture behavior"),

            Ui.Row(L.T("Freeze screen before selecting"), L.T("Capture a still when you start region capture, then choose from that frame."), Ui.Toggle(s.FreezeRegionBeforeSelection, v => { Change(x => x.FreezeRegionBeforeSelection = v); Navigate(currentPage); })),

            Ui.Row(L.T("Smart region capture"), L.T(s.FreezeRegionBeforeSelection
                ? "Frozen screen: windows only. Turn off Freeze screen before selecting for panels, images, and video."
                : "Point to a window or clear rectangular area, then click to capture. Drag to select your own region."),
                Ui.Toggle(s.SmartRegionCaptureEnabled, v => Change(x => x.SmartRegionCaptureEnabled = v))),


            Ui.Row(L.T("Capture displays"),L.T("All spans the desktop. Selected uses your app monitor preference."), Ui.Choice(new[] { "All", "Selected" }, s.CaptureMonitorMode, v => Change(x => x.CaptureMonitorMode = v))),

            Ui.Row(L.T("Capture delay"),L.T("After selecting a region; Escape cancels the countdown."), Ui.Choice(AppSettings.CaptureDelays.Select(seconds => seconds.ToString()), s.CaptureDelaySeconds.ToString(), v => Change(x => x.CaptureDelaySeconds = int.Parse(v)))),

            Ui.Row(L.T("Include annotations"),L.T("Composite your current drawing into the screenshot."), Ui.Toggle(s.IncludeAnnotations, v => Change(x => x.IncludeAnnotations = v))),

            Ui.Row(L.T("After capture"), L.T("Clipboard and folder copies the screenshot and saves a PNG to the save location without asking."), Ui.Choice(new[] { "Clipboard", "Save", CaptureAutoSave.Mode }, s.CaptureOutput, v => { Change(x => x.CaptureOutput = v); Navigate(currentPage); })),

            Ui.Row(L.T("Save location"), s.CaptureOutput == CaptureAutoSave.Mode ? DesktopTools.Native.ScreenshotDirectory.Resolve(s.SaveDirectory) : !string.IsNullOrEmpty(s.SaveDirectory) ? s.SaveDirectory : L.T("Chosen when you save your first screenshot."), Ui.Button(L.T("Choose folder"), () => { var dialog = new Microsoft.Win32.OpenFolderDialog(); if (dialog.ShowDialog(this) == true) Change(x => x.SaveDirectory = dialog.FolderName); Navigate(currentPage); })),

            Ui.Row(L.T("File names"), L.T("Smart names use the app and window title of what you captured, for example \"Chrome – Invoice 1042 – 2026-11-11 09-05-07\". Window titles can contain document names or message subjects."), Ui.Choice(new[] { "Date and time", AppController.SmartFileNamesChoice }, s.CaptureFileNames, v => Change(x => x.CaptureFileNames = v))));

        AutoRedactSettings();
        Group(L.T("Latest screenshot"), Ui.Row(L.T("Pin above applications"),L.T("Resize it or adjust its opacity."), Ui.Button(L.T("Pin screenshot"), controller.PinLast)), Ui.Row(L.T("Edit screenshot"),L.T("Annotate, crop, or cover private details before sharing."), Ui.Button(L.T("Open editor"), controller.RedactLast)), Ui.Row(L.T("Save a copy"), null, Ui.Button(L.T("Save PNG"), controller.SaveLast)));

        var repeat = Ui.Button(L.T("Repeat region"), () => { HideImmediatelyForCapture(); _ = controller.CaptureAsync(true); }); repeat.IsEnabled = controller.CanRepeatCapture && s.CaptureEnabled;

        Group(L.T("Capture again"), Ui.Row(L.T("Last selected region"),L.T("Use the same area while the display layout stays unchanged."), repeat));

        RecentScreenshotList();
    }

    private void RecentScreenshotList()
    {
        var recent = new StackPanel();
        void Refresh()
        {
            recent.Children.Clear();
            recent.Children.Add(CaptureTiles(controller.CaptureHistory.Entries));
            if (controller.CaptureHistory.Entries.Count == 0)
            {
                if (currentPage == "Screenshot library")
                {
                    var message = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 52, 0, 52) };
                    message.Children.Add(DeskIcon("Capture", 30, "DeskMuted"));
                    var title = Ui.Text(L.T("No screenshots yet"), 17, true);
                    title.Margin = new Thickness(0, 12, 0, 16);
                    title.TextAlignment = TextAlignment.Center;
                    message.Children.Add(title);
                    var capture = Ui.ActionButton("Capture", L.T("Capture region"), () =>
                    {
                        HideImmediatelyForCapture();
                        _ = controller.CaptureAsync();
                    });
                    capture.IsEnabled = controller.Settings.CaptureEnabled;
                    capture.HorizontalAlignment = HorizontalAlignment.Center;
                    message.Children.Add(capture);
                    recent.Children.Add(message);
                }
                else recent.Children.Add(Ui.Text(L.T("Your recent screenshots appear here until you quit."), 13, muted: true));
            }
            else
            {
                var clear = Ui.Button(L.T("Clear recent screenshots"), controller.CaptureHistory.Clear, ButtonKind.Ghost);
                clear.HorizontalAlignment = HorizontalAlignment.Right;
                clear.Margin = new Thickness(0, 12, 0, 0);
                recent.Children.Add(clear);
            }
        }
        refreshDeskLibrary = Refresh;
        Refresh();
        if (currentPage == "Screenshot library") page.Children.Add(recent);
        else Group(L.T("Recent screenshots"), recent);
    }

    private void Present()

    {

        var s = controller.Settings;

        Group(L.T("Laser pointer"), Ui.Row(L.T("Color"), null, Ui.ColorButton(s.LaserColor, () => { controller.PickLaserColor(); Navigate(currentPage); })), Ui.Row(L.T("Displays"),L.T("Follow across all monitors, or use the app monitor preference."), Ui.Choice(new[] { "All", "Selected" }, s.LaserMonitorMode, v => Change(x => x.LaserMonitorMode = v))), Ui.Row(L.T("Size"), null, Slider(s.LaserSize, 4, 40, v => Change(x => x.LaserSize = v))), Ui.Row(L.T("Fade duration"),L.T("Seconds"), Slider(s.LaserFadeSeconds, .1, 3, v => Change(x => x.LaserFadeSeconds = v))), Ui.Row(L.T("Start presenting"), null, Ui.Button(L.T("Laser pointer"), () => { Hide(); controller.TogglePresentation("Laser"); })));

        Group(L.T("Cursor spotlight"), Ui.Row(L.T("Displays"),L.T("Follow across all monitors, or use the app monitor preference."), Ui.Choice(new[] { "All", "Selected" }, s.SpotlightMonitorMode, v => Change(x => x.SpotlightMonitorMode = v))), Ui.Row(L.T("Radius"), null, Slider(s.SpotlightRadius, 40, 350, v => Change(x => x.SpotlightRadius = v))), Ui.Row(L.T("Background dimming"), null, Slider(s.SpotlightDim, .1, .9, v => Change(x => x.SpotlightDim = v))), Ui.Row(L.T("Start presenting"), null, Ui.Button(L.T("Spotlight"), () => { Hide(); controller.TogglePresentation("Spotlight"); })));

        if (presentationSection == null) { var heading = Ui.Text(L.T("Presentation aids"), 16, true); heading.Margin = new Thickness(0, 0, 0, 10); page.Children.Add(heading); AidRows(); }

        Group(L.T("Freeze frame"), Ui.Row(L.T("Toggle frozen desktop"), L.T("Annotate a still image; applications keep running underneath."), Ui.Button(L.T("Freeze / unfreeze"), () => _ = controller.FreezeAsync())));

    }

    private void General()

    {

        var s = controller.Settings;
        FeatureSettingsSearch();

        var tabBar = new ContourBorder { CornerRadius = new CornerRadius(10), BorderThickness = new Thickness(1), Padding = new Thickness(4), Margin = new Thickness(0, 0, 0, 18) };
        tabBar.SetResourceReference(Border.BackgroundProperty, "Card");
        tabBar.SetResourceReference(Border.BorderBrushProperty, "Stroke");
        var tabs = new Grid();
        string[] categories = ["Appearance", "Behavior", "Privacy", "Notifications", "Updates", AiModelsTab, "Diagnostics"];
        foreach (var name in categories)
        {
            bool active = name == settingsTab;
            var tab = Ui.Button(L.T(name), () =>
            {
                if (settingsTab == name) return;
                bool backwards = Array.IndexOf(categories, name) < Array.IndexOf(categories, settingsTab);
                settingsTab = name;
                Navigate("Settings");
                SmoothScroll.ScrollToOffset(scroller, 0);
                Motion.PageTransition(page, Motion.Enabled, backwards);
            });
            var tabContent = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var tabIcon = Ui.Icon(name switch { "Appearance" => "Color", "Privacy" => "Shield", "Notifications" => "Notifications", "Updates" => "Refresh", AiModelsTab => "Star", "Diagnostics" => "Check", _ => "Behavior" }, 15);
            tabIcon.Margin = new Thickness(0, 0, 6, 0);
            if (!active) tabIcon.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, "Muted");
            tabContent.Children.Add(tabIcon);
            var tabLabel = Ui.Text(L.T(name), 13, true, !active);
            tabContent.Children.Add(tabLabel);
            tab.Content = tabContent;
            tab.Padding = new Thickness(8, 6, 8, 6);
            tab.MinHeight = 38;
            tab.Margin = new Thickness(2);
            DesignTokens.SetButtonRadius(tab, new CornerRadius(12));
            tab.BorderThickness = new Thickness(0);
            if (active)
            {
                tab.SetResourceReference(BackgroundProperty, "Selected");
            }
            else
            {
                tab.Background = Brushes.Transparent;
                tab.BorderBrush = Brushes.Transparent;
            }
            tabContent.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            tabs.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(tabContent.DesiredSize.Width + 22, GridUnitType.Star) });
            Grid.SetColumn(tab, tabs.Children.Count);
            tabs.Children.Add(tab);
        }
        double preferredWidth = tabs.ColumnDefinitions.Sum(column => column.Width.Value);
        tabs.SizeChanged += (_, _) =>
        {
            // Reserve a scrollbar even on short pages, so selecting Updates never changes the layout.
            bool compact = scroller.ActualWidth - scroller.Padding.Left - scroller.Padding.Right - 32 < preferredWidth;
            foreach (Button button in tabs.Children)
            {
                var row = (StackPanel)button.Content;
                row.Children[0].Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
                row.Orientation = compact ? Orientation.Vertical : Orientation.Horizontal;
                button.Padding = new Thickness(compact ? 2 : 8, 6, compact ? 2 : 8, 6);
                var label = (TextBlock)row.Children[1];
                label.TextAlignment = TextAlignment.Center;
                label.TextWrapping = TextWrapping.Wrap;
            }
        };
        tabBar.Child = tabs;
        page.Children.Add(tabBar);
        if (settingsTab != AiModelsTab) aiModelsStatus = null;
        if (settingsTab == "Behavior") Group(L.T("Language"), Ui.Row(L.T("Interface language"), L.T("DesktopTools restarts automatically to apply the new language."),
            Ui.Choice(L.LanguageNames, L.LanguageNames[Array.IndexOf(L.Languages, s.Language)], async name =>
            {
                if (!await controller.ChangeLanguageAsync(L.Languages[Array.IndexOf(L.LanguageNames, name)])) Navigate("Settings");
            }, translate: false)));
        if (settingsTab == "Appearance")
        {
            Group(L.T("Navigation"),
                CornerPicker.CreateRow(controller),
                Ui.Row(L.T("Navigation layout"), null,
                    Ui.Choice(new[] { "Left sidebar", "Top bar" }, s.NavigationLayout, layout =>
                    {
                        Change(x => x.NavigationLayout = layout);
                        FitDeskRail();
                    })),
                Ui.Row(L.T("Recent tools"), null, Ui.Toggle(s.ShowRecentTools, visible =>
                {
                    Change(x => x.ShowRecentTools = visible);
                    if (!controller.Settings.ShowRecentTools) recentLaunches.Clear();
                    RefreshRecentTools();
                })),
                Ui.Row(L.T("Left sidebar"), null, Ui.ActionButton("Pen", L.T("Edit"), () => Navigate("SidebarEditor"))));
            Group(L.T("Theme"),
                AppearanceChoices.Create(controller, "settings-theme-", () => Navigate("Settings")),
                Ui.Row(L.T("Palette"), null, Ui.Choice(AppSettings.CaptureDeskPalettes.Append("Custom"), s.ThemePreset == "Custom" ? "Custom" : s.CaptureDeskPalette, SelectWorkspacePalette)),
                CaptureDeskPaletteCards(),
                Ui.Row(L.T("Primary color"), null, Ui.ColorButton(WorkspaceTheme.Resolve(s, controller.Dark).Accent.ToString(), () => PickAppearance(false))),
                Ui.Row(L.T("Use custom background"), null, Ui.Toggle(s.UseCustomBackground, v => Change(x => x.UseCustomBackground = v))),
                Ui.Row(L.T("Background color"), null, Ui.ColorButton(s.BackgroundColor, () => PickAppearance(true))));
            var effects = new List<UIElement>
            {
                Ui.Row(L.T("Transparency"), L.T("Use opaque surfaces when disabled."), Ui.Toggle(s.Transparency, v => Change(x => x.Transparency = v)))
            };
            effects.AddRange(BuildAnimationSettings(s));
            Group(L.T("Effects"), effects.ToArray());
        }
        else if (settingsTab == "Diagnostics")
        {
            Diagnostics();
        }
        else if (settingsTab == AiModelsTab)
        {
            AiModelsSettings();
        }
        else if (settingsTab == "Updates")
        {
            page.Children.Add(UpdateCard(preferences: true));
        }
        else if (settingsTab == "Notifications")
        {
            NotificationSettings();
        }
        else if (settingsTab == "Privacy")
        {
            Group(L.T("Screen sharing"),
                Ui.Text(L.T("Screen-sharing support varies. Test the viewer output before presenting."), 13, true),
                Ui.Text(L.T("Drawing, laser, spotlight, click indicators and shortcut labels are always visible to your audience. Their controls can be hidden separately."), 12, muted: true),
                Ui.Row(L.T("Hide main app"), L.T("Hide the DesktopTools main window from supported screen-sharing apps."), Ui.Toggle(s.HideMainWindowFromCapture ?? false, v => Change(x => x.HideMainWindowFromCapture = v))));
            var featureRows = new List<UIElement>();
            foreach (string feature in AppCapturePrivacy.FeatureGroups)
            {
                var key = feature;
                var toggle = Ui.Toggle(AppCapturePrivacy.ShouldHideFeature(key, s), hide => Change(x => x.CaptureVisibilityOverrides[key] = hide));
                toggle.Tag = "capture-privacy-" + key;
                var row = Ui.Row(L.T(key), L.T("Hide this tool from supported screen sharing and recordings."), toggle);
                BindVisibilityReset(row, key);
                featureRows.Add(row);
            }
            var hiddenList = new StackPanel(); foreach (var row in featureRows) hiddenList.Children.Add(row);
            var hiddenHeader = Ui.Text("", 14, true);
            void RefreshHiddenCount() => hiddenHeader.Text = L.T("Hidden features") + " · " +
                AppCapturePrivacy.FeatureGroups.Count(feature => AppCapturePrivacy.ShouldHideFeature(feature, controller.Settings)) + " / " + AppCapturePrivacy.FeatureGroups.Length;
            stateRefreshers.Add(RefreshHiddenCount); RefreshHiddenCount();
            var hidden = new Expander { Header = hiddenHeader, Content = hiddenList, Tag = "privacy-features", IsExpanded = true };
            page.Children.Add(Ui.Card(hidden));
            var individual = new List<UIElement>();
            foreach (string tool in AppCapturePrivacy.IndividualTools)
            {
                var key = tool;
                var row = Ui.Row(L.T(key), L.T("Hide this tool from supported screen sharing and recordings."), Ui.Toggle(AppCapturePrivacy.ShouldHideFeature(key, s), hide => Change(x => x.CaptureVisibilityOverrides[key] = hide)));
                BindVisibilityReset(row, key);
                individual.Add(row);
            }
            void BindVisibilityReset(Grid row, string key)
            {
                if (revealSetting is { Route: "Privacy" } target && target.Title == key) RevealOption(row);
                SetResetMenu(row, () => { Change(state => state.CaptureVisibilityOverrides.Remove(key)); Navigate("Settings"); });
            }
            Group(L.T("Individual tool visibility"), individual.ToArray());
            BlackoutSettings();
        }
        else
        {
            Group(L.T("App behavior"), Ui.Row(L.T("Start at login"),L.T("Launch quietly in the system tray."), Ui.Toggle(s.StartAtLogin, v => Change(x => x.StartAtLogin = v))), Ui.Row(L.T("Active monitor"),L.T("Changing this ends the current drawing session."), Ui.Choice(new[] { "Cursor", "Primary" }, s.MonitorMode, v => Change(x => x.MonitorMode = v))), Ui.Row(L.T("Close to system tray"),L.T("Use Quit in the tray menu to exit completely."), Ui.Text(L.T("Always"), 13, muted: true)));
            Group(L.T("Text editor"), Ui.Row(L.T("Default app for .md files"),
                L.T("Optional. Choose DesktopTools in Windows Settings or keep your current app."),
                Ui.Button(L.T("Windows Settings"), () => MarkdownDefaultDialog.ChooseDefault(this))));
            Group(L.T("Preferences"),
                Ui.Row(L.T("Restore defaults"), L.T("Resets app settings and shortcuts."), Ui.Button(L.T("Reset preferences"), () => { if (!ConfirmationDialog.Ask(this, L.T("Reset preferences"), L.T("Reset all preferences? Your current drawing will be cleared."), L.T("Reset preferences"))) return; Change(x => { var defaults = new AppSettings(); foreach (var p in typeof(AppSettings).GetProperties().Where(p => p.CanWrite && p.Name != nameof(AppSettings.AiModelsFolder))) p.SetValue(x, p.GetValue(defaults)); }); Navigate("Settings"); })),
                Ui.Row(L.T("Export settings"), L.T("Saves settings, shortcuts and notes to one zip file you can open on another PC. Nothing is uploaded."), Ui.Button(L.T("Export…"), () => controller.RequestSettingsExport(this))),
                Ui.Row(L.T("Import settings"), L.T("Replaces your settings and notes with a file made by Export settings, then restarts."), Ui.Button(L.T("Import…"), () => controller.RequestSettingsImport(this))),
                Ui.Row(L.T("Reset all app data"), L.T("Deletes local settings and notes, then restarts DesktopTools with first-run setup. Exported files stay where you saved them.") + " " + L.T("Downloaded AI models and translation packs are deleted too."), Ui.Button(L.T("Delete app data"), () => controller.RequestDataReset(this))));
        }
    }
    private void SelectWorkspacePalette(string name)
    {
        if (name == "Custom") { PickAppearance(false); return; }
        Change(s => s.SelectPalette(name));
        Navigate("Settings");
    }

    private void PickAppearance(bool background)
    {
        var s = controller.Settings;
        controller.ShowControlDialog(new ColorPickerWindow(background ? s.BackgroundColor : WorkspaceTheme.Resolve(s, controller.Dark).Accent.ToString().Remove(1, 2), value => controller.UpdateSettings(x => { if (background) { x.BackgroundColor = value; x.UseCustomBackground = true; } else { x.ThemePreset = "Custom"; x.PrimaryColor = value; } })) { Owner = this });
        Navigate("Settings");
    }



}
