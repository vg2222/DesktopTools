using System;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using DesktopTools;
using DesktopTools.UI;

internal static class PageTransitionChecks
{
    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    internal static async Task RunAsync()
    {
        var transform = new TranslateTransform(3, 5);
        var surface = new Border { RenderTransform = transform };
        Motion.PageTransition(surface, true);
        var reveal = surface.OpacityMask as LinearGradientBrush;
        Check(reveal is { StartPoint.X: 0, EndPoint.X: 1 } && reveal.RelativeTransform.HasAnimatedProperties,
            "Forward navigation did not reveal from the leading edge.");
        Check(surface.HasAnimatedProperties && surface.RenderTransform == transform && !transform.HasAnimatedProperties,
            "Page entrance moved its hit targets or replaced a caller-owned transform.");
        await Task.Delay(35);
        double before = surface.Opacity;
        Motion.PageTransition(surface, true);
        Check(surface.HasAnimatedProperties && surface.Opacity >= before - .001 && ReferenceEquals(reveal, surface.OpacityMask),
            "Rapid category switching restarted the fade from a darker frame.");
        Motion.PageTransition(surface, false);
        Check(!surface.HasAnimatedProperties && surface.OpacityMask == null && surface.RenderTransform == transform
            && transform.X == 3 && transform.Y == 5 && surface.Opacity == 1,
            "Reduced motion did not leave the category fully visible and unshifted.");
        Motion.PageTransition(surface, true, backwards: true);
        Check(surface.OpacityMask is LinearGradientBrush { StartPoint.X: 1, EndPoint.X: 0 },
            "Back navigation did not reverse the reveal.");
        surface.BeginAnimation(UIElement.OpacityProperty, null);
        await Task.Delay(Motion.ContentDuration + TimeSpan.FromMilliseconds(100));
        Check(surface.OpacityMask == null, "Replacing the fade during dismissal stranded a page mask.");
        surface.OpacityMask = Brushes.Black;
        Motion.PageTransition(surface, true);
        Motion.PageTransition(surface, false);
        Check(ReferenceEquals(surface.OpacityMask, Brushes.Black), "Navigation replaced a caller-owned mask.");

        using var controller = new AppController(true);
        controller.UpdateSettings(s => s.Animations = true);
        controller.OpenMain();
        var main = (MainWindow)typeof(AppController).GetField("main", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(controller)!;
        var page = (Panel)typeof(MainWindow).GetField("page", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(main)!;
        var home = (Grid)typeof(MainWindow).GetField("deskHome", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(main)!;
        if (Motion.Enabled) Check(home.RenderTransform.Value.IsIdentity && home.Opacity is > 0 and < 1, "Home should fade in place on open.");
        await Task.Delay(420);
        main.Hide();
        controller.OpenMain();
        await Task.Delay(32);
        if (Motion.Enabled) Check(home.RenderTransform.Value.IsIdentity && home.Opacity is > 0 and < 1, "Home should fade in place on restore.");
        var resources = Application.Current.Resources;
        controller.UpdateSettings(s => { s.Theme = "Dark"; s.UseCustomBackground = false; });
        await Task.Delay(Motion.PaletteDuration + TimeSpan.FromMilliseconds(80));
        controller.UpdateSettings(s => s.Theme = "Light");
        var changing = (SolidColorBrush)resources["Surface"];
        Check(ReferenceEquals(changing, main.Resources["DeskShell"]) && changing.HasAnimatedProperties == Motion.Enabled,
            "The main shell and open tools do not share the theme transition.");
        await Task.Delay(60);
        Color displayed = changing.Color;
        controller.UpdateSettings(s => s.Theme = "Dark");
        var reversed = (SolidColorBrush)resources["Surface"];
        if (Motion.Enabled) Check(reversed.Color == displayed, $"Reversing the appearance transition jumped from {displayed} to {reversed.Color}.");
        await Task.Delay(Motion.PaletteDuration + TimeSpan.FromMilliseconds(80));
        Check(reversed.Color == WorkspaceTheme.Resolve(controller.Settings, true).Surface,
            "Reversing the appearance transition failed to settle on the requested theme.");
        main.Navigate("All tools");
        Check(page.Children.Count > 0 && page.IsHitTestVisible && page.IsEnabled,
            "The destination was not interactive immediately after navigation.");
        if (Motion.Enabled)
        {
            double initial = page.Opacity;
            Check(initial is > 0 and < 1 && (double)page.GetAnimationBaseValue(UIElement.OpacityProperty) == 1,
                $"The pending page should be lit without changing its base opacity: {initial}, base={page.GetAnimationBaseValue(UIElement.OpacityProperty)}, visible={page.IsVisible}, loaded={page.IsLoaded}.");
            // Hold the UI thread through a cold layout longer than the entire fade.
            main.UpdateLayout();
            System.Threading.Thread.Sleep(Motion.ContentDuration + TimeSpan.FromMilliseconds(30));
            Check(page.OpacityMask == null && page.Opacity == initial,
                "The navigation clock started before layout reached presentation.");
            var finished = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            bool intermediate = false;
            void Observe(object? sender, EventArgs args)
            {
                intermediate |= page.Opacity > initial && page.Opacity < 1;
                if (page.Opacity == 1 && page.OpacityMask == null) finished.TrySetResult();
            }
            CompositionTarget.Rendering += Observe;
            try { await finished.Task.WaitAsync(TimeSpan.FromSeconds(5)); }
            finally { CompositionTarget.Rendering -= Observe; }
            Check(intermediate, "Cold layout consumed the entire visible page transition.");
        }
        main.Navigate("Capture tools");
        await Task.Delay(Motion.ContentDuration + TimeSpan.FromMilliseconds(160));
        main.Navigate("Presentation tools");
        await Task.Delay(32);
        if (Motion.Enabled)
        {
            double start = page.Opacity;
            Check(start is > 0 and < 1 && page.RenderTransform.Value.IsIdentity, "Navigation should fade in place.");
            bool intermediate = false;
            for (int i = 0; i < 50 && (page.Opacity < 1 || page.OpacityMask != null); i++)
            {
                await Task.Delay(16);
                Check(page.RenderTransform.Value.IsIdentity, "Navigation moved controls during the fade.");
                intermediate |= page.Opacity > start && page.Opacity < 1;
            }
            Check(intermediate && page.Opacity == 1 && page.OpacityMask == null, "Navigation skipped intermediate opacity or did not settle.");
        }
        else
            Check(page.Opacity == 1 && page.RenderTransform.Value.IsIdentity,
                "Reduced-motion setting left the category shifted or transparent.");
        foreach (var category in new[] { "Capture tools", "Presentation tools", "Media tools", "Text tools", "Desktop utilities" })
            main.Navigate(category);
        Check(page.Children.Count > 0, "Rapid category switching left the destination blank.");
        main.Navigate("Home");
        await Task.Delay(32);
        if (Motion.Enabled)
        {
            Check(home.RenderTransform.Value.IsIdentity && home.Opacity is > 0 and < 1, "Returning Home did not fade in place.");
        }
        controller.UpdateSettings(s => s.Animations = false);
        main.Navigate("Capture tools");
        main.Navigate("Home");
        Check(home.Opacity == 1 && !home.HasAnimatedProperties && home.RenderTransform.Value.IsIdentity,
            "Returning Home under reduced motion left a previous clock running.");
        controller.UpdateSettings(s => s.Animations = true);
        if (Motion.Enabled)
        {
            var secondary = new Border();
            Motion.Transition(secondary);
            await Task.Delay(32);
            Check(secondary.RenderTransform.Value.IsIdentity && secondary.Opacity is > 0 and < 1, "Search did not fade in place.");
            await Task.Delay(Motion.HoverDuration + TimeSpan.FromMilliseconds(100));
            Check(secondary.Opacity == 1 && secondary.RenderTransform.Value.IsIdentity, "Search did not settle.");
            Motion.Transition(secondary);
            await Task.Delay(32);
            Check(secondary.RenderTransform.Value.IsIdentity && secondary.Opacity is > 0 and < 1,
                "A completed clock prevented the second search or settings entrance.");
            var popup = new Border();
            popup.Measure(new Size(160, 90));
            popup.Arrange(new Rect(0, 0, 160, 90));
            Motion.PopupEntrance(popup);
            await Task.Delay(32);
            Check(popup.Clip == null && popup.RenderTransform.Value.IsIdentity && popup.Opacity is > 0 and < 1,
                "Popup entrance clipped or moved the menu instead of fading it.");
            await Task.Delay(Motion.HoverDuration + TimeSpan.FromMilliseconds(100));
            Check(popup.Clip == null && popup.OpacityMask == null && popup.Opacity == 1, "Popup entrance did not settle.");
        }
        main.Close();
    }
}
