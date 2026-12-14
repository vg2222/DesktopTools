using DesktopTools.Localization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shell;
using DesktopTools.Native;

namespace DesktopTools.UI;

internal static class UtilityWindowChrome
{
    internal static void SetFrame(Window window, double captionHeight, Thickness resizeBorder)
    {
        var chrome = new WindowChrome
        {
            CaptionHeight = captionHeight, ResizeBorderThickness = resizeBorder, UseAeroCaptionButtons = false
        };
        RoundedWindowRegion.ConfigureChrome(window, chrome);
        WindowChrome.SetWindowChrome(window, chrome);
    }

    // Standard tool windows can use DWM acrylic. Ink, selection and floating HUD surfaces
    // keep their layered windows and must not opt into this chrome.
    internal static void EnableBackdrop(Window window)
    {
        Motion.WindowEntrance(window);
        window.WindowStyle = WindowStyle.None; window.AllowsTransparency = false;
        SetFrame(window, 52, window.ResizeMode is ResizeMode.NoResize or ResizeMode.CanMinimize ? new Thickness(0) : new Thickness(6, 0, 6, 6));
        window.SourceInitialized += InitializeBackdrop;
        window.Loaded += LoadedBackdrop;
        window.SizeChanged += (_, _) => ClipContent(window);
        window.StateChanged += (_, _) => ClipContent(window);
    }
    private static void InitializeBackdrop(object? sender, EventArgs args)
    {
        var window = (Window)sender!; window.SourceInitialized -= InitializeBackdrop;
        // Establish the final frame and client bounds before WPF measures SizeToContent.
        DesktopTools.Presentation.WindowDismissal.Attach(window, () => Motion.Enabled);
        if (window.Content is Border surface)
        {
            surface.Margin = new Thickness(0);
            surface.SetResourceReference(Border.BackgroundProperty, "Surface");
            surface.BorderThickness = new Thickness(0);
            surface.CornerRadius = new CornerRadius(0);
        }
        ApplyBackdrop(window);
    }
    private static void LoadedBackdrop(object sender, RoutedEventArgs args)
    {
        var window = (Window)sender; window.Loaded -= LoadedBackdrop;
        ClipContent(window);
    }
    internal static void ClipContent(Window window)
    {
        if (window.Content is not FrameworkElement content || content.ActualWidth <= 0 || content.ActualHeight <= 0) return;
        // The HWND owns the outer curve. Paint beneath it so antialiasing on a
        // second, identical WPF curve cannot reveal pale acrylic at the corners.
        if (content is Border border) border.CornerRadius = new CornerRadius(0);
        content.Clip = new RectangleGeometry(new Rect(0, 0, content.ActualWidth, content.ActualHeight));
    }
    private static void ApplyBackdrop(Window window)
    {
        bool transparency = (Application.Current as App)?.Controller?.Settings.Transparency ?? window.TryFindResource("GlassSurface") is LinearGradientBrush;
        bool dark = window.TryFindResource("Surface") is SolidColorBrush surface && surface.Color.R < 128;
        NativeWindowService.ApplyBackdrop(window, dark, transparency);
    }

    internal static Border DialogCard(Window window, FrameworkElement header, UIElement body, FrameworkElement actions, double padding)
    {
        Motion.WindowEntrance(window, dialog: true);
        if (!window.AllowsTransparency) window.SetResourceReference(Control.BackgroundProperty, "Surface");
        var layout = new DockPanel();
        DockPanel.SetDock(header, Dock.Top); layout.Children.Add(header);
        DockPanel.SetDock(actions, Dock.Bottom); layout.Children.Add(actions);
        var scroll = new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        SmoothScroll.Enable(scroll); layout.Children.Add(scroll);
        // The inset content cannot reach the corners. A second rounded clip
        // would antialias the rim twice and break its curve on layered dialogs.
        var card = new Border
        {
            Child = layout, Padding = new Thickness(padding),
            CornerRadius = DesignTokens.PanelRadius, BorderThickness = new Thickness(1)
        };
        card.SetBinding(FrameworkElement.MaxWidthProperty, new Binding(nameof(Window.MaxWidth)) { Source = window });
        card.SetBinding(FrameworkElement.MaxHeightProperty, new Binding(nameof(Window.MaxHeight)) { Source = window });
        card.SetResourceReference(Border.BackgroundProperty, window.AllowsTransparency ? "GlassSurface" : "Surface");
        card.SetResourceReference(Border.BorderBrushProperty, "GlassRim");
        double maxWidth = window.MaxWidth, maxHeight = window.MaxHeight, minWidth = window.MinWidth, minHeight = window.MinHeight;
        MonitorInfo? previous = null; bool fitting = false, closed = false;
        void Fit(Window target, bool reposition)
        {
            if (closed || fitting) return;
            fitting = true;
            try
            {
                var monitor = MonitorService.GetForWindow(target);
                if (monitor == previous && !reposition) return;
                previous = monitor;
                double width = Math.Min(maxWidth, Math.Max(1, monitor.WorkingArea.Width / monitor.ScaleX - 24));
                double height = Math.Min(maxHeight, Math.Max(1, monitor.WorkingArea.Height / monitor.ScaleY - 24));
                window.MinWidth = Math.Min(minWidth, width); window.MinHeight = Math.Min(minHeight, height);
                window.MaxWidth = width; window.MaxHeight = height;
                if (!window.IsLoaded) return;
                window.UpdateLayout();
                var handle = new WindowInteropHelper(window).Handle;
                if (!NativeMethods.GetWindowRect(handle, out var bounds)) return;
                int x = (int)Math.Clamp(bounds.Left, monitor.WorkingArea.Left, Math.Max(monitor.WorkingArea.Left, monitor.WorkingArea.Right - (bounds.Right - bounds.Left)));
                int y = (int)Math.Clamp(bounds.Top, monitor.WorkingArea.Top, Math.Max(monitor.WorkingArea.Top, monitor.WorkingArea.Bottom - (bounds.Bottom - bounds.Top)));
                if (x != bounds.Left || y != bounds.Top)
                    NativeMethods.SetWindowPos(handle, 0, x, y, 0, 0, 0x01 | 0x04 | 0x10 | 0x0200);
            }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
            { System.Diagnostics.Debug.WriteLine("DesktopTools dialog placement: " + ex); }
            finally { fitting = false; }
        }
        void Initialized(object? sender, EventArgs args) => Fit(window.Owner ?? window, false);
        void Loaded(object sender, RoutedEventArgs args) => Fit(window, true);
        void Moved(object? sender, EventArgs args) { if (window.IsLoaded) Fit(window, false); }
        void DpiChanged(object sender, DpiChangedEventArgs args) => window.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, new Action(() => Fit(window, true)));
        void Closed(object? sender, EventArgs args)
        {
            closed = true; window.SourceInitialized -= Initialized; window.Loaded -= Loaded; window.LocationChanged -= Moved; window.DpiChanged -= DpiChanged; window.Closed -= Closed;
        }
        window.SourceInitialized += Initialized; window.Loaded += Loaded; window.LocationChanged += Moved; window.DpiChanged += DpiChanged; window.Closed += Closed;
        return card;
    }

    public static DockPanel Header(Window window, string text, Action closeAction, string closeLabel, double titleSize = 22,
        bool allowMinimize = false, bool allowMaximize = false, string? icon = null, TextBlock? titleBlock = null)
    {
        if (window.AllowsTransparency && !GetHasTopDrag(window))
        {
            window.SetValue(HasTopDragProperty, true);
            window.PreviewMouseLeftButtonDown += (_, e) =>
            {
                if (e.GetPosition(window).Y > 48 || e.LeftButton != MouseButtonState.Pressed) return;
                for (DependencyObject? node = e.OriginalSource as DependencyObject; node != null;
                    node = node is Visual ? VisualTreeHelper.GetParent(node) : LogicalTreeHelper.GetParent(node))
                    if (node is System.Windows.Controls.Primitives.ButtonBase or System.Windows.Controls.Primitives.TextBoxBase or ComboBox or Slider) return;
                e.Handled = true;
                window.DragMove();
            };
        }
        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
        var close = CaptionButton("Close", closeLabel, closeAction);
        close.Margin = new Thickness(0);
        DockPanel.SetDock(close, Dock.Right);
        header.Children.Add(close);
        if (allowMaximize && window.ResizeMode is ResizeMode.CanResize or ResizeMode.CanResizeWithGrip)
        {
            var maximize = CaptionButton("Maximize", L.T("Maximize or restore"), () =>
                window.WindowState = window.WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized);
            void UpdateMaximize(object? sender, EventArgs args) => maximize.Content = Ui.Icon(window.WindowState == WindowState.Maximized ? "Window" : "Maximize", 14);
            window.StateChanged += UpdateMaximize;
            window.Closed += (_, _) => window.StateChanged -= UpdateMaximize;
            UpdateMaximize(window, EventArgs.Empty);
            maximize.Margin = new Thickness(0);
            DockPanel.SetDock(maximize, Dock.Right);
            header.Children.Add(maximize);
        }
        if (allowMinimize && window.ShowInTaskbar && window.ResizeMode != ResizeMode.NoResize)
        {
            var minimize = CaptionButton("Minimize", L.T("Minimize"), () => NativeWindowService.Minimize(window));
            minimize.Margin = new Thickness(0);
            DockPanel.SetDock(minimize, Dock.Right);
            header.Children.Add(minimize);
        }
        var identity = new DockPanel { VerticalAlignment = VerticalAlignment.Center };
        if (icon != null)
        {
            var glyph = Ui.Icon(icon, 16);
            glyph.HorizontalAlignment = HorizontalAlignment.Center;
            glyph.VerticalAlignment = VerticalAlignment.Center;
            glyph.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, "AccentOnSurface");
            var tile = new Border { Width = 30, Height = 30, CornerRadius = new CornerRadius(8), Child = glyph, Margin = new Thickness(0, 0, 10, 0) };
            tile.SetResourceReference(Border.BackgroundProperty, "Selected");
            DockPanel.SetDock(tile, Dock.Left);
            identity.Children.Add(tile);
        }
        var title = titleBlock ?? Ui.Text(text, titleSize, true);
        title.TextTrimming = TextTrimming.CharacterEllipsis;
        identity.Children.Add(title);
        var dragArea = new Border
        {
            Background = Brushes.Transparent, MinHeight = DesignTokens.ControlHeight, Cursor = Cursors.Arrow,
            Child = identity
        };
        dragArea.MouseLeftButtonDown += (_, e) =>
        {
            if (e.LeftButton != MouseButtonState.Pressed) return;
            e.Handled = true;
            if (allowMaximize && e.ClickCount == 2)
            {
                window.WindowState = window.WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
                return;
            }
            if (window.IsVisible && Mouse.LeftButton == MouseButtonState.Pressed) window.DragMove();
        };
        header.Children.Add(dragArea);
        if (window is ToolWorkspaceWindow workspace) workspace.SetWorkspaceHeader(header);
        return header;
    }

    internal static Button CaptionButton(string icon, string label, Action action)
    {
        var button = Ui.IconButton(icon, label, action);
        button.Width = DesignTokens.CaptionButtonWidth;
        button.Height = button.MinHeight = DesignTokens.CaptionButtonHeight;
        button.Padding = new Thickness(9);
        button.Content = Ui.Icon(icon, 14);
        button.VerticalAlignment = VerticalAlignment.Center;
        return button;
    }
    private static readonly DependencyProperty HasTopDragProperty = DependencyProperty.RegisterAttached("HasTopDrag", typeof(bool), typeof(UtilityWindowChrome), new PropertyMetadata(false));
    private static bool GetHasTopDrag(Window window) => (bool)window.GetValue(HasTopDragProperty);
}
