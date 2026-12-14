using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DesktopTools.Core;
using DesktopTools.Localization;
using DesktopTools.Native;
using DesktopTools.UI;

namespace DesktopTools.Extras;

internal sealed partial class TextToolsWindow
{
    private readonly Button imageToggle;
    private readonly Viewbox translationPicture = new() { Visibility = Visibility.Collapsed, Margin = new Thickness(6) };
    private OcrLayout? recognizedLayout;

    internal Task RecognizeAndTranslateAsync(BitmapSource image) => ReadCaptureAsync(image, true);
    internal Task TranslateLayoutAsync(BitmapSource image, OcrLayout layout) => ReadCaptureAsync(image, true, layout);
    internal Task RecognizeScreenAsync(BitmapSource image) => ReadCaptureAsync(image, false);

    private async Task ReadCaptureAsync(BitmapSource image, bool translateAfter, OcrLayout? existing = null)
    {
        if (closed || (translateAfter ? !controller.Settings.TranslationEnabled : !controller.Settings.ScreenTextEnabled)) return;
        RefreshOcrLanguages();
        recognizedLayout = null;
        ShowMode(true);
        Invalidate();
        capturedArea.Source = image;
        writingSource = true;
        try { source.Clear(); } finally { writingSource = false; }
        var tag = (ocrLanguage.SelectedItem as OcrLanguage)?.Tag;
        if (existing == null && tag == null) { status.Text = L.T("No Windows OCR languages are installed. Add a language pack in Windows Settings → Time & language → Language & region, then reopen this window."); return; }
        var job = Begin(L.T("Recognizing text…"));
        string? detected = null;
        resultGlass.StartRim();
        try
        {
            var reading = existing == null ? await LocalOcr.ReadWordsAsync(image, tag!, job.Token) : new OcrReading(existing, null);
            if (closed || job.IsCancellationRequested || operation != job) return;
            var text = new TextSelectionModel(reading.Layout).GetText(false).ReplaceLineEndings();
            if (string.IsNullOrWhiteSpace(text)) { status.Text = L.T("No text found. Try another language or a tighter crop."); return; }
            if (text.Length > LocalTranslation.MaxCharacters) { status.Text = L.T("Select a smaller text area (up to 20,000 characters)."); return; }
            if (translateAfter) detected = await Task.Run(() => ScreenLanguage.Detect(text), job.Token);
            if (closed || job.IsCancellationRequested || operation != job) return;
            writingSource = true;
            try { source.Text = text; } finally { writingSource = false; }
            recognizedLayout = reading.Layout;
            if (!translateAfter)
            {
                ShowImageText(text);
                status.Text = L.T("Text ready. Review and edit it before copying.");
                if (reading.Notice != null) status.Text = reading.Notice + " " + status.Text;
                resultStatus.Ready();
                if (WorkspaceVisible) resultGlass.Complete(glassHost, source);
                return;
            }
        }
        catch (OperationCanceledException) { if (!closed && operation == job) status.Text = L.T("Processing canceled. You can try again."); return; }
        catch (Exception ex) { if (!closed && operation == job) status.Text = L.T("Text recognition unavailable: ") + ex.Message; return; }
        finally { End(job); }
        ShowMode(false);
        var codes = languagePair.Direction.Split('-');
        if (detected == null || detected == codes[1] || !TranslationPacks.Languages.Any(language => language.Code == detected))
        {
            status.Text = L.T("Check the source and target languages, then choose Translate.");
            return;
        }
        languagePair.SetDirection(detected + "-" + codes[1]);
        await TranslateAsync();
    }

    private void HideTranslatedImage()
    {
        translationPicture.Visibility = imageToggle.Visibility = Visibility.Collapsed;
        translationPicture.Child = null;
        source.Visibility = Visibility.Visible;
        output.Visibility = ocrMode ? Visibility.Collapsed : Visibility.Visible;
    }

    private void ToggleTranslatedImage()
    {
        bool show = !ocrMode && translationPicture.Visibility != Visibility.Visible;
        translationPicture.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        source.Visibility = output.Visibility = show ? Visibility.Hidden : Visibility.Visible;
        imageToggle.Content = L.T(show ? "Text" : "Selected area");
        AutomationProperties.SetName(imageToggle, (string)imageToggle.Content);
        if (show) Motion.Transition(translationPicture);
    }

    private void ShowImageText(string result)
    {
        if (recognizedLayout is not { } layout || capturedArea.Source is not BitmapSource image) return;
        Grid.SetColumnSpan(translationPicture, ocrMode ? 1 : 2);
        translationPicture.Margin = ocrMode ? capturedArea.Margin : new Thickness(6);
        if (ocrMode)
        {
            translationPicture.Child = TextSelectionView.SelectionLayer(image, layout, text => Copy(text));
            translationPicture.Visibility = Visibility.Visible;
            return;
        }
        var canvas = TextImageOverlay.Create(layout, result, text => Copy(text));
        if (canvas.Children.Count == 0) return;
        translationPicture.Child = canvas;
        canvas.Children.Insert(0, new Image { Source = image, Width = canvas.Width, Height = canvas.Height, Stretch = Stretch.Fill });
        imageToggle.Visibility = Visibility.Visible;
        translationPicture.Visibility = Visibility.Collapsed;
        ToggleTranslatedImage();
    }
}
