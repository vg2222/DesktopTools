using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace DesktopTools.UI;

// Shares a tool's content and lifetime between the app workspace and the standalone presentation.
public abstract class ToolWorkspaceWindow : Window
{
    private FrameworkElement? workspaceContent;
    private Window? workspaceHost;
    private FrameworkElement? workspaceHeader;

    internal Window WorkspaceOwner => workspaceHost ?? this;
    internal bool IsHosted => workspaceHost != null;
    protected bool UseWorkspaceFrame { get; set; } = true;
    internal bool WorkspaceVisible => (workspaceContent?.IsVisible ?? IsVisible) && WorkspaceOwner.WindowState != WindowState.Minimized;
    internal bool WorkspaceMouseCaptured => workspaceContent?.IsMouseCaptureWithin ?? IsMouseCaptureWithin;
    internal event Action? WorkspaceVisibility;

    protected ToolWorkspaceWindow()
    {
        IsVisibleChanged += (_, _) => { if (workspaceContent == null) WorkspaceVisibility?.Invoke(); };
        StateChanged += (_, _) => { if (workspaceContent == null) WorkspaceVisibility?.Invoke(); };
    }

    internal void SetWorkspaceHeader(FrameworkElement header) => workspaceHeader = header;

    internal FrameworkElement AttachWorkspace(Window host)
    {
        if (workspaceContent != null) return workspaceContent;
        var content = (FrameworkElement)Content;
        Content = null;
        workspaceHost = host;
        host.StateChanged += WorkspaceOwnerStateChanged;
        workspaceContent = content;
        content.Clip = null;
        if (workspaceHeader != null) workspaceHeader.Visibility = Visibility.Collapsed;
        content.AddHandler(Keyboard.PreviewKeyDownEvent, new KeyEventHandler(ForwardWorkspaceKey));
        content.IsVisibleChanged += WorkspaceVisibilityChanged;
        if (content is Border surface)
        {
            if (UseWorkspaceFrame)
            {
                surface.CornerRadius = new CornerRadius(15);
                surface.SetResourceReference(Border.BackgroundProperty, "Surface");
                surface.SetResourceReference(Border.BorderBrushProperty, "Stroke");
            }
            else
            {
                surface.Padding = new Thickness(0); surface.BorderThickness = new Thickness(0);
                surface.Background = null;
            }
        }
        return content;
    }

    internal void DetachWorkspace()
    {
        if (workspaceContent is not { } content) return;
        content.RemoveHandler(Keyboard.PreviewKeyDownEvent, new KeyEventHandler(ForwardWorkspaceKey));
        content.IsVisibleChanged -= WorkspaceVisibilityChanged;
        if (workspaceHost != null) workspaceHost.StateChanged -= WorkspaceOwnerStateChanged;
        workspaceHost = null;
        workspaceContent = null;
        if (workspaceHeader != null) workspaceHeader.Visibility = Visibility.Visible;
        Content = content;
    }

    private void ForwardWorkspaceKey(object sender, KeyEventArgs e) => OnWorkspaceKeyDown(e);
    protected virtual void OnWorkspaceKeyDown(KeyEventArgs e) { }

    private void WorkspaceOwnerStateChanged(object? sender, EventArgs e) => WorkspaceVisibility?.Invoke();

    private void WorkspaceVisibilityChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        WorkspaceVisibility?.Invoke();
    }

    protected override void OnClosed(EventArgs e)
    {
        if (workspaceContent is { } content)
        {
            content.RemoveHandler(Keyboard.PreviewKeyDownEvent, new KeyEventHandler(ForwardWorkspaceKey));
            content.IsVisibleChanged -= WorkspaceVisibilityChanged;
        }
        if (workspaceHost != null) workspaceHost.StateChanged -= WorkspaceOwnerStateChanged;
        base.OnClosed(e);
        workspaceHost = null;
        workspaceContent = null;
    }
}
