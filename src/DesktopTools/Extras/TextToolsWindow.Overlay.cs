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
    private readonly Viewbox pictureOverlay = new();
    private readonly ScrollViewer pictureScroll = new()
    {
        Visibility = Visibility.Collapsed, Margin = new Thickness(8),
        HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center
    };
    private double pictureZoom = 1;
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
                ExpandSmallResult();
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
        if (!ApplyDetectedLanguage(detected))
        {
            status.Text = L.T("Check the source and target languages, then choose Translate.");
            return;
        }
        await TranslateAsync();
    }

    private bool ApplyDetectedLanguage(string? detected)
    {
        // Start from the user's saved target, not a previous one-off detection.
        languagePair.SetDirection(lastDirection);
        if (detected == null || !TranslationPacks.Languages.Any(language => language.Code == detected))
        {
            RefreshButtons();
            return false;
        }
        var codes = languagePair.Direction.Split('-');
        // Reverse the current pair for a capture in the target language.
        // SetDirection changes this result only, preserving the saved preference.
        languagePair.SetDirection(detected + "-" + (detected == codes[1] ? codes[0] : codes[1]));
        RefreshButtons();
        return true;
    }

    private void HideTranslatedImage()
    {
        translationPicture.Visibility = imageToggle.Visibility = Visibility.Collapsed;
        SetImageView(false);
        pictureOverlay.Child = null;
        pictureZoom = 1;
        UpdateReadingScale();
        translationPicture.Child = null;
    }

    private void ToggleTranslatedImage()
    {
        bool show = !ocrMode && pictureScroll.Visibility != Visibility.Visible;
        SetImageView(show);
        if (show) Motion.Transition(pictureScroll);
    }

    private void SetImageView(bool show)
    {
        Grid.SetColumnSpan(fieldCards[0], show ? 2 : 1);
        fieldCards[0].Margin = show ? new Thickness(0) : new Thickness(0, 0, 12, 0);
        fieldCards[1].Visibility = show ? Visibility.Collapsed : Visibility.Visible;
        Grid.SetColumn(resultGlass, show ? 0 : 1);
        Grid.SetColumnSpan(resultGlass, show ? 2 : 1);
        pictureScroll.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        source.Visibility = show ? Visibility.Hidden : Visibility.Visible;
        output.Visibility = ocrMode ? Visibility.Collapsed : source.Visibility;
        sourceHeading.Text = L.T(ocrMode ? "Selected area" : "Source text");
        if (!ocrMode) modeDescription.Text = L.T(show ? "Click a line to copy it." : "Type or paste text, choose the languages, then translate.");
        imageToggle.Content = L.T(show ? "Text" : "Selected area");
        AutomationProperties.SetName(imageToggle, (string)imageToggle.Content);
        UpdateReadingScale();
        if (show) SetPictureZoom(pictureZoom);
    }

    private void SetPictureZoom(double scale)
    {
        if (pictureOverlay.Child is not Canvas canvas || pictureScroll.ActualWidth <= 0 || pictureScroll.ActualHeight <= 0) return;
        double x = (pictureScroll.HorizontalOffset + pictureScroll.ViewportWidth / 2) / Math.Max(1, pictureScroll.ExtentWidth);
        double y = (pictureScroll.VerticalOffset + pictureScroll.ViewportHeight / 2) / Math.Max(1, pictureScroll.ExtentHeight);
        pictureZoom = Math.Clamp(scale, 1, 12);
        double fit = Math.Min((pictureScroll.ActualWidth - 1) / canvas.Width, (pictureScroll.ActualHeight - 1) / canvas.Height);
        pictureOverlay.Width = Math.Max(1, canvas.Width * fit * pictureZoom);
        pictureOverlay.Height = Math.Max(1, canvas.Height * fit * pictureZoom);
        pictureScroll.ScrollToHorizontalOffset(Math.Max(0, x * pictureOverlay.Width - pictureScroll.ViewportWidth / 2));
        pictureScroll.ScrollToVerticalOffset(Math.Max(0, y * pictureOverlay.Height - pictureScroll.ViewportHeight / 2));
        UpdateReadingScale();
    }

    private void ShowImageText(string result)
    {
        if (recognizedLayout is not { } layout || capturedArea.Source is not BitmapSource image) return;
        translationPicture.Margin = capturedArea.Margin;
        if (ocrMode)
        {
            translationPicture.Child = TextSelectionView.SelectionLayer(image, layout, text => Copy(text));
            translationPicture.Visibility = Visibility.Visible;
            return;
        }
        bool firstPreview = pictureOverlay.Child == null;
        var canvas = TextImageOverlay.Create(layout, result, text => Copy(text));
        if (canvas.Children.Count == 0) { HideTranslatedImage(); return; }
        pictureOverlay.Child = canvas;
        var original = new Image { Source = image, Width = canvas.Width, Height = canvas.Height, Stretch = Stretch.Fill };
        Panel.SetZIndex(original, -2);
        canvas.Children.Insert(0, original);
        imageToggle.Visibility = Visibility.Visible;
        // Keep a deliberate switch to text and the current zoom while inference runs.
        SetImageView(firstPreview || pictureScroll.Visibility == Visibility.Visible);
    }
}
