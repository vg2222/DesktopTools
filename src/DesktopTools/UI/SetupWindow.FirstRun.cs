using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using DesktopTools.Localization;

namespace DesktopTools.UI;

internal sealed partial class SetupWindow
{
    private readonly StackPanel navigation = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
    private readonly Grid footer = new();
    private Button skip = null!;
    private Border finishSlot = new();
    private StackPanel ready = new();
    private StackPanel sharing = new();
    private bool compact;

    private FrameworkElement BuildLayout()
    {
        Width = FirstRun ? Math.Min(1080, SystemParameters.WorkArea.Width - 24) : 960;
        Height = FirstRun ? Math.Min(748, SystemParameters.WorkArea.Height - 24) : 680;
        if (FirstRun)
        {
            MinWidth = Math.Min(660, Width);
            MinHeight = Math.Min(465, Height);
            ResizeMode = ResizeMode.CanResize;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            UtilityWindowChrome.EnableBackdrop(this);
            Icon = Ui.AppWindowIcon();
            SetResourceReference(BackgroundProperty, "Surface");
            Loaded += (_, _) =>
            {
                FocusManager.SetFocusedElement(this, next);
                next.Focus();
            };
            // Handle Escape only when an open combo box hasn't consumed it.
            KeyDown += (_, e) =>
            {
                if (e.Key != Key.Escape || Keyboard.Modifiers != ModifierKeys.None) return;
                e.Handled = true;
                if (TryLeaveSetupSidebar()) return;
                if (renderedStep == 4 && sharing.IsVisible) ShowSharing(false);
                else Close();
            };
        }

        var surface = new Grid { ClipToBounds = true };
        var page = new Grid();
        firstRunPage = page;
        surface.Children.Add(page);
        KeyboardNavigation.SetTabNavigation(surface, KeyboardNavigationMode.Cycle);
        KeyboardNavigation.SetControlTabNavigation(surface, KeyboardNavigationMode.Cycle);
        page.SetResourceReference(Panel.BackgroundProperty, "BackdropBase");
        if (!SystemParameters.HighContrast)
        {
            page.Children.Add(Glow(new Point(.14, .06), .76, .08));
            page.Children.Add(Glow(new Point(.94, .94), .64, .055));
        }
        var winter = new Presentation.WinterBackdrop(() => controller.Settings.NewYearTheme,
            () => controller.Dark, () => Motion.Enabled, .38);
        page.Children.Add(winter);
        winter.Loaded += (_, _) => controller.SettingsChanged += winter.Refresh;
        winter.Unloaded += (_, _) => controller.SettingsChanged -= winter.Refresh;
        var layout = new Grid();
        page.Children.Add(layout);
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        layout.RowDefinitions.Add(new RowDefinition());
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var caption = UtilityWindowChrome.Header(this, "DesktopTools", Close, L.T("Close setup"), 15,
            allowMinimize: FirstRun, allowMaximize: FirstRun);
        var identity = new DockPanel { Margin = new Thickness(22, 8, 8, 8) };
        var logo = Ui.AppIcon(26);
        logo.Margin = new Thickness(0, 0, 10, 0);
        DockPanel.SetDock(logo, Dock.Left);
        identity.Children.Add(logo);
        caption.Margin = new Thickness(0);
        identity.Children.Add(caption);
        layout.Children.Add(identity);

        steps.MaxWidth = 740;
        Grid.SetRow(steps, 1);
        layout.Children.Add(steps);
        body.MaxWidth = 900;
        Grid.SetRow(body, 2);
        layout.Children.Add(body);

        skip = Ui.Button(L.T("Set up later"), () =>
        {
            if (!finishing && !controller.Settings.UpgradeSetupRequired && controller.UpdateSettings(s => s.Setup.Status = Core.SetupStatus.Skipped)) Close();
        }, ButtonKind.Ghost);
        skip.Tag = "setup-skip";
        if (controller.Settings.UpgradeSetupRequired) skip.Visibility = Visibility.Collapsed;
        Ui.SetGlyph(skip, null);
        skip.Content = Ui.IconLabel("Timer", L.T("Set up later"), 16, textSize: 14);
        skip.MinHeight = 38;
        skip.Margin = new Thickness(0);
        skip.Padding = new Thickness(14, 8, 14, 8);
        DesignTokens.SetButtonRadius(skip, new CornerRadius(14));
        skip.HorizontalAlignment = HorizontalAlignment.Left;
        footer.ColumnDefinitions.Add(new ColumnDefinition());
        footer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        footer.Children.Add(skip);
        footer.MaxWidth = 900;
        Grid.SetColumn(navigation, 1);
        Ui.SetGlyph(back, null);
        Ui.SetGlyph(next, null);
        back.SetResourceReference(BackgroundProperty, "Field");
        back.Content = FooterAction(L.T("Back"), false);
        back.Margin = new Thickness(0, 0, 12, 0);
        back.MinWidth = 112;
        back.Padding = new Thickness(16, 0, 20, 0);
        next.Padding = new Thickness(20, 0, 8, 0);
        back.MinHeight = next.MinHeight = 38;
        DesignTokens.SetButtonRadius(back, new CornerRadius(12));
        DesignTokens.SetButtonRadius(next, new CornerRadius(12));
        navigation.Children.Add(back);
        navigation.Children.Add(next);
        footer.Children.Add(navigation);
        Grid.SetRow(footer, 3);
        layout.Children.Add(footer);

        void ArrangeStage(double width, double height)
        {
            bool narrow = width < 820;
            bool low = height < 630;
            double gutter = narrow ? 22 : 42;
            steps.Margin = new Thickness(gutter, low ? 5 : 20, gutter, low ? 14 : 28);
            body.Margin = new Thickness(gutter, 0, gutter, 0);
            footer.Margin = new Thickness(gutter, low ? 10 : 18, gutter, low ? 14 : 28);
            if (narrow == compact) return;
            compact = narrow;
            if (renderedStep >= 0) RenderProgress(renderedStep);
        }
        ArrangeStage(Width, Height);
        surface.SizeChanged += (_, e) => ArrangeStage(e.NewSize.Width, e.NewSize.Height);
        if (FirstRun) return surface;
        var card = Ui.Card(surface, 0);
        card.Margin = new Thickness(0);
        card.SizeChanged += (_, _) =>
        {
            if (surface.ActualWidth > 0 && surface.ActualHeight > 0)
                surface.Clip = new RectangleGeometry(new Rect(surface.RenderSize), card.CornerRadius.TopLeft, card.CornerRadius.TopLeft);
        };
        return card;
    }

    private static FrameworkElement FooterAction(string label, bool forward, bool done = false)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var text = Ui.Text(label, 15, true);
        text.VerticalAlignment = VerticalAlignment.Center;
        var arrow = new System.Windows.Shapes.Path
        {
            Data = Geometry.Parse(done ? "M 2,8 L 6,12 14,4" : "M 1,8 H 15 M 9,2 L 15,8 9,14"),
            StrokeThickness = 1.8, StrokeLineJoin = PenLineJoin.Round,
            StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
            Width = 16, Height = 16, HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        arrow.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, forward ? "Accent" : "Text");
        if (forward)
        {
            text.SetResourceReference(TextBlock.ForegroundProperty, "AccentText");
            row.Children.Add(text);
            var lens = new Border { Child = arrow, Width = 26, Height = 26, CornerRadius = new CornerRadius(13), Margin = new Thickness(16, 0, 0, 0) };
            lens.SetResourceReference(Border.BackgroundProperty, "AccentText");
            row.Children.Add(lens);
        }
        else
        {
            arrow.RenderTransformOrigin = new Point(.5, .5);
            arrow.RenderTransform = new RotateTransform(180);
            arrow.Margin = new Thickness(0, 0, 10, 0);
            row.Children.Add(arrow);
            row.Children.Add(text);
        }
        return row;
    }

    private int previousProgress = -1;
    private void RenderProgress(int step)
    {
        steps.Children.Clear();
        steps.ColumnDefinitions.Clear();
        for (int i = 0; i < Steps.Length; i++)
        {
            steps.ColumnDefinitions.Add(new ColumnDefinition());
            var item = new StackPanel();
            var label = Ui.Text(L.T(Steps[i]), compact ? 12 : 13, i == step, muted: i != step);
            label.TextAlignment = TextAlignment.Center;
            var line = new Border { Height = 3, CornerRadius = new CornerRadius(2), Margin = new Thickness(3, 10, 3, 0) };
            line.SetResourceReference(Border.BackgroundProperty, i <= step ? "AccentOnSurface" : "Stroke");
            if (i < step) line.Opacity = .48;
            if (i == step && previousProgress >= 0 && step != previousProgress && Motion.Enabled)
            {
                var fill = new ScaleTransform(1, 1);
                line.RenderTransformOrigin = new Point(step > previousProgress ? 0 : 1, .5);
                line.RenderTransform = fill;
                fill.BeginAnimation(ScaleTransform.ScaleXProperty, Motion.Tween(.15, 1, Motion.ContentDuration, Motion.InOut));
            }
            item.Children.Add(label);
            item.Children.Add(line);
            Grid.SetColumn(item, i);
            steps.Children.Add(item);
        }
        previousProgress = step;
    }

    private static Border Glow(Point center, double radius, double opacity)
    {
        var mask = new RadialGradientBrush(Colors.White, Colors.Transparent)
        {
            Center = center, GradientOrigin = center, RadiusX = radius, RadiusY = radius
        };
        mask.Freeze();
        var glow = new Border { OpacityMask = mask, Opacity = opacity, IsHitTestVisible = false };
        glow.SetResourceReference(Border.BackgroundProperty, "AccentOnSurface");
        return glow;
    }
}
