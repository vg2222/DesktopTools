using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using DesktopTools.Localization;

namespace DesktopTools.UI;

internal static class NotificationSurface
{
    internal static readonly FontFamily NoticeFont = new(new Uri("pack://application:,,,/"), "/DesktopTools;component/Assets/Fonts/#Inter, Segoe UI");
    internal const double NewsWidth = 520;
    internal const double AlertWidth = 464;
    internal const double ActionWidth = 380;
    internal const double MessageWidth = 320;

    internal static (string Label, Action Run)[] ScreenshotActions(Action edit, Action saveOrShow, Action pin, bool saved = false) =>
        [("Edit", edit), (saved ? "Show in folder" : "Save PNG", saveOrShow), ("Pin", pin)];

    internal static (string Label, string Icon, string Brush) Severity(NotificationKind kind) => kind switch
    {
        NotificationKind.Warning => ("Warning", "Warning", "Warning"),
        NotificationKind.Error => ("Error", "Error", "Danger"),
        NotificationKind.Security => ("Security notice", "Shield", "Warning"),
        _ => ("Info", "About", "AccentOnSurface")
    };
    internal static NotificationKind AnnouncementKind(string kind) => kind switch
    {
        "security" => NotificationKind.Security,
        "warning" => NotificationKind.Warning,
        "error" => NotificationKind.Error,
        _ => NotificationKind.Info
    };

    internal static Border CreateInAppToast(string message, NotificationKind kind = NotificationKind.Info)
    {
        var row = new Grid { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var logo = Ui.AppMark(18, kind == NotificationKind.Info ? "Text" : Severity(kind).Brush, "Muted");
        logo.Name = "NotificationLogo";
        logo.Margin = new Thickness(0, 0, 10, 0);
        logo.VerticalAlignment = VerticalAlignment.Center;
        row.Children.Add(logo);

        var text = Ui.Text(message, 13.5, bold: true);
        text.Name = "NotificationMessage";
        text.FontFamily = NoticeFont;
        text.FontWeight = FontWeights.SemiBold;
        text.TextAlignment = TextAlignment.Center;
        text.TextWrapping = TextWrapping.Wrap;
        // Center the font's natural line box against the mark. A fixed line
        // height adds leading that is especially visible on single-line messages.
        text.VerticalAlignment = VerticalAlignment.Center;
        AutomationProperties.SetLiveSetting(text, kind is NotificationKind.Security or NotificationKind.Error
            ? AutomationLiveSetting.Assertive : AutomationLiveSetting.Polite);
        Grid.SetColumn(text, 1);
        row.Children.Add(text);

        var pill = new Border
        {
            Child = row,
            Padding = new Thickness(18, 10, 18, 10),
            CornerRadius = new CornerRadius(20),
            BorderThickness = new Thickness(1),
            UseLayoutRounding = true,
            SnapsToDevicePixels = true
        };
        TextOptions.SetTextFormattingMode(pill, TextFormattingMode.Ideal);
        TextOptions.SetTextRenderingMode(pill, TextRenderingMode.ClearType);
        TextElement.SetFontFamily(pill, NoticeFont);
        pill.SetResourceReference(Border.BackgroundProperty, "Surface");
        pill.SetResourceReference(Border.BorderBrushProperty, "Divider");
        if (!SystemParameters.HighContrast)
        {
            pill.Effect = new DropShadowEffect
            {
                Color = Colors.Black, BlurRadius = 22, ShadowDepth = 6, Opacity = .24, Direction = 270
            };
        }
        return pill;
    }

    internal static Border Create(string message, NotificationKind kind, string style, Action dismiss, BitmapSource? image = null, (string Label, Action Run)[]? actions = null, double? progress = null, double? previousProgress = null, string? updateVersion = null, Border? existing = null, ContextMenu? overflow = null, string? newsTitle = null, bool floating = false, Action<TextBlock?, TextBlock, Panel>? presentNews = null)
    {
        bool news = newsTitle != null;
        bool preview = style == "Preview" && image != null && kind == NotificationKind.Info;
        bool compact = !news && style == "Capsule" && actions is not { Length: > 0 } && !progress.HasValue;
        var severity = Severity(kind);
        string title = kind == NotificationKind.Info ? "DesktopTools" : L.T(severity.Label);
        bool update = updateVersion != null && kind == NotificationKind.Info;
        if (update) title = $"DesktopTools   {AppController.CurrentVersion}  →  {updateVersion}";
        bool capture = image != null && kind == NotificationKind.Info;
        var layout = new Grid();
        // Keep the icon, its label and the dismiss affordance on one centerline.
        // Extra detail, progress and actions must not pull the icon down.
        for (int i = 0; i < 4; i++) layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        layout.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        layout.ColumnDefinitions.Add(new ColumnDefinition());
        layout.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        FrameworkElement leading;
        if (preview)
        {
            const double width = 60, height = 44;
            leading = new Image
            {
                Source = image, Width = width, Height = height, Stretch = Stretch.UniformToFill,
                Clip = new RectangleGeometry(new Rect(0, 0, width, height), 11, 11)
            };
            RenderOptions.SetBitmapScalingMode(leading, BitmapScalingMode.HighQuality);
        }
        else if (capture)
        {
            leading = DialogPresentation.Symbol("Capture", 34, "AccentOnSurface");
        }
        else if (update || progress.HasValue)
        {
            leading = DialogPresentation.Symbol("Refresh", 36, "AccentOnSurface");
        }
        else if (kind != NotificationKind.Info)
        {
            leading = DialogPresentation.Symbol(severity.Icon, compact ? 32 : 36, severity.Brush);
        }
        else
        {
            leading = Ui.AppMark(compact ? 24 : 28, "Text", "Muted");
        }
        leading.Name = "NotificationIcon";
        leading.Margin = new Thickness(0, 0, news ? 14 : 12, 0);
        leading.VerticalAlignment = VerticalAlignment.Center;
        layout.Children.Add(leading);
        var body = new StackPanel { Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center };
        var heading = Ui.Text(title, 12, muted: kind == NotificationKind.Info);
        heading.FontFamily = NoticeFont;
        heading.FontWeight = FontWeights.Medium;
        if (kind != NotificationKind.Info) heading.SetResourceReference(TextBlock.ForegroundProperty, severity.Brush);
        heading.Margin = new Thickness(0, 0, 0, 2);
        if (!capture && (!compact || kind != NotificationKind.Info) && (!news || kind != NotificationKind.Info)) body.Children.Add(heading);
        TextBlock? headline = null;
        if (newsTitle != null)
        {
            headline = Ui.Text(newsTitle, 16, bold: true);
            headline.Name = "NewsHeadline";
            headline.FontFamily = NoticeFont;
            headline.LineHeight = 22;
            body.Children.Add(headline);
        }
        var text = Ui.Text(message, news ? 14 : 15, muted: news);
        text.FontFamily = NoticeFont;
        text.FontWeight = !news && message.Length <= 64 && !message.Contains('\n') ? FontWeights.SemiBold : FontWeights.Normal;
        if (!compact || kind != NotificationKind.Info) text.LineHeight = 20;
        text.Name = "NotificationMessage";
        AutomationProperties.SetLiveSetting(text, kind is NotificationKind.Security or NotificationKind.Error
            ? AutomationLiveSetting.Assertive : AutomationLiveSetting.Polite);
        var scroll = new ScrollViewer
        {
            Content = text, MaxHeight = 188,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
        };
        if (news)
        {
            scroll.Margin = new Thickness(0, 2, 6, 0);
            Grid.SetRow(scroll, 1);
            Grid.SetColumn(scroll, 1);
            layout.Children.Add(scroll);
        }
        else body.Children.Add(scroll);
        if (capture)
        {
            var detail = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 2, 0, 0) };
            var dimensions = Ui.Text("PNG  ·  " + L.F($"{image!.PixelWidth} × {image.PixelHeight} px"), 12, muted: true);
            dimensions.FontFamily = NoticeFont;
            detail.Children.Add(dimensions);
            body.Children.Add(detail);
        }
        if (progress.HasValue)
        {
            var bar = CreateProgressBar(progress.Value, previousProgress);
            bar.Margin = new Thickness(0, 9, 6, 3);
            Grid.SetRow(bar, 2);
            Grid.SetColumn(bar, 1);
            layout.Children.Add(bar);
        }
        if (actions?.Length > 0)
        {
            var buttons = new ActionRow { Name = "NotificationActions", HorizontalAlignment = HorizontalAlignment.Stretch, FillCapture = capture };
            static bool IsPrimary(string label) => label is "Update" or "Download and update" or "Edit" or "Open notifications";
            foreach (var action in actions.OrderByDescending(a => IsPrimary(a.Label)))
            {
                string label = L.T(action.Label);
                bool primary = IsPrimary(action.Label);
                var button = Ui.Button(label, action.Run, primary);
                string? icon = action.Label switch
                {
                    "Edit" => "Pen", "Save PNG" => "Save", "Pin" => "Pin", "Show in folder" => "Folder",
                    "Update" or "Download and update" => "Refresh", "Release notes" => "Notes",
                    "Show details" => "About", _ => null
                };
                Ui.SetGlyph(button, null);
                button.Focusable = false;
                button.FontFamily = NoticeFont;
                button.FontSize = 13;
                button.FontWeight = primary ? FontWeights.SemiBold : FontWeights.Medium;
                button.MinHeight = 32;
                button.MinWidth = 0;
                button.Padding = new Thickness(9, 5, 9, 5);
                button.Margin = new Thickness(buttons.Children.Count == 0 ? 0 : 8, 12, 0, 0);
                if (action.Label is "Dismiss" or "Cancel") button.Background = Brushes.Transparent;
                if (action.Label == "Dismiss") button.Name = "NotificationDismiss";
                if (icon != null)
                {
                    var face = (StackPanel)Ui.IconLabel(icon, action.Label == "Show in folder" ? L.T("Folder") : label, 15, primary, 12.5);
                    var caption = (TextBlock)face.Children[1];
                    caption.Margin = new Thickness(6, 0, 0, 0);
                    caption.FontFamily = NoticeFont;
                    caption.FontWeight = button.FontWeight;
                    button.Content = face;
                    Ui.Tip(button, label);
                    if (!primary) buttons.SecondaryCaptions.Add(caption);
                }
                DesignTokens.SetButtonRadius(button, new CornerRadius(16));
                buttons.Children.Add(button);
            }
            if (overflow != null)
            {
                var more = Ui.IconButton("Chevron", L.T("More options"), () => { });
                more.Click += (_, _) =>
                {
                    overflow.PlacementTarget = more;
                    overflow.Placement = PlacementMode.Custom;
                    overflow.IsOpen = !overflow.IsOpen;
                };
                more.Name = "CaptureMore";
                more.Width = more.Height = more.MinHeight = 32; more.MinWidth = 0;
                more.Focusable = false;
                more.Padding = new Thickness(8); more.Margin = new Thickness(8, 12, 0, 0);
                more.SetResourceReference(Control.BackgroundProperty, "Field");
                var arrow = Ui.Icon("Chevron", 14);
                var turn = new RotateTransform(90);
                arrow.RenderTransformOrigin = new Point(.5, .5);
                arrow.RenderTransform = turn;
                more.Content = arrow;
                overflow.Opened += TurnUp;
                overflow.Closed += TurnDown;
                void TurnUp(object? sender, RoutedEventArgs args)
                {
                    more.SetResourceReference(Control.BackgroundProperty, "Selected");
                    Motion.Retarget(turn, RotateTransform.AngleProperty, 270, Motion.IndicatorDuration, Motion.Enabled);
                }
                void TurnDown(object? sender, RoutedEventArgs args)
                {
                    more.SetResourceReference(Control.BackgroundProperty, "Field");
                    Motion.Retarget(turn, RotateTransform.AngleProperty, 90, Motion.IndicatorDuration, Motion.Enabled);
                }
                more.Unloaded += (_, _) => { overflow.Opened -= TurnUp; overflow.Closed -= TurnDown; };
                more.ContextMenu = overflow;
                overflow.PlacementTarget = more;
                overflow.Placement = PlacementMode.Custom;
                overflow.CustomPopupPlacementCallback = (popup, anchor, _) =>
                [
                    new CustomPopupPlacement(new Point(anchor.Width - popup.Width, anchor.Height + 5), PopupPrimaryAxis.Horizontal),
                    new CustomPopupPlacement(new Point(anchor.Width - popup.Width, -popup.Height - 5), PopupPrimaryAxis.Horizontal)
                ];
                DesignTokens.SetButtonRadius(more, new CornerRadius(16));
                buttons.Children.Add(more);
            }
            presentNews?.Invoke(headline, text, buttons);
            Grid.SetRow(buttons, 3);
            if (news) Grid.SetColumn(buttons, 1);
            Grid.SetColumnSpan(buttons, news ? 2 : 3);
            layout.Children.Add(buttons);
        }
        Grid.SetColumn(body, 1); layout.Children.Add(body);
        var close = Ui.IconButton("Close", L.T("Dismiss notification"), dismiss);
        close.Name = "NotificationClose"; close.Width = close.Height = close.MinHeight = 32;
        close.Focusable = false;
        close.Background = Brushes.Transparent;
        close.Padding = new Thickness(8); close.Margin = new Thickness(0); close.Content = Ui.Icon("Close", 12);
        close.VerticalAlignment = VerticalAlignment.Center;
        DesignTokens.SetButtonRadius(close, new CornerRadius(16));
        Grid.SetColumn(close, 2); layout.Children.Add(close);
        var surface = existing ?? new Border {
            BorderThickness = new Thickness(1), UseLayoutRounding = true, SnapsToDevicePixels = true };
        surface.Padding = new Thickness(16, 14, 16, compact ? 14 : 16);
        if (floating)
        {
            // Reserve clean transparent headroom so top-down entrance and upward exit glides never clip.
            surface.Margin = new Thickness(0, 12, 0, 12);
        }
        TextOptions.SetTextFormattingMode(surface, TextFormattingMode.Ideal);
        // A layered HWND is composited over an unknown desktop. Subpixel RGB
        // filtering here creates colored edges, especially during an entrance.
        TextOptions.SetTextRenderingMode(surface, TextRenderingMode.Grayscale);
        TextOptions.SetTextHintingMode(surface, TextHintingMode.Animated);
        TextElement.SetFontFamily(surface, NoticeFont);
        surface.Child = layout;
        surface.CornerRadius = new CornerRadius(28);
        surface.SetResourceReference(Border.BackgroundProperty, "Surface");
        surface.SetResourceReference(Border.BorderBrushProperty, "Divider");
        return surface;
    }

    // Measure against the available width, not the width of the previous row.
    // A translated label can be restored as soon as the owner grows. The window
    // measures at its final height before its very first frame.
    private sealed class ActionRow : WrapPanel
    {
        internal bool FillCapture { get; init; }
        internal List<TextBlock> SecondaryCaptions { get; } = [];
        protected override Size MeasureOverride(Size availableSize)
        {
            var actions = Children.OfType<Button>().Where(b => b.Name != "CaptureMore").ToArray();
            if (FillCapture) foreach (var button in actions) button.Width = double.NaN;
            foreach (var caption in SecondaryCaptions) caption.Visibility = Visibility.Visible;
            var unconstrained = new Size(double.PositiveInfinity, availableSize.Height);
            double width = base.MeasureOverride(unconstrained).Width;
            if (width > availableSize.Width)
            {
                // Keep as many labels as possible. Among captions that solve the
                // overflow on their own, hide the shortest one.
                double excess = width - availableSize.Width;
                var candidates = SecondaryCaptions.OrderBy(c => c.DesiredSize.Width).ToArray();
                var single = candidates.FirstOrDefault(c => c.DesiredSize.Width >= excess);
                if (single != null) single.Visibility = Visibility.Collapsed;
                else foreach (var caption in candidates.Reverse())
                {
                    excess -= caption.DesiredSize.Width;
                    caption.Visibility = Visibility.Collapsed;
                    if (excess <= 0) break;
                }
            }
            if (FillCapture && actions.Length > 0 && double.IsFinite(availableSize.Width))
            {
                double remaining = availableSize.Width - base.MeasureOverride(unconstrained).Width;
                if (remaining > 0)
                    foreach (var button in actions)
                        button.Width = button.DesiredSize.Width - button.Margin.Left + Math.Floor(remaining / actions.Length);
            }
            return base.MeasureOverride(availableSize);
        }
    }

    internal static ProgressBar CreateProgressBar(double value, double? previous)
    {
        double target = double.IsFinite(value) ? Math.Clamp(value, 0, 1) : 0;
        var bar = new ProgressBar { Name = "UpdateProgress", Minimum = 0, Maximum = 1, Value = target,
            Height = 6, Margin = new Thickness(0, 9, 0, 3), BorderThickness = new Thickness(0) };
        bar.SetResourceReference(Control.ForegroundProperty, "AccentOnSurface");
        bar.SetResourceReference(Control.BackgroundProperty, "Field");
        var track = new FrameworkElementFactory(typeof(Grid)); track.Name = "PART_Track";
        track.SetValue(UIElement.ClipToBoundsProperty, true);
        var background = new FrameworkElementFactory(typeof(Border));
        background.SetValue(Border.CornerRadiusProperty, new CornerRadius(4));
        background.SetBinding(Border.BackgroundProperty, new System.Windows.Data.Binding(nameof(Control.Background))
            { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent) });
        track.AppendChild(background);
        var indicator = new FrameworkElementFactory(typeof(Border)); indicator.Name = "PART_Indicator";
        indicator.SetValue(Border.CornerRadiusProperty, new CornerRadius(4));
        indicator.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Left);
        indicator.SetBinding(Border.BackgroundProperty, new System.Windows.Data.Binding(nameof(Control.Foreground))
            { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent) });
        track.AppendChild(indicator);
        bar.Template = new ControlTemplate(typeof(ProgressBar)) { VisualTree = track };
        AutomationProperties.SetName(bar, L.T("Downloading update…"));
        AutomationProperties.SetHelpText(bar, $"{Math.Round(target * 100)}%");
        if (previous.HasValue && Motion.Enabled)
        {
            double start = double.IsFinite(previous.Value) ? Math.Clamp(previous.Value, 0, 1) : target;
            if (Math.Abs(start - target) > .001)
                bar.Loaded += (_, _) => bar.BeginAnimation(RangeBase.ValueProperty,
                    new DoubleAnimation(start, target, Motion.ScaleDuration(TimeSpan.FromMilliseconds(200)))
                    { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }, FillBehavior = FillBehavior.Stop });
        }
        return bar;
    }
}
