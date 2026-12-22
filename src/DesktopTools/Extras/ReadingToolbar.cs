using DesktopTools.Localization;
using DesktopTools.UI;
using DesktopTools.Native;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Shell;

namespace DesktopTools.Extras;

/// <summary>Magnification and reading mode shared by the standalone and hosted text tools.</summary>
internal sealed class ReadingToolbar : StackPanel
{
    private readonly Button reset, smaller, larger, expand;
    private readonly Action<int> zoom;
    private Window? owner;
    private WindowState previous;
    private NativeMethods.Rect restoreBounds;
    private WindowChrome? chrome;
    private ResizeMode resize;
    public event Action<bool>? FocusChanged;
    public bool Expanded => owner != null;

    public ReadingToolbar(Action<int> zoom, bool allowExpand = true)
    {
        this.zoom = zoom;
        Orientation = Orientation.Horizontal;
        VerticalAlignment = VerticalAlignment.Center;
        Button Command(string text, string hint, int step, string shortcut)
        {
            var button = Ui.Button(text, () => zoom(step), ButtonKind.Ghost);
            button.Padding = new Thickness(5, 0, 5, 0);
            button.MinWidth = step == 0 ? 56 : 32;
            button.Margin = new Thickness(0);
            button.FontSize = step == 0 ? 13 : 18;
            button.Tag = "reading-zoom-" + step;
            AutomationProperties.SetName(button, hint);
            AutomationProperties.SetAcceleratorKey(button, shortcut);
            Ui.Tip(button, hint + " (" + shortcut + ")");
            Children.Add(button);
            return button;
        }
        smaller = Command("−", L.T("Zoom out"), -1, "Ctrl+−");
        reset = Command("100%", L.T("Reset zoom"), 0, "Ctrl+0");
        larger = Command("+", L.T("Zoom in"), 1, "Ctrl++");
        expand = Ui.IconButton("Maximize", L.T("Maximize or restore") + " (F11)", Toggle);
        expand.Margin = new Thickness(6, 0, 0, 0);
        expand.Tag = "reading-expand";
        AutomationProperties.SetAcceleratorKey(expand, "F11");
        if (allowExpand) Children.Add(expand);
        Unloaded += (_, _) => Restore();
    }

    public void ShowScale(double scale, double min, double max)
    {
        reset.Content = $"{Math.Round(scale * 100)}%";
        smaller.IsEnabled = scale > min;
        larger.IsEnabled = scale < max;
    }

    public void Toggle()
    {
        if (Expanded) { Restore(); return; }
        if (Window.GetWindow(this) is not { IsVisible: true } window) return;
        var handle = new WindowInteropHelper(window).Handle;
        var bounds = MonitorService.GetForWindow(window).Bounds;
        previous = window.WindowState;
        // Save physical restore coordinates after leaving maximized state. The restored
        // window may have a different size and DPI from its maximized frame.
        window.WindowState = WindowState.Normal;
        if (!NativeMethods.GetWindowRect(handle, out restoreBounds)) { window.WindowState = previous; return; }
        resize = window.ResizeMode;
        chrome = WindowChrome.GetWindowChrome(window);
        owner = window;
        window.ResizeMode = ResizeMode.NoResize;
        WindowChrome.SetWindowChrome(window, new WindowChrome
        {
            CaptionHeight = 0, ResizeBorderThickness = new Thickness(0),
            GlassFrameThickness = new Thickness(0), CornerRadius = new CornerRadius(0), UseAeroCaptionButtons = false
        });
        // Do not make the reader topmost. Alt+Tab must continue to work normally.
        if (!NativeMethods.SetWindowPos(handle, IntPtr.Zero, (int)bounds.Left, (int)bounds.Top,
                (int)bounds.Width, (int)bounds.Height, 0x0010 | 0x0004))
        {
            Restore();
            return;
        }
        if (window is MainWindow main) main.SetReadingMode(Restore);
        expand.Content = Ui.Icon("Window");
        FocusChanged?.Invoke(true);
    }

    private void Restore()
    {
        if (owner is not { } window) return;
        owner = null;
        if (window is MainWindow main) main.SetReadingMode(null);
        var handle = new WindowInteropHelper(window).Handle;
        if (window.IsLoaded && handle != IntPtr.Zero)
        {
            window.ResizeMode = resize;
            WindowChrome.SetWindowChrome(window, chrome);
            NativeMethods.SetWindowPos(handle, IntPtr.Zero, restoreBounds.Left, restoreBounds.Top,
                restoreBounds.Right - restoreBounds.Left, restoreBounds.Bottom - restoreBounds.Top, 0x0010 | 0x0004);
            window.WindowState = previous;
        }
        chrome = null;
        expand.Content = Ui.Icon("Maximize");
        FocusChanged?.Invoke(false);
    }

    public bool Handle(KeyEventArgs e)
    {
        if (Keyboard.Modifiers == ModifierKeys.None && Children.Contains(expand) &&
            (e.Key == Key.F11 || (e.Key == Key.Escape && Expanded)))
        {
            if (!e.IsRepeat) Toggle();
            return e.Handled = true;
        }
        if (Keyboard.Modifiers != ModifierKeys.Control) return false;
        switch (e.Key)
        {
            case Key.OemPlus: case Key.Add: zoom(1); break;
            case Key.OemMinus: case Key.Subtract: zoom(-1); break;
            case Key.D0: case Key.NumPad0: zoom(0); break;
            default: return false;
        }
        return e.Handled = true;
    }
}
