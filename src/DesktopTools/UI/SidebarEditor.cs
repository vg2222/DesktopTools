using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using DesktopTools.Core;
using DesktopTools.Localization;

namespace DesktopTools.UI;

internal sealed class SidebarEditor
{
    internal readonly StackPanel Pinned;
    internal readonly StackPanel Available = new() { Margin = new Thickness(14, 6, 8, 0) };
    private readonly AppController controller;
    private readonly Dictionary<string, (string Label, string Icon)> items;
    private readonly bool setup;
    private readonly IReadOnlyDictionary<string, Button>? navigation;
    private List<string> layout = [];
    private int nextDivider;
    private string? moving;
    private DragCue? cue;
    private const string Format = "DesktopTools.SidebarItem";

    internal SidebarEditor(AppController controller, IEnumerable<(string Id, string Label, string Icon)> entries, bool setup = false,
        StackPanel? liveRail = null, IReadOnlyDictionary<string, Button>? navigation = null)
    {
        this.controller = controller;
        this.setup = setup;
        this.navigation = navigation;
        Pinned = liveRail ?? new StackPanel { Margin = new Thickness(8, 6, 8, 0) };
        items = entries.ToDictionary(t => t.Id, t => (t.Label, t.Icon));
        foreach (var panel in new[] { Pinned, Available })
        {
            if (setup) panel.Margin = new Thickness(0);
            panel.Background = Brushes.Transparent;
            if (panel != liveRail) panel.MinHeight = setup ? 160 : 220;
            panel.AllowDrop = true;
            void Preview(object sender, DragEventArgs e)
            {
                if (!Accept(e)) return;
                cue?.Track(panel, e.GetPosition(panel), panel == Pinned ? InsertionY : null);
                e.Effects = DragDropEffects.Move;
                e.Handled = true;
            }
            panel.PreviewDragEnter += Preview;
            panel.PreviewDragOver += Preview;
            panel.PreviewDragLeave += (_, _) => cue?.Clear();
            panel.PreviewDrop += (_, e) =>
            {
                if (!Accept(e) || moving is not { } id) return;
                cue?.Clear();
                e.Effects = Save(id, panel == Pinned ? Slot(panel, e.GetPosition(panel)) : -1)
                    ? DragDropEffects.Move : DragDropEffects.None;
                e.Handled = true;
            };
        }
        if (liveRail == null) Refresh();
    }

    private bool Accept(DragEventArgs e) => moving != null && (e.AllowedEffects & DragDropEffects.Move) != 0 &&
        Equals(e.Data.GetData(Format, false), moving);

    private double? InsertionY(Point cursor)
    {
        var rows = Pinned.Children.OfType<DockPanel>().ToArray();
        int slot = Slot(Pinned, cursor);
        if (slot < rows.Length) return rows[slot].TranslatePoint(default, Pinned).Y;
        FrameworkElement last = rows.Length > 0 ? rows[^1] : (FrameworkElement)Pinned.Children[^1];
        return last.TranslatePoint(new Point(0, last.ActualHeight), Pinned).Y;
    }

    private static int Slot(StackPanel panel, Point point) => panel.Children.OfType<DockPanel>()
        .Count(row => row.TranslatePoint(new Point(0, row.ActualHeight / 2), panel).Y < point.Y);

    private bool VisibleRow(string id) => items.ContainsKey(id) || SidebarLayout.IsDivider(id);

    private bool Save(string id, int slot)
    {
        var pages = layout.ToList();
        var visible = pages.Where(VisibleRow).ToArray();
        int visibleIndex = Array.IndexOf(visible, id);
        int old = pages.IndexOf(id);
        if (slot >= 0 && (slot == visibleIndex || slot == visibleIndex + 1 && visibleIndex >= 0)) return true;
        if (old >= 0) pages.RemoveAt(old);
        if (slot >= 0)
        {
            int index = slot < visible.Length ? pages.IndexOf(visible[slot]) : pages.Count;
            pages.Insert(index, id);
        }
        if (pages.SequenceEqual(layout)) return true;
        if (!controller.UpdateSettings(s => SidebarLayout.Store(s, pages))) return false;
        layout = pages;
        if (old < 0 && SidebarLayout.IsDivider(id))
        {
            Add(id, true);
            var added = (DockPanel)Pinned.Children[^1];
            added.Children[1].Focus();
            added.BringIntoView();
            return true;
        }
        var source = old < 0 ? Available : Pinned;
        var target = slot < 0 ? Available : Pinned;
        var row = source.Children.OfType<DockPanel>().Single(r => Equals(r.Tag, id));
        var oldPositions = new Dictionary<DockPanel, double>();
        if (Motion.Enabled)
            foreach (var panel in new[] { Pinned, Available })
                foreach (var sibling in panel.Children.OfType<DockPanel>().Where(r => r.IsVisible))
                    oldPositions[sibling] = sibling.TranslatePoint(default, panel).Y;
        source.Children.Remove(row);
        if (slot < 0 && SidebarLayout.IsDivider(id)) return true;
        if (target != source)
        {
            if (navigation != null && source == Pinned) row.Children.Remove(navigation[id]);
            // Only the transferred row changes its action, accessible name and drag handle.
            Add(id, target == Pinned);
            row = (DockPanel)target.Children[^1];
            target.Children.Remove(row);
        }
        var order = target == Pinned ? pages.Where(VisibleRow) : items.Keys.Except(pages);
        int first = target.Children.Count - target.Children.OfType<DockPanel>().Count();
        target.Children.Insert(first + order.TakeWhile(key => key != id).Count(), row);
        if (oldPositions.Count > 0)
        {
            Pinned.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
            {
                if (!Motion.Enabled) return;
                foreach (var (sibling, y) in oldPositions)
                {
                    if (!sibling.IsVisible || sibling.Parent is not StackPanel) continue;
                    double delta = y - VisualTreeHelper.GetOffset(sibling).Y;
                    if (Math.Abs(delta) is > .5 and < 96)
                    {
                        var shift = new TranslateTransform();
                        sibling.RenderTransform = shift;
                        shift.BeginAnimation(TranslateTransform.YProperty, Motion.Tween(delta, 0, Motion.IndicatorDuration));
                    }
                }
            }));
            if (!oldPositions.ContainsKey(row)) Motion.Transition(row);
        }
        return true;
    }

    internal void ReleaseRail()
    {
        foreach (var row in Pinned.Children.OfType<DockPanel>()) row.Children.Clear();
        Pinned.Children.Clear();
        Available.Children.Clear();
    }

    internal void Refresh()
    {
        ReleaseRail();
        if (navigation != null) Pinned.Children.Add(navigation["Home"]);
        else
        {
            AddHeading(Pinned, setup ? "Pinned tools" : "Left sidebar");
            var home = Ui.IconLabel("Home", L.T("Home"), 16, textSize: 13);
            home.Margin = new Thickness(setup ? 28 : 9, 6, 0, 8);
            home.Opacity = .7;
            Pinned.Children.Add(home);
        }
        layout = SidebarLayout.Rows(controller.Settings);
        nextDivider = controller.Settings.SidebarDividers.Length;
        var addDivider = Ui.ActionButton("Plus", L.T("Add divider"), () => Save($"Divider:{nextDivider++}", int.MaxValue));
        addDivider.Tag = "sidebar-add-divider";
        addDivider.HorizontalAlignment = HorizontalAlignment.Left;
        addDivider.Margin = new Thickness(0, 0, 0, 14);
        Available.Children.Add(addDivider);
        AddHeading(Available, setup ? "More tools" : "All tools");
        foreach (string id in layout.Where(VisibleRow)) Add(id, true);
        foreach (string id in items.Keys.Except(layout)) Add(id, false);
    }

    private void AddHeading(StackPanel panel, string label)
    {
        var heading = Ui.Text(L.T(label), setup || panel == Available ? 16 : 14, true);
        if (setup)
        {
            heading.Margin = new Thickness(4, 0, 0, 10);
            AutomationProperties.SetHeadingLevel(heading, AutomationHeadingLevel.Level2);
            var divider = new Border { Height = 1, Margin = new Thickness(0, 0, 0, 5) };
            divider.SetResourceReference(Border.BackgroundProperty, "Divider");
            panel.Children.Add(heading);
            panel.Children.Add(divider);
        }
        else
        {
            if (panel == Pinned) heading.Margin = new Thickness(7, 8, 0, 8);
            panel.Children.Add(heading);
        }
    }

    private void Add(string id, bool pinned)
    {
        var panel = pinned ? Pinned : Available;
        bool divider = SidebarLayout.IsDivider(id);
        bool live = navigation != null && pinned;
        var (label, icon) = divider ? ("Divider", "") : items[id];
        var row = new DockPanel { Margin = live ? default : new Thickness(0, setup ? 2 : 5, 0, 1), Tag = id };
        void Change()
        {
            var rows = panel.Children.OfType<DockPanel>().ToArray();
            int rowIndex = Array.IndexOf(rows, row);
            bool hadFocus = row.IsKeyboardFocusWithin;
            if (!Save(id, pinned ? -1 : int.MaxValue) || !hadFocus) return;
            rows = panel.Children.OfType<DockPanel>().ToArray();
            if (divider && rows.Length == 0) { Available.Children[0].Focus(); return; }
            var focusRow = rows.Length > 0
                ? rows[Math.Min(rowIndex, rows.Length - 1)]
                : (pinned ? Available : Pinned).Children.OfType<DockPanel>().Single(r => Equals(r.Tag, id));
            ((Button)focusRow.Children[0]).Focus();
        }
        string actionLabel = L.T(pinned ? "Remove" : "Pin");
        var action = Ui.Button(actionLabel, Change, setup ? ButtonKind.Secondary : ButtonKind.Ghost);
        Ui.SetGlyph(action, null);
        if (setup)
        {
            action.MinHeight = 30;
            action.MinWidth = 80;
            action.FontSize = 13;
            action.FontWeight = FontWeights.Medium;
            action.SetResourceReference(Control.FontFamilyProperty, "BodyFont");
            action.SetResourceReference(Control.BackgroundProperty, "Selected");
            DesignTokens.SetButtonRadius(action, new CornerRadius(10));
            action.Padding = new Thickness(9, 4, 9, 4);
            action.Margin = new Thickness(6, 0, 0, 0);
            action.VerticalAlignment = VerticalAlignment.Center;
        }
        else
        {
            var trash = new System.Windows.Shapes.Path
            {
                Data = Geometry.Parse("M2,4 H16 M6,4 V2 H12 V4 M4,6 L5,16 H13 L14,6 M7,7 V13 M11,7 V13"),
                StrokeThickness = 1.4, StrokeLineJoin = PenLineJoin.Round, StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round, Width = 18, Height = 18
            };
            trash.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, "Text");
            action.Content = pinned ? trash : Ui.Icon("Plus", 16);
            action.Width = 34;
            action.MinWidth = 0;
            action.Padding = new Thickness(4);
            if (live)
            {
                action.Margin = new Thickness(0, 0, 0, divider ? 0 : 4);
                action.MinHeight = 0;
                action.Height = divider ? 26 : 34;
                action.VerticalAlignment = VerticalAlignment.Center;
            }
        }
        action.Tag = (pinned ? "sidebar-remove-" : "sidebar-add-") + id;
        AutomationProperties.SetName(action, actionLabel + " " + L.T(label));
        DockPanel.SetDock(action, Dock.Right);
        row.Children.Add(action);
        var handle = divider ? Ui.Button(L.T(label), () => { }, ButtonKind.Ghost) : live ? navigation![id] :
            Ui.ActionButton(icon, L.T(label), () => { if (!pinned) Change(); }, ButtonKind.Ghost);
        if (!live || divider)
        {
            handle.MaxWidth = setup ? double.PositiveInfinity : 240;
            handle.HorizontalAlignment = setup || divider ? HorizontalAlignment.Stretch : HorizontalAlignment.Left;
            handle.Cursor = pinned ? Cursors.SizeAll : Cursors.Hand;
            handle.HorizontalContentAlignment = HorizontalAlignment.Left;
            handle.Padding = new Thickness(6, 6, 4, 6);
            handle.Margin = new Thickness(0);
            handle.Tag = "sidebar-item-" + id;
        }
        if (divider)
        {
            var display = new DockPanel();
            display.Children.Add(DragGrip());
            display.Children.Add(DividerLine(live));
            handle.Content = display;
            handle.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            handle.MinHeight = 0;
            handle.Height = 26;
            handle.Padding = new Thickness(8, 0, 8, 0);
            AutomationProperties.SetName(handle, L.T("Divider"));
            Ui.Tip(handle, L.T("Drag to move") + " · Alt+↑ / Alt+↓");
        }
        else if (setup)
        {
            var display = new DockPanel();
            if (pinned)
            {
                var grip = DragGrip();
                DockPanel.SetDock(grip, Dock.Left);
                display.Children.Add(grip);
                string hint = L.T("Drag to move") + " · Alt+↑ / Alt+↓";
                Ui.Tip(handle, hint);
                AutomationProperties.SetHelpText(handle, hint);
            }
            var symbol = Ui.Icon(icon, 16);
            symbol.Margin = new Thickness(0, 0, 8, 0);
            DockPanel.SetDock(symbol, Dock.Left);
            display.Children.Add(symbol);
            display.Children.Add(Ui.Text(L.T(label), 13, true));
            handle.Content = display;
            handle.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            KeyboardNavigation.SetTabIndex(handle, 0);
            KeyboardNavigation.SetTabIndex(action, 1);
            KeyboardNavigation.SetTabNavigation(row, KeyboardNavigationMode.Local);
        }
        row.PreviewKeyDown += (_, e) =>
        {
            if (!pinned || e.KeyboardDevice.Modifiers != ModifierKeys.Alt || e.Key != Key.System ||
                e.SystemKey is not (Key.Up or Key.Down)) return;
            var visible = layout.Where(VisibleRow).ToArray();
            int index = Array.IndexOf(visible, id);
            int destination = index + (e.SystemKey == Key.Up ? -1 : 1);
            e.Handled = true;
            if (destination < 0 || destination >= visible.Length) return;
            Save(id, destination < index ? destination : destination + 1);
            var focus = Pinned.Children.OfType<DockPanel>().Single(r => Equals(r.Tag, id)).Children[1];
            focus.Focus();
            if (focus is FrameworkElement element) element.BringIntoView();
        };
        Point? start = null;
        row.PreviewMouseLeftButtonDown += (_, e) => start = handle.IsMouseOver ? e.GetPosition(handle) : null;
        row.PreviewMouseLeftButtonUp += (_, _) => start = null;
        row.PreviewMouseMove += (_, e) =>
        {
            if (start is not { } origin || e.LeftButton != MouseButtonState.Pressed) return;
            Vector delta = e.GetPosition(handle) - origin;
            if (Math.Abs(delta.X) < SystemParameters.MinimumHorizontalDragDistance &&
                Math.Abs(delta.Y) < SystemParameters.MinimumVerticalDragDistance) return;
            start = null;
            e.Handled = true;
            handle.ReleaseMouseCapture();
            moving = id;
            cue = new DragCue(handle);
            try { DragDrop.DoDragDrop(handle, new DataObject(Format, id), DragDropEffects.Move); }
            finally { cue.Dispose(); cue = null; moving = null; }
        };
        row.Children.Add(handle);
        panel.Children.Add(row);
    }

    internal static Border DividerLine(bool live)
    {
        var line = new Border { Height = 1, VerticalAlignment = VerticalAlignment.Center };
        line.SetResourceReference(Border.BackgroundProperty, live ? "DeskRule" : "Divider");
        return line;
    }

    private static FrameworkElement DragGrip()
    {
        var dots = new GeometryGroup();
        foreach (int x in new[] { 1, 5 })
            foreach (int y in new[] { 1, 5, 9 })
                dots.Children.Add(new EllipseGeometry(new Point(x, y), 1, 1));
        dots.Freeze();
        var grip = new System.Windows.Shapes.Path
        {
            Data = dots, Width = 6, Height = 10, VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 10, 0), IsHitTestVisible = false
        };
        grip.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, "Muted");
        return grip;
    }
}

internal sealed class DragCue : Adorner, IDisposable
{
    private readonly AdornerLayer? layer;
    private readonly VisualBrush preview;
    private readonly DispatcherTimer edgeScroll;
    private FrameworkElement? target;
    private ScrollViewer? scroll;
    private Point viewportCursor;
    private Func<Point, double?>? insertionY;
    private Rect ghost;
    private Rect marker;

    internal DragCue(FrameworkElement source) : base((UIElement)Window.GetWindow(source).Content)
    {
        IsHitTestVisible = false;
        preview = new VisualBrush(source);
        edgeScroll = new DispatcherTimer(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(45) };
        edgeScroll.Tick += ScrollEdge;
        layer = AdornerLayer.GetAdornerLayer(AdornedElement);
        layer?.Add(this);
        Motion.Transition(this);
    }

    internal void Move(FrameworkElement panel, Point cursor, double? line)
    {
        var point = panel.TranslatePoint(cursor, AdornedElement);
        var source = (FrameworkElement)preview.Visual;
        ghost = new Rect(point.X + 10, point.Y + 10, source.ActualWidth, source.ActualHeight);
        marker = line is double y ? new Rect(panel.TranslatePoint(new Point(0, y), AdornedElement), new Size(panel.ActualWidth, 3)) : Rect.Empty;
        if (scroll != null && !marker.IsEmpty)
            marker.Intersect(new Rect(scroll.TranslatePoint(default, AdornedElement), scroll.RenderSize));
        InvalidateVisual();
    }

    internal void Track(FrameworkElement panel, Point cursor, Func<Point, double?>? line)
    {
        target = panel;
        insertionY = line;
        scroll = FindScroll(panel);
        if (scroll != null)
        {
            viewportCursor = panel.TranslatePoint(cursor, scroll);
            if (EdgeDirection(scroll) != 0) edgeScroll.Start();
            else edgeScroll.Stop();
        }
        Move(panel, cursor, line?.Invoke(cursor));
    }

    private static ScrollViewer? FindScroll(DependencyObject? element)
    {
        while (element != null && element is not ScrollViewer) element = VisualTreeHelper.GetParent(element);
        return element as ScrollViewer;
    }

    private int EdgeDirection(ScrollViewer viewer)
    {
        if (viewportCursor.Y < 28 && viewer.VerticalOffset > 0) return -1;
        if (viewportCursor.Y > viewer.ActualHeight - 28 && viewer.VerticalOffset < viewer.ScrollableHeight) return 1;
        return 0;
    }

    private void ScrollEdge(object? sender, EventArgs e)
    {
        if (target is not { IsLoaded: true } panel || scroll is not { } viewer)
        {
            edgeScroll.Stop();
            return;
        }
        int direction = EdgeDirection(viewer);
        if (direction == 0)
        {
            edgeScroll.Stop();
            return;
        }
        if (direction < 0) viewer.LineUp();
        else viewer.LineDown();
        viewer.UpdateLayout();
        Point cursor = viewer.TranslatePoint(viewportCursor, panel);
        Move(panel, cursor, insertionY?.Invoke(cursor));
    }

    internal void Clear()
    {
        edgeScroll.Stop();
        target = null;
        scroll = null;
        insertionY = null;
        ghost = marker = Rect.Empty;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (ghost.IsEmpty || ghost.Width <= 0) return;
        var host = (FrameworkElement)AdornedElement;
        var accent = (Brush)host.FindResource("AccentOnSurface");
        if (!marker.IsEmpty) dc.DrawRoundedRectangle(accent, null, marker, 1.5, 1.5);
        dc.DrawRoundedRectangle((Brush)host.FindResource("Selected"), null, ghost, 11, 11);
        dc.DrawRoundedRectangle(preview, null, ghost, 11, 11);
    }

    public void Dispose()
    {
        Clear();
        layer?.Remove(this);
    }
}
