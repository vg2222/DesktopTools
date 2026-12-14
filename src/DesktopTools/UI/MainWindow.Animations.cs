using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Animation;
using DesktopTools.Core;
using DesktopTools.Localization;

namespace DesktopTools.UI;

internal sealed partial class MainWindow
{
    private NotificationWindow? animationTestNotice;

    private static string AnimationStyleDescription(string style) => style switch
    {
        "Crisp" => L.T("Quick movements over short distances."),
        "Spring" => L.T("A slight bounce at the end of each movement."),
        "Gentle" => L.T("Slower, softer transitions."),
        "Minimal" => L.T("Fades without sliding or scaling."),
        _ => L.T("Movement slows gradually to a stop.")
    };

    private UIElement[] BuildAnimationSettings(AppSettings s)
    {
        var styleNote = Ui.Text(AnimationStyleDescription(s.AnimationStyle), 12, muted: true);
        styleNote.Margin = new Thickness(0, 3, 0, 0);

        var previewToggle = Ui.Toggle(true, _ => { });
        previewToggle.Tag = "anim-preview-toggle";
        AutomationProperties.SetName(previewToggle, L.T("Test animations"));

        var previewProgress = NotificationSurface.CreateProgressBar(.65, null);
        previewProgress.Margin = new Thickness(0);
        previewProgress.Width = 140;
        previewProgress.SetResourceReference(Control.BackgroundProperty, "Divider");
        AutomationProperties.SetName(previewProgress, L.T("Test animations"));
        AutomationProperties.SetHelpText(previewProgress, "");
        previewProgress.VerticalAlignment = VerticalAlignment.Center;

        var previewPill = new Border
        {
            Padding = new Thickness(12, 6, 12, 6),
            CornerRadius = new CornerRadius(14),
            BorderThickness = new Thickness(1),
            VerticalAlignment = VerticalAlignment.Center,
            Child = Ui.Text(L.T(s.AnimationStyle), 12.5, true)
        };
        previewPill.SetResourceReference(Border.BackgroundProperty, "Surface");
        previewPill.SetResourceReference(Border.BorderBrushProperty, "Divider");
        var previewPillLabel = (TextBlock)previewPill.Child;

        bool pulseHigh = true;
        void PlayControlsPreview()
        {
            pulseHigh = !pulseHigh;
            previewToggle.IsChecked = pulseHigh;
            double targetValue = pulseHigh ? .85 : .28;
            if (Motion.Enabled)
            {
                var barAnim = new DoubleAnimation(previewProgress.Value, targetValue, Motion.ScaleDuration(TimeSpan.FromMilliseconds(320)))
                {
                    EasingFunction = Motion.ActiveEnter,
                    FillBehavior = FillBehavior.Stop
                };
                previewProgress.Value = targetValue;
                previewProgress.BeginAnimation(RangeBase.ValueProperty, barAnim);
            }
            else
            {
                previewProgress.BeginAnimation(RangeBase.ValueProperty, null);
                previewProgress.Value = targetValue;
            }
            Motion.InAppToastEnter(previewPill);
        }

        var styleChoice = Ui.Choice(AppSettings.AnimationStyles, s.AnimationStyle, style =>
        {
            Change(x => x.AnimationStyle = style);
            styleNote.Text = AnimationStyleDescription(style);
            Motion.Transition(styleNote);
            previewPillLabel.Text = L.T(style);
            PlayControlsPreview();
        });
        styleChoice.Tag = "animation-style";
        AutomationProperties.SetName(styleChoice, L.T("Animation style"));

        var styleHeader = new Grid { Margin = new Thickness(0, 7, 0, 7) };
        styleHeader.ColumnDefinitions.Add(new ColumnDefinition());
        styleHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var styleCopy = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 14, 0) };
        styleCopy.Children.Add(Ui.Text(L.T("Animation style"), 13.5, true));
        styleCopy.Children.Add(styleNote);
        styleHeader.Children.Add(styleCopy);
        Grid.SetColumn(styleChoice, 1);
        styleChoice.VerticalAlignment = VerticalAlignment.Center;
        styleHeader.Children.Add(styleChoice);

        var stageRow = new WrapPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 0, 10) };
        previewPill.Margin = new Thickness(0, 0, 12, 4);
        previewToggle.Margin = new Thickness(0, 0, 12, 4);
        previewProgress.Margin = new Thickness(0, 0, 0, 4);
        stageRow.Children.Add(previewPill);
        stageRow.Children.Add(previewToggle);
        stageRow.Children.Add(previewProgress);

        var triggers = new WrapPanel { Orientation = Orientation.Horizontal };
        Button TriggerButton(string label, string tag, Action action)
        {
            var button = Ui.Button(L.T(label), action);
            button.Tag = tag;
            button.SetResourceReference(Control.BackgroundProperty, "Surface");
            button.SetResourceReference(Control.BorderBrushProperty, "Divider");
            button.BorderThickness = new Thickness(1);
            button.MinHeight = 34;
            button.Padding = new Thickness(12, 6, 12, 6);
            button.Margin = new Thickness(0, 0, 8, 6);
            return button;
        }

        triggers.Children.Add(TriggerButton("In-app notification", "test-anim-inapp",
            () => ShowFeedback(L.T("In-app notification preview"), Math.Min(controller.Settings.NotificationSeconds, 4))));
        triggers.Children.Add(TriggerButton("Floating notification", "test-anim-notice", () =>
        {
            animationTestNotice?.Close();
            var notice = new NotificationWindow(L.T("Notification preview"), NotificationKind.Info, this,
                controller.Settings.MessageNotificationStyle, seconds: Math.Min(controller.Settings.NotificationSeconds, 4));
            notice.Closed += (_, _) => { if (animationTestNotice == notice) animationTestNotice = null; };
            animationTestNotice = notice;
            notice.Show();
        }));
        triggers.Children.Add(TriggerButton("Modal dialog", "test-anim-modal", () =>
        {
            var dialog = new ConfirmationDialog(
                L.T("Modal animation preview"),
                L.T("Try another style to compare how this dialog opens and closes."),
                L.T("Done"), "Spotlight");
            ShowEmbeddedDialog(dialog);
        }));
        triggers.Children.Add(TriggerButton("Page transition", "test-anim-page", () =>
        {
            cancelPageEntrance?.Invoke();
            cancelPageEntrance = Motion.PresentPage(page, backwards: false, rapid: false);
        }));
        triggers.Children.Add(TriggerButton("Controls", "test-anim-controls", PlayControlsPreview));

        var playgroundBody = new StackPanel();
        var testTitle = Ui.Text(L.T("Test animations"), 13.5, true);
        testTitle.Margin = new Thickness(0, 0, 0, 2);
        var testDesc = Ui.Text(L.T("Choose what to preview with the current style."), 12, muted: true);
        testDesc.Margin = new Thickness(0, 0, 0, 10);
        playgroundBody.Children.Add(testTitle);
        playgroundBody.Children.Add(testDesc);
        playgroundBody.Children.Add(stageRow);
        playgroundBody.Children.Add(triggers);

        var playground = DialogPresentation.Panel(playgroundBody, new Thickness(12), "Field");
        playground.Margin = new Thickness(0, 6, 0, 2);

        return
        [
            Ui.Row(L.T("Animations"), L.T("Also respects the Windows animation preference."), Ui.Toggle(s.Animations, v => Change(x => x.Animations = v))),
            styleHeader,
            playground
        ];
    }
}
