using System.Windows;
using System.Windows.Controls;
using DesktopTools.UI;

namespace DesktopTools.Extras;

internal static class AutomationMotion
{
    internal static void RowTools(ListBoxItem row,FrameworkElement tools)
    {
        tools.Opacity=0;
        void Update(){
            double visible=row.IsSelected||row.IsMouseOver||row.IsKeyboardFocusWithin?1:0;
            Motion.Retarget(tools,UIElement.OpacityProperty,visible,Motion.HoverDuration,Motion.Enabled&&row.IsLoaded);
        }
        row.Loaded+=(_,_)=>Update();row.Selected+=(_,_)=>Update();row.Unselected+=(_,_)=>Update();
        row.MouseEnter+=(_,_)=>Update();row.MouseLeave+=(_,_)=>Update();row.IsKeyboardFocusWithinChanged+=(_,_)=>Update();
        row.Unloaded+=(_,_)=>tools.BeginAnimation(UIElement.OpacityProperty,null);
    }
    internal static void Dismiss(FrameworkElement element,Action complete)
    {
        if(!Motion.Enabled){complete();return;}
        var fade=Motion.Tween(element.Opacity,0,Motion.HoverDuration);
        fade.Completed+=(_,_)=>complete();element.BeginAnimation(UIElement.OpacityProperty,fade);
    }
}
