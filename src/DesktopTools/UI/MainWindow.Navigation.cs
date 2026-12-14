using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using DesktopTools.Core;
using DesktopTools.Localization;

namespace DesktopTools.UI;

internal sealed partial class MainWindow
{
    private readonly StackPanel railFooter = new() { Margin = new Thickness(10, 4, 10, 12) };
    private readonly ScrollViewer railScroll = new();
    private readonly List<(string Route, string Title)> recentWorkspaces = [];
    private (string Format, string Route, Button Source)? activeRailDrag;
    private DragCue? railCue;
    private SidebarEditor? railEditor;

    private void BuildRailLayout()
    {
        var host = new DockPanel();
        DockPanel.SetDock(railFooter, Dock.Bottom);
        host.Children.Add(railFooter);
        railScroll.Content = deskNavStrip;
        railEditor = new SidebarEditor(controller, DeskTabs.Skip(1).Select(t => (t.Page, t.Label, t.Icon)),
            liveRail: deskNavStrip, navigation: navigation);
        SmoothScroll.Enable(railScroll);
        host.Children.Add(railScroll);
        deskRail.Child = host;
        var edit = new MenuItem { Header = L.T("Edit") + " · " + L.T("Left sidebar"), Icon = Ui.Icon("Pen", 16) };
        edit.Click += (_, _) => NavigateFromDesk("SidebarEditor");
        deskRail.ContextMenu = new ContextMenu { Items = { edit } };
        ArrangeRail();
        RefreshRecentTools();
    }

    private void ArrangeRail()
    {
        deskNavStrip.Children.Clear();
        deskNavRules.Clear();
        deskNavStrip.Children.Add(navigation["Home"]);
        if (DeskNavigationAtTop)
        {
            foreach (var tab in DeskTabs.Skip(1).Take(5))
            {
                if (tab.StartsGroup) AddRule();
                deskNavStrip.Children.Add(navigation[tab.Page]);
            }
            return;
        }
        foreach (var id in SidebarLayout.Rows(controller.Settings))
        {
            if (SidebarLayout.IsDivider(id)) AddRule();
            else if (navigation.TryGetValue(id, out var item)) deskNavStrip.Children.Add(item);
        }

        void AddRule()
        {
            var rule = SidebarEditor.DividerLine(true);
            rule.Margin = new Thickness(9, 5, 9, 9);
            rule.Tag = "nav-divider";
            deskNavRules.Add(rule);
            deskNavStrip.Children.Add(rule);
        }
    }

    private void FitRailLayout(bool top, bool compact)
    {
        if (top != (deskNavStrip.Orientation == Orientation.Horizontal)) ArrangeRail();
        railScroll.VerticalScrollBarVisibility = top ? ScrollBarVisibility.Disabled : ScrollBarVisibility.Auto;
        railScroll.HorizontalScrollBarVisibility = top ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled;
        railFooter.Visibility = top ? Visibility.Collapsed : Visibility.Visible;
        foreach (FrameworkElement child in railFooter.Children)
        {
            if (child is Button { Content: DockPanel row } b)
            {
                row.Children[^1].Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
                b.Padding = new Thickness(compact ? 6 : 12, 8, 6, 8);
            }
            else child.Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
        }
    }

    private void RefreshRecentTools()
    {
        var recent = recentWorkspaces.Where(item => deskTools.TryGetValue(item.Route, out var tool) && tool.IsHosted).Take(controller.Settings.ShowRecentTools ? 3 : 0).ToArray();
        var existing = railFooter.Children.OfType<Button>().ToDictionary(b => (string)b.Tag);
        bool animate = Motion.Enabled && railFooter.IsVisible;
        var heading = railFooter.Children.OfType<TextBlock>().FirstOrDefault();
        if (recent.Length > 0 && heading == null)
        {
            var title = DeskText(L.T("Recent tools"), 12, bold: true, muted: true);
            title.Margin = new Thickness(12, 8, 0, 6);
            railFooter.Children.Insert(0, title);
            if (animate) Motion.Reveal(title);
        }
        else if (recent.Length == 0 && heading != null) railFooter.Children.Remove(heading);
        int slot = 1;
        foreach (var (route, title) in recent)
        {
            if (existing.Remove("recent-" + route, out var retained))
            {
                if (!retained.IsHitTestVisible)
                {
                    retained.BeginAnimation(OpacityProperty, null);
                    retained.Opacity = 1;
                    retained.IsHitTestVisible = retained.Focusable = true;
                    if (animate) Motion.Reveal(retained);
                }
                if (railFooter.Children.IndexOf(retained) != slot)
                {
                    railFooter.Children.Remove(retained);
                    railFooter.Children.Insert(slot, retained);
                }
                slot++;
                continue;
            }
            string icon = route[10..] switch
            {
                "Images" or "Screenshot" or "StepGuide" => "Image", "Video" => "Video", "QR" => "QR",
                "Notes" => "Notes", "Files" => "Folder", "Audio" => "Audio", "Recorder" => "Record", _ => "Text"
            };
            var button = DeskAction(title, () =>
            {
                recentWorkspaces.RemoveAll(item => item.Route == route);
                recentWorkspaces.Insert(0, (route, title));
                RefreshRecentTools();
                NavigateFromDesk(route);
            }, icon);
            button.Tag = "recent-" + route;
            string? destination = route switch { "Workspace:Images" => "images", "Workspace:Video" => "video", "Workspace:StepGuide" => "guide", _ => null };
            if (destination != null) AttachToolDrop(button, DashboardTools().Single(tool => tool.Id == destination));
            button.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            railFooter.Children.Insert(slot++, button);
            if (animate) Motion.Reveal(button);
        }
        foreach (var leaving in existing.Values)
        {
            if (!animate) { railFooter.Children.Remove(leaving); continue; }
            if (!leaving.IsHitTestVisible) continue;
            leaving.IsHitTestVisible = leaving.Focusable = false;
            var exit = Motion.Tween(leaving.Opacity, 0, Motion.HoverDuration);
            exit.Completed += (_, _) =>
            {
                if (!leaving.IsHitTestVisible) railFooter.Children.Remove(leaving);
            };
            leaving.Opacity = 0;
            leaving.BeginAnimation(OpacityProperty, exit);
        }
        FitDeskRail(force: true);
    }

    private void OpenNavigationEditor()
    {
        var editor = railEditor!;
        editor.Refresh();
        var heading = new DockPanel();
        var done = Ui.ActionButton("Check", L.T("Done"), () =>
        {
            Change(s => s.NavigationLayout = "Left sidebar");
            NavigateFromDesk("Home");
        }, ButtonKind.Primary);
        done.Tag = "sidebar-done";
        done.VerticalAlignment = VerticalAlignment.Center;
        done.MinHeight = 36;
        DockPanel.SetDock(done, Dock.Right);
        heading.Children.Add(done);
        var title = new StackPanel();
        title.Children.Add(Ui.Text(L.T("Left sidebar"), 30, true));
        title.Children.Add(Ui.Text(L.T("Drag to move") + " · Alt+↑ / Alt+↓", 13, muted: true));
        heading.Children.Add(title);
        heading.Margin = new Thickness(0, 0, 0, 14);
        page.Children.Add(heading);
        page.Children.Add(editor.Available);
    }

    private void EnableFavoriteDrag(Button button, string route)
    {
        const string format = "DesktopTools.FavoriteTool";
        string[] Pages() => controller.Settings.HomeFavorites.Where(id => id is not ("capture" or "record") &&
            DashboardTools().Any(tool => tool.Id == id)).ToArray();
        Point? start = null;
        button.PreviewMouseLeftButtonDown += (_, e) => start = e.GetPosition(this);
        button.PreviewMouseLeftButtonUp += (_, _) => start = null;
        button.PreviewMouseMove += (_, e) =>
        {
            if (start is not Point p || e.LeftButton != MouseButtonState.Pressed) return;
            var delta = e.GetPosition(this) - p;
            if (Math.Abs(delta.Y) < SystemParameters.MinimumVerticalDragDistance &&
                Math.Abs(delta.X) < SystemParameters.MinimumHorizontalDragDistance) return;
            start = null;
            e.Handled = true;
            button.ReleaseMouseCapture();
            activeRailDrag = (format, route, button);
            railCue = new DragCue(button);
            try { DragDrop.DoDragDrop(button, new DataObject(format, route), DragDropEffects.Move); }
            finally { railCue.Dispose(); railCue = null; activeRailDrag = null; }
        };
        button.AllowDrop = true;
        bool Accept(DragEventArgs e) => activeRailDrag is { } drag && drag.Format == format &&
            (e.AllowedEffects & DragDropEffects.Move) != 0 && Equals(e.Data.GetData(format, false), drag.Route);
        void Preview(object sender, DragEventArgs e)
        {
            if (e.Handled || !Accept(e) || activeRailDrag is not { } drag) return;
            var pages = Pages();
            int from = Array.IndexOf(pages, drag.Route);
            int to = Array.IndexOf(pages, route);
            railCue?.Move(button, e.GetPosition(button), from == to ? null : from < to ? button.ActualHeight : 0);
            e.Effects = DragDropEffects.Move;
            e.Handled = true;
        }
        button.PreviewDragEnter += Preview;
        button.PreviewDragOver += Preview;
        button.PreviewDragLeave += (_, _) => railCue?.Clear();
        button.PreviewDrop += (_, e) =>
        {
            if (!Accept(e) || activeRailDrag is not { } drag) return;
            railCue?.Clear();
            e.Effects = Move(drag.Route, Array.IndexOf(Pages(), route)) ? DragDropEffects.Move : DragDropEffects.None;
            e.Handled = true;
        };
        button.PreviewKeyDown += (_, e) =>
        {
            if (e.KeyboardDevice.Modifiers != ModifierKeys.Alt || e.Key != Key.System ||
                e.SystemKey is not (Key.Up or Key.Down)) return;
            Move(route, Array.IndexOf(Pages(), route) + (e.SystemKey == Key.Up ? -1 : 1));
            button.Focus();
            e.Handled = true;
        };
        bool Move(string source, int index)
        {
            var visible = Pages();
            int previousIndex = Array.IndexOf(visible, source);
            if (index < 0 || index >= visible.Length || previousIndex < 0) return false;
            if (index == previousIndex) return true;
            var pages = visible.ToList();
            pages.RemoveAt(previousIndex);
            pages.Insert(index, source);
            int position = 0;
            string[] Reorder(string[] stored) => stored.Select(id => visible.Contains(id) ? pages[position++] : id).ToArray();
            if (!controller.UpdateSettings(s => s.HomeFavorites = Reorder(s.HomeFavorites))) return false;
            var moved = activeRailDrag?.Source ?? button;
            if (button.Parent is Panel panel && moved.Parent == panel)
            {
                panel.Children.Remove(moved);
                panel.Children.Insert(Math.Min(index, panel.Children.Count), moved);
            }
            return true;
        }
    }
}
