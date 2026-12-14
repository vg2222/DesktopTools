using DesktopTools.Localization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Input;
using System.Windows.Media;
using DesktopTools.Native;
using DesktopTools.Core;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace DesktopTools.UI;

public enum NotificationKind { Info, Warning, Error, Security }

/// <summary>A transient app notification with no system chrome or activation on display.</summary>
public sealed class NotificationWindow : Window
{
    public NotificationKind Kind { get; private set; }
    private readonly string noticeStyle;
    private string? newsTitle;
    private readonly string? updateVersion;
    private readonly BitmapSource? noticeImage;
    private readonly ContextMenu? overflow;
    private (string Label, Action Run)[]? noticeActions;
    private readonly Action<TimeSpan> resetDismissal;
    private bool placementQueued;
    private double? previousProgress;
    private bool hasPlaced;
    private Rect placedBounds;
    private EventHandler? repositionHandler;
    private Rect glideTarget;
    public bool HoldOpen { get; set; }
    internal Action? ClickAction { get; set; }
    internal double AutoDismissSeconds { get; private set; }
    public NotificationWindow(string message, NotificationKind kind, Window? owner = null, string style = "Capsule",
        BitmapSource? image = null, (string Label, Action Run)[]? actions = null, double seconds = 6, string? updateVersion = null, ContextMenu? overflow = null, string? newsTitle = null, Action<TextBlock?, TextBlock, Panel>? presentNews = null)
    {
        Kind = kind;
        originalMessage = message;
        this.updateVersion = updateVersion;
        this.newsTitle = newsTitle;
        noticeStyle = style; noticeImage = image; noticeActions = actions;
        Width = PreferredWidth;
        SizeToContent = SizeToContent.Height;
        FontFamily = NotificationSurface.NoticeFont;
        Tag = "Notifications";
        WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true; Background = Brushes.Transparent; Topmost = true;
        ShowActivated = false; ShowInTaskbar = false; Focusable = false;

        this.overflow = overflow;
        if (overflow != null)
        {
            overflow.Opened += (_, _) => Motion.PopupEntrance(overflow.Template?.FindName("MenuSurface", overflow) as FrameworkElement);
            Closed += (_, _) => overflow.IsOpen = false;
        }
        Content = NotificationSurface.Create(message, kind, style, Close, image, actions, updateVersion: updateVersion, overflow: overflow, newsTitle: newsTitle, floating: true, presentNews: presentNews);
        NoticeInteraction.Attach((Border)Content, Close, ActivateBody);
        if (overflow != null)
            PreviewMouseRightButtonUp += (_, e) =>
            {
                overflow.PlacementTarget = (Border)Content;
                overflow.Placement = PlacementMode.MousePoint;
                overflow.IsOpen = true;
                e.Handled = true;
            };
        Describe(message);
        SourceInitialized += (_, _) =>
        {
            var handle = new WindowInteropHelper(this).Handle;
            long style = NativeMethods.GetWindowLongPtr(handle, -20).ToInt64();
            NativeMethods.SetWindowLongPtr(handle, -20, new nint(style | 0x08000000 | 0x80));
            NativeWindowService.TryExcludeFromCapture(this, true, out _);
        };
        Loaded += (_, _) => PositionAll();
        Closed += (_, _) => { StopReposition(); PositionAll(); };
        SizeChanged += (_, _) => { if (IsLoaded && IsVisible) QueuePositionAll(); };
        DpiChanged += (_, _) => Dispatcher.BeginInvoke(new Action(PositionAll));
        AutoDismissSeconds = double.IsFinite(seconds) ? Math.Clamp(seconds, 3, 30) : 6;
        resetDismissal = Motion.AutoDismiss(this, TimeSpan.FromSeconds(AutoDismissSeconds), () => HoldOpen || overflow?.IsOpen == true || IsMouseCaptureWithin,
            hoverSource: IsCursorWithinWindow);
    }

    private readonly string originalMessage;
    private int repetitions = 1;
    internal bool TryRepeat(string message, NotificationKind kind, double seconds)
    {
        if (!IsVisible || Kind != kind || originalMessage != message || noticeActions != null || ClickAction != null ||
            DesktopTools.Presentation.WindowDismissal.IsDismissing(this)) return false;
        UpdateMessage(message + "  ×" + ++repetitions, seconds: seconds);
        return true;
    }

    internal void ActivateBody() => ClickAction?.Invoke();

    // Keep the update flow at a stable width from offer through progress.
    // PositionAll caps the result to the current monitor's working area.
    private double PreferredWidth
    {
        get
        {
            if (newsTitle != null || updateVersion != null || Kind == NotificationKind.Security)
                return NotificationSurface.NewsWidth;
            if (noticeImage != null) return NotificationSurface.ActionWidth;
            if (Kind is NotificationKind.Warning or NotificationKind.Error) return NotificationSurface.AlertWidth;
            return noticeActions is { Length: > 0 } ? NotificationSurface.ActionWidth : NotificationSurface.MessageWidth;
        }
    }

    private void Describe(string message)
    {
        string label = L.T(NotificationSurface.Severity(Kind).Label);
        Title = "DesktopTools — " + label;
        AutomationProperties.SetName(this, label + ": " + (newsTitle == null ? "" : newsTitle + ". ") + message);
    }

    private bool IsCursorWithinWindow()
    {
        if (!IsVisible || !IsLoaded) return false;
        nint handle = new WindowInteropHelper(this).Handle;
        return handle != 0 && NativeMethods.GetCursorPos(out var cursor) && NativeMethods.GetWindowRect(handle, out var bounds) &&
            cursor.X >= bounds.Left && cursor.X < bounds.Right && cursor.Y >= bounds.Top && cursor.Y < bounds.Bottom;
    }

    public void UpdateMessage(string message, double? progress = null, NotificationKind? kind = null, double? seconds = null, (string Label, Action Run)[]? actions = null, string? newsTitle = null, Action<TextBlock?, TextBlock, Panel>? presentNews = null)
    {
        bool kindChanged = kind.HasValue && kind != Kind;
        if (kind.HasValue) Kind = kind.Value;
        this.newsTitle = newsTitle;
        if (actions != null) noticeActions = actions;
        Width = progress.HasValue ? NotificationSurface.NewsWidth : PreferredWidth;
        // Keep the entrance clock on the same border. Size the HWND to the new
        // content immediately, so its actions fit even on the first frame.
        var surface = NotificationSurface.Create(message, Kind, noticeStyle, Close, noticeImage, noticeActions,
            progress, previousProgress, updateVersion, existing: (Border)Content, overflow: overflow, newsTitle: newsTitle, floating: true, presentNews: presentNews);
        previousProgress = progress;
        if (kindChanged && IsVisible && surface.Child is FrameworkElement body) Motion.Transition(body);
        Describe(message);
        if (seconds.HasValue && double.IsFinite(seconds.Value))
        {
            AutoDismissSeconds = Math.Clamp(seconds.Value, 3, 120);
            resetDismissal(TimeSpan.FromSeconds(AutoDismissSeconds));
        }
    }

    private void QueuePositionAll()
    {
        if (placementQueued) return;
        placementQueued = true;
        Dispatcher.BeginInvoke(new Action(() =>
        {
            placementQueued = false;
            if (IsVisible) PositionAll();
        }), DispatcherPriority.Render);
    }

    private static void PositionAll()
    {
        var monitor = MonitorService.GetCurrent(primary: true);
        double gap = 10 * monitor.ScaleX;
        var notices = Application.Current.Windows.OfType<NotificationWindow>().Where(w => w.IsVisible && w.IsLoaded).ToArray();
        var placed = new List<Rect>();
        foreach (var notice in notices)
        {
            double maxWidth = Math.Max(1, monitor.WorkingArea.Width / monitor.ScaleX - 24);
            if (notice.MaxWidth != maxWidth)
            {
                notice.MaxWidth = maxWidth;
                notice.UpdateLayout();
            }
            var bounds = NoticePlacement.Calculate(monitor.WorkingArea, new Size(notice.ActualWidth, notice.ActualHeight), monitor.ScaleX, monitor.ScaleY);
            var xCandidates = new HashSet<double> { bounds.X, monitor.WorkingArea.Left, monitor.WorkingArea.Right - bounds.Width };
            foreach (var occupied in placed)
            {
                xCandidates.Add(occupied.Right + gap);
                xCandidates.Add(occupied.Left - bounds.Width - gap);
            }
            Rect? available = null;
            foreach (double x in xCandidates.Where(x => x >= monitor.WorkingArea.Left && x + bounds.Width <= monitor.WorkingArea.Right)
                .OrderBy(x => Math.Abs(x + bounds.Width / 2 - (monitor.WorkingArea.Left + monitor.WorkingArea.Width / 2))))
            {
                var candidate = new Rect(x, bounds.Y, bounds.Width, bounds.Height);
                while (true)
                {
                    var collisions = placed.Where(candidate.IntersectsWith).ToArray();
                    if (collisions.Length == 0) { available = candidate; break; }
                    candidate.Y = collisions.Max(rect => rect.Bottom) + gap;
                    if (candidate.Bottom > monitor.WorkingArea.Bottom) break;
                }
                if (available.HasValue) break;
            }
            if (!available.HasValue)
            {
                // A full monitor cannot show another notice without overlap. Prefer the newer message.
                notices.FirstOrDefault(window => window != notice && window.IsVisible)?.Close();
                return;
            }
            var target = available.Value; placed.Add(target);
            notice.MoveToBounds(target);
        }
    }

    private void StopReposition()
    {
        if (repositionHandler == null) return;
        CompositionTarget.Rendering -= repositionHandler;
        repositionHandler = null;
    }

    private void MoveToBounds(Rect target)
    {
        nint handle = new WindowInteropHelper(this).Handle;
        if (handle == 0) return;
        if (repositionHandler != null && target == glideTarget && Motion.Enabled && Motion.AllowTransform) return;
        bool shouldGlide = hasPlaced && Motion.Enabled && Motion.AllowTransform && IsVisible
            && !DesktopTools.Presentation.WindowDismissal.IsDismissing(this)
            && Math.Abs(placedBounds.Width - target.Width) < 2
            && Math.Abs(placedBounds.Height - target.Height) < 2
            && (Math.Abs(placedBounds.X - target.X) > 1 || Math.Abs(placedBounds.Y - target.Y) > 1);
        if (!shouldGlide)
        {
            StopReposition();
            hasPlaced = true;
            placedBounds = target;
            NativeMethods.SetWindowPos(handle, new nint(-1), (int)target.X, (int)target.Y,
                (int)target.Width, (int)target.Height, 0x10 | 0x0200);
            return;
        }
        StopReposition();
        Rect from = placedBounds;
        glideTarget = target;
        var sw = System.Diagnostics.Stopwatch.StartNew();
        double totalMs = Motion.ScaleDuration(TimeSpan.FromMilliseconds(180)).TotalMilliseconds;
        var ease = Motion.ActiveOut;
        repositionHandler = (_, _) =>
        {
            if (!IsVisible) { StopReposition(); return; }
            double t = Motion.Enabled && Motion.AllowTransform ? Math.Clamp(sw.Elapsed.TotalMilliseconds / totalMs, 0, 1) : 1;
            double p = ease.Ease(t);
            double x = from.X + (target.X - from.X) * p;
            double y = from.Y + (target.Y - from.Y) * p;
            placedBounds = new Rect(x, y, target.Width, target.Height);
            NativeMethods.SetWindowPos(handle, new nint(-1), (int)Math.Round(x), (int)Math.Round(y),
                (int)target.Width, (int)target.Height, 0x10 | 0x0200);
            if (t >= 1) StopReposition();
        };
        CompositionTarget.Rendering += repositionHandler;
    }
}
