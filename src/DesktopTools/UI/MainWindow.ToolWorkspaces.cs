using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;

namespace DesktopTools.UI;

internal sealed partial class MainWindow
{
    private readonly Grid deskToolHost = new() { Visibility = Visibility.Collapsed };
    private readonly Dictionary<string, Grid> deskWorkspaces = [];
    private readonly Dictionary<string, ToolWorkspaceWindow> deskTools = [];
    private Action? exitReadingMode;
    private FrameworkElement? readingHeader;
    private Grid? readingPanel;

    // Keep the content attached so a running OCR job, its selection and focus survive expansion.
    internal void SetReadingMode(Action? exit)
    {
        if (readingPanel != null) readingPanel.Children[0].Visibility = Visibility.Visible;
        readingPanel = exit == null ? null : deskWorkspaces.GetValueOrDefault(currentPage);
        exitReadingMode = exit;
        deskRail.Visibility = exit == null ? Visibility.Visible : Visibility.Collapsed;
        if (readingHeader != null) readingHeader.Visibility = deskRail.Visibility;
        if (deskShellRoot != null) deskShellRoot.RowDefinitions[0].Height = new GridLength(exit == null ? DeskHeaderHeight : 0);
        if (readingPanel != null) readingPanel.Children[0].Visibility = Visibility.Collapsed;
    }

    private bool IsToolWorkspace => deskWorkspaces.ContainsKey(currentPage);
    internal ToolWorkspaceWindow? ActiveToolWorkspace => deskTools.GetValueOrDefault(currentPage);
    private static string WorkspaceRoute(string key) => "Workspace:" + key;

    internal void ShowToolWorkspace(string key, string title, ToolWorkspaceWindow tool)
    {
        string route = WorkspaceRoute(key);
        if (!deskWorkspaces.TryGetValue(route, out var panel))
        {
            panel = new Grid { Visibility = Visibility.Collapsed, Tag = "workspace-" + key };
            panel.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            panel.RowDefinitions.Add(new RowDefinition());
            panel.Children.Add(ToolWorkspaceHeader(key, title));
            var content = tool.AttachWorkspace(this);
            Grid.SetRow(content, 1); panel.Children.Add(content);
            deskToolHost.Children.Add(panel);
            deskWorkspaces.Add(route, panel);
            deskTools.Add(route, tool);
            tool.Closed += (_, _) =>
            {
                deskWorkspaces.Remove(route);
                deskTools.Remove(route);
                recentWorkspaces.RemoveAll(item => item.Route == route);
                RefreshRecentTools();
                panel.Children.Remove(content);
                deskToolHost.Children.Remove(panel);
                if (currentPage == route && !Dispatcher.HasShutdownStarted) Navigate("Home");
            };
        }
        else if (!tool.IsHosted)
        {
            var content = tool.AttachWorkspace(this);
            Grid.SetRow(content, 1); panel.Children.Add(content);
        }
        recentWorkspaces.RemoveAll(item => item.Route == route);
        recentWorkspaces.Insert(0, (route, title));
        RefreshRecentTools();
        if (currentPage == route) { UpdateDeskNavigation(); return; }
        NavigateFromDesk(route);
        if (IsVisible) panel.Children[1].MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
    }

    private FrameworkElement ToolWorkspaceHeader(string key, string title)
    {
        var header = new DockPanel { Margin = new Thickness(3, 3, 0, 15) };
        if (key is "Images" or "Video" or "QR")
        {
            var tools = new StackPanel { Orientation = Orientation.Horizontal };
            foreach (var (id, label, icon, open, available) in new (string, string, string, Action, bool)[]
            {
                ("QR", "QR Generator", "QR", controller.OpenQrCodes, controller.Settings.QrCodesEnabled),
                ("Video", "Video Editor", "Video", controller.OpenVideoEditor, controller.Settings.VideoEditorEnabled),
                ("Images", "Image Editor", "Image", controller.OpenImageTools, controller.Settings.ImageToolsEnabled)
            })
            {
                var button = DeskAction(label, open, icon, size: 12);
                button.Tag = "switch-" + id;
                if (id is "Images" or "Video")
                {
                    var face = new DockPanel();
                    var mark = new System.Windows.Shapes.Ellipse
                    {
                        Width = 6, Height = 6, Margin = new Thickness(5, 0, 0, 0),
                        Visibility = Visibility.Hidden, IsHitTestVisible = false
                    };
                    mark.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, "AccentOnSurface");
                    DockPanel.SetDock(mark, Dock.Right);
                    face.Children.Add(mark);
                    var original = (UIElement)button.Content;
                    button.Content = null;
                    face.Children.Add(original);
                    button.Content = face;
                    bool? marked = null;
                    void RefreshMark()
                    {
                        bool dirty = deskTools.GetValueOrDefault(WorkspaceRoute(id)) is IUnsavedWork { HasUnsavedChanges: true };
                        if (marked == dirty) return;
                        marked = dirty;
                        mark.Visibility = dirty ? Visibility.Visible : Visibility.Hidden;
                        Ui.Tip(button, DesktopTools.Localization.L.T(label) + (dirty ? " · " + DesktopTools.Localization.L.T("Unsaved changes") : ""));
                    }
                    var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
                    timer.Tick += (_, _) => RefreshMark();
                    button.IsVisibleChanged += (_, _) =>
                    {
                        if (button.IsVisible) { RefreshMark(); timer.Start(); }
                        else timer.Stop();
                    };
                }
                button.IsEnabled = available;
                button.MinHeight = 32; button.Margin = new Thickness(2, 0, 2, 0);
                if (id == key)
                {
                    button.SetResourceReference(BackgroundProperty, "DeskSelected");
                    AutomationProperties.SetItemStatus(button, DesktopTools.Localization.L.T("Selected"));
                }
                tools.Children.Add(button);
            }
            var switcher = new Border { Child = tools, CornerRadius = new CornerRadius(10), BorderThickness = new Thickness(1), Padding = new Thickness(2), VerticalAlignment = VerticalAlignment.Center };
            switcher.SetResourceReference(Border.BorderBrushProperty, "DeskRule");
            switcher.SetResourceReference(Border.BackgroundProperty, "DeskCard");
            DockPanel.SetDock(switcher, Dock.Right); header.Children.Add(switcher);
        }
        var heading = DeskPageTitle(title); heading.FontSize = 41;
        AutomationProperties.SetHeadingLevel(heading, AutomationHeadingLevel.Level1);
        header.Children.Add(heading);
        return header;
    }

    internal void UndockWorkspace(string key, ToolWorkspaceWindow tool)
    {
        var route = WorkspaceRoute(key);
        if (!deskWorkspaces.TryGetValue(route, out var panel) || panel.Children.Count < 2) return;
        panel.Children.RemoveAt(1);
        tool.DetachWorkspace();
        RefreshRecentTools();
        if (currentPage == route) Navigate("Home");
    }

    private void RefreshAttachedWorkspace()
    {
        if (readingPanel != null && readingPanel != deskWorkspaces.GetValueOrDefault(currentPage)) exitReadingMode?.Invoke();
        foreach (var (route, panel) in deskWorkspaces)
        {
            panel.Visibility = route == currentPage ? Visibility.Visible : Visibility.Collapsed;
            if (panel.Children[0] is DockPanel { Children: { Count: > 1 } children } && children[0] is Border { Child: StackPanel tools })
                foreach (Button button in tools.Children)
                    button.IsEnabled = button.Tag switch
                    {
                        "switch-QR" => controller.Settings.QrCodesEnabled,
                        "switch-Video" => controller.Settings.VideoEditorEnabled,
                        "switch-Images" => controller.Settings.ImageToolsEnabled,
                        _ => true
                    };
        }
        DesktopTools.Native.AppCapturePrivacy.Apply(this, controller.Settings);
    }
}
