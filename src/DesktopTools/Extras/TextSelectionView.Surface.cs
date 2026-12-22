using DesktopTools.Core;
using DesktopTools.Localization;
using DesktopTools.UI;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DesktopTools.Extras;

public sealed partial class TextSelectionView
{
    // Text Tools already paints the captured image. Reuse its exact fitted bounds
    // for hit testing without drawing another copy or replacing its text.
    internal static FrameworkElement SelectionLayer(BitmapSource image, OcrLayout layout, Action<string> copy)
    {
        var model = new TextSelectionModel(layout);
        var layer = new Surface(image, selectionOnly: true) { Width = image.PixelWidth, Height = image.PixelHeight };
        layer.SetModel(model, TextLinkDetector.Find(model));
        layer.CopyRequested += (text, _) => copy(text);
        return layer;
    }

    /// <summary>
    /// Keeps the source visible; only the selected range gets a highlight. Maps pointer input to
    /// selection changes. All hit testing is done in image pixels; <see cref="GetMatrix"/> maps image pixels to this element's DIPs (fit, zoom, pan).
    /// </summary>
    private sealed class Surface : FrameworkElement
    {
        private readonly BitmapSource image;
        private readonly bool selectionOnly;
        private TextSelectionModel? model;
        private Dictionary<int, TextLink> links = [];
        private int hoverWord = -1;
        private double zoom = 1;
        private Vector pan;
        private bool dragging, panning;
        private Point panStart; private Vector panOrigin;
        private Point downPoint; private int downWord = -1;
        private TextBox? editor; private int editing = -1;

        public Surface(BitmapSource image, bool selectionOnly = false)
        {
            this.selectionOnly = selectionOnly;
            this.image = image; Focusable = true; ClipToBounds = true; FocusVisualStyle = null; SnapsToDevicePixels = false;
            RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality);
        }

        public Canvas? Host { get; set; }               // holds the in-place editor
        public event Action? SelectionChanged;
        public event Action<string, TextCopyKind>? CopyRequested;
        public event Action? TranslateRequested;
        public event Action<string>? Notice;

        protected override AutomationPeer OnCreateAutomationPeer() => new FrameworkElementAutomationPeer(this);

        public void SetModel(TextSelectionModel? value, IReadOnlyList<TextLink> found)
        {
            CloseEditor(false);
            model = value; hoverWord = -1;
            ToolTip = null;
            AutomationProperties.SetName(this, L.T("Recognized text"));
            AutomationProperties.SetHelpText(this, model?.GetText(false) ?? "");
            links = []; foreach (var link in found) for (int i = link.FirstWord; i <= link.LastWord; i++) links[i] = link;
            InvalidateVisual(); SelectionChanged?.Invoke();
        }

        public Matrix GetMatrix()
        {
            if (selectionOnly) return Matrix.Identity;
            const double margin = 16;
            double fit = Math.Max(.01, Math.Min((ActualWidth - 2 * margin) / image.PixelWidth, (ActualHeight - 2 * margin) / image.PixelHeight));
            double scale = fit * zoom;
            double cx = ActualWidth / 2 + pan.X, cy = ActualHeight / 2 + pan.Y;
            return new Matrix(scale, 0, 0, scale, cx - image.PixelWidth * scale / 2, cy - image.PixelHeight * scale / 2);
        }
        public Point ImageToSurface(Point p) => GetMatrix().Transform(p);
        public Point SurfaceToImage(Point p) { var m = GetMatrix(); m.Invert(); return m.Transform(p); }

        public event Action<double>? ZoomChanged;
        public void ResetView() => SetZoom(1, new Point());
        public void StepZoom(int step) => SetZoom(step == 0 ? 1 : zoom * Math.Pow(1.25, step), new Point(ActualWidth / 2, ActualHeight / 2));
        private void SetZoom(double value, Point anchor)
        {
            if (selectionOnly) return;
            CloseEditor(true);
            var imagePoint = SurfaceToImage(anchor);
            zoom = Math.Clamp(value, 1, 12);
            pan += anchor - ImageToSurface(imagePoint);
            ClampPan();
            InvalidateVisual();
            ZoomChanged?.Invoke(zoom);
        }

        private void ClampPan()
        {
            double scale = GetMatrix().M11;
            double x = Math.Max(0, (image.PixelWidth * scale - ActualWidth + 32) / 2);
            double y = Math.Max(0, (image.PixelHeight * scale - ActualHeight + 32) / 2);
            pan = zoom == 1 ? default : new Vector(Math.Clamp(pan.X, -x, x), Math.Clamp(pan.Y, -y, y));
        }
        protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
        {
            base.OnRenderSizeChanged(sizeInfo);
            ClampPan();
        }

        protected override void OnRender(DrawingContext dc)
        {
            dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, ActualWidth, ActualHeight));   // makes the whole area hit-testable
            var matrix = GetMatrix();
            dc.PushTransform(new MatrixTransform(matrix));
            var full = new Rect(0, 0, image.PixelWidth, image.PixelHeight);
            if (!selectionOnly) dc.DrawImage(image, full);
            if (model is { HasSelection: true })
            {
                var (first, last) = model.Range;
                var tint = new SolidColorBrush(Color.FromArgb(94, 65, 145, 245));
                double inset = 1.5 / matrix.M11;
                for (int i = first; i <= last; i++)
                {
                    var r = model.Words[i].Bounds;
                    // Join neighbouring words but leave gaps between columns alone.
                    while (i < last && model.LineOf(i + 1) == model.LineOf(i))
                    {
                        var next = model.Words[i + 1].Bounds;
                        if (next.Left - r.Right > Math.Max(r.Height, next.Height)) break;
                        r.Union(next);
                        i++;
                    }
                    r.Inflate(inset, inset);
                    dc.DrawRoundedRectangle(tint, null, r, inset, inset);
                }
            }
            dc.Pop();
        }

        // ---- input -------------------------------------------------------------------------------------------------------------------------------

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            Focus(); if (editor != null) CloseEditor(true);
            if (!selectionOnly && Keyboard.IsKeyDown(Key.Space)) { StartPan(e.GetPosition(this)); CaptureMouse(); e.Handled = true; return; }
            if (model == null || model.Count == 0) return;
            var point = SurfaceToImage(e.GetPosition(this)); downPoint = point;
            int? word = model.WordAt(point); downWord = word ?? -1;
            if (Keyboard.Modifiers == ModifierKeys.Control && word is int linked && links.TryGetValue(linked, out var link)) { OpenLink(link); e.Handled = true; return; }
            if (e.ClickCount >= 3 && word is int line) model.SelectLine(line);
            else if (e.ClickCount == 2 && word is int one) model.SelectWord(one);
            else
            {
                model.Clear();
                downWord = word ?? model.NearestWord(point) ?? -1;
                dragging = CaptureMouse();
            }
            InvalidateVisual(); SelectionChanged?.Invoke(); e.Handled = true;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            var position = e.GetPosition(this);
            if (panning) { pan = panOrigin + (position - panStart); ClampPan(); InvalidateVisual(); return; }
            if (model == null) return;
            var point = SurfaceToImage(position);
            if (dragging)
            {
                if (downWord >= 0 && (point - downPoint).Length * GetMatrix().M11 > 2 && model.NearestWord(point) is int target)
                {
                    if (model.HasSelection && model.Range == (Math.Min(downWord, target), Math.Max(downWord, target))) return;
                    model.Begin(downWord);
                    model.Extend(target);
                    InvalidateVisual();
                    SelectionChanged?.Invoke();
                }
                return;
            }
            int? hit = model.WordAt(point); int next = hit ?? -1;
            hoverWord = next;
            Cursor = next < 0 ? Cursors.Arrow : Keyboard.Modifiers == ModifierKeys.Control && links.ContainsKey(next) ? Cursors.Hand : Cursors.IBeam;
        }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            if (panning) { panning = false; ReleaseMouseCapture(); return; }
            if (!dragging) return;
            dragging = false; ReleaseMouseCapture();
            e.Handled = true;
        }

        protected override void OnLostMouseCapture(MouseEventArgs e)
        {
            dragging = panning = false;
            base.OnLostMouseCapture(e);
        }

        protected override void OnMouseLeave(MouseEventArgs e) => hoverWord = -1;

        protected override void OnMouseDown(MouseButtonEventArgs e)
        {
            if (!selectionOnly && e.ChangedButton == MouseButton.Middle) { StartPan(e.GetPosition(this)); CaptureMouse(); e.Handled = true; }
            base.OnMouseDown(e);
        }
        protected override void OnMouseUp(MouseButtonEventArgs e)
        {
            if (e.ChangedButton == MouseButton.Middle && panning) { panning = false; ReleaseMouseCapture(); e.Handled = true; }
            base.OnMouseUp(e);
        }
        private void StartPan(Point from) { panning = true; panStart = from; panOrigin = pan; }

        protected override void OnMouseWheel(MouseWheelEventArgs e)
        {
            if (selectionOnly) return;
            if (Keyboard.Modifiers == ModifierKeys.Control)
            {
                SetZoom(zoom * (e.Delta > 0 ? 1.15 : 1 / 1.15), e.GetPosition(this));
                e.Handled = true; return;
            }
            if (zoom > 1.001)
            {
                pan += Keyboard.Modifiers == ModifierKeys.Shift ? new Vector(e.Delta / 2.0, 0) : new Vector(0, e.Delta / 2.0);
                ClampPan(); InvalidateVisual(); e.Handled = true;
            }
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (model == null || editor != null) return;
            bool ctrl = Keyboard.Modifiers == ModifierKeys.Control;
            if (model.Count != 0 && Keyboard.Modifiers == ModifierKeys.None && e.Key is Key.Up or Key.Down)
            {
                int line = model.HasSelection ? model.LineOf(model.Range.Start) + (e.Key == Key.Down ? 1 : -1) : 0;
                model.SelectLine(model.WordsOfLine(Math.Clamp(line, 0, model.LineCount - 1)).First);
                AutomationProperties.SetName(this, model.GetText(true));
                InvalidateVisual(); SelectionChanged?.Invoke(); e.Handled = true;
            }
            else if (ctrl && e.Key == Key.A) { model.SelectAll(); InvalidateVisual(); SelectionChanged?.Invoke(); e.Handled = true; }
            else if (ctrl && e.Key == Key.C) { CopyRequested?.Invoke(model.HasSelection ? model.GetText(true) : model.GetText(false), model.HasSelection ? TextCopyKind.Selection : TextCopyKind.All); e.Handled = true; }
            else if (e.Key == Key.Escape && model.HasSelection) { model.Clear(); InvalidateVisual(); SelectionChanged?.Invoke(); e.Handled = true; }
            else if (e.Key == Key.F2) { BeginFix(model.HasSelection ? model.Range.Start : hoverWord); e.Handled = true; }
            else if (ctrl && e.Key == Key.D0) { ResetView(); e.Handled = true; }
        }

        protected override void OnPreviewMouseRightButtonUp(MouseButtonEventArgs e)
        {
            if (model == null || model.Count == 0) return;
            var point = SurfaceToImage(e.GetPosition(this)); int? word = model.WordAt(point);
            if (word is int w && !model.IsSelected(w)) { model.SelectWord(w); InvalidateVisual(); SelectionChanged?.Invoke(); }
            var menu = new ContextMenu();
            void Item(string header, string icon, Action action, bool enabled = true)
            {
                var item = new MenuItem { Header = L.T(header), Icon = Ui.Icon(icon, 16), IsEnabled = enabled }; item.Click += (_, _) => action(); menu.Items.Add(item);
            }
            Item("Copy selection", "Copy", () => CopyRequested?.Invoke(model.GetText(true), TextCopyKind.Selection), model.HasSelection);
            Item("Copy all", "Copy", () => CopyRequested?.Invoke(model.GetText(false), TextCopyKind.All));
            if (word is int hit)
            {
                if (links.TryGetValue(hit, out var link)) { menu.Items.Add(new Separator()); Item("Open link", "Search", () => OpenLink(link)); Item("Copy link", "Copy", () => CopyRequested?.Invoke(link.Target.StartsWith("mailto:") || link.Target.StartsWith("tel:") ? link.Target[(link.Target.IndexOf(':') + 1)..] : link.Target, TextCopyKind.Link)); }
                if (!selectionOnly) { menu.Items.Add(new Separator()); Item("Fix text", "Pen", () => BeginFix(hit)); }
            }
            if (TranslateRequested != null) { menu.Items.Add(new Separator()); Item("Translate", "Translate", () => TranslateRequested?.Invoke()); }
            menu.PlacementTarget = this; menu.IsOpen = true; e.Handled = true;
        }

        private void OpenLink(TextLink link)
        {
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(link.Target) { UseShellExecute = true }); }
            catch (Exception ex) { Notice?.Invoke(L.T("Could not open the link: ") + ex.Message); }
        }

        // ---- fixing a word --------------------------------------------------------------------------------------------------------------------

        public void BeginFix(int word)
        {
            if (model == null || word < 0 || word >= model.Count || Host == null) return;
            CloseEditor(true);
            var bounds = model.Words[word].Bounds; var matrix = GetMatrix();
            var topLeft = matrix.Transform(bounds.TopLeft);
            double height = Math.Clamp(bounds.Height * matrix.M11, 22, 56);
            editing = word;
            editor = new TextBox { Text = model.TextOf(word), MinWidth = Math.Max(90, bounds.Width * matrix.M11 + 24), Height = height, FontSize = Math.Clamp(bounds.Height * matrix.M11 * .8, 12, 30),
                Padding = new Thickness(4, 0, 4, 0), VerticalContentAlignment = VerticalAlignment.Center };
            System.Windows.Automation.AutomationProperties.SetName(editor, L.T("Enter the corrected text"));
            Canvas.SetLeft(editor, topLeft.X - 4); Canvas.SetTop(editor, topLeft.Y - (height - bounds.Height * matrix.M11) / 2);
            editor.KeyDown += (_, e) => { if (e.Key == Key.Enter) { CloseEditor(true); e.Handled = true; } else if (e.Key == Key.Escape) { CloseEditor(false); e.Handled = true; } };
            editor.LostKeyboardFocus += (_, _) => CloseEditor(true);
            Host.Children.Add(editor); editor.Focus(); editor.SelectAll();
        }

        public void CloseEditor(bool commit)
        {
            var box = editor; if (box == null) return;
            editor = null; int word = editing; editing = -1;
            Host?.Children.Remove(box);
            if (commit && model != null && word >= 0 && word < model.Count)
            {
                model.SetOverride(word, box.Text);
                AutomationProperties.SetHelpText(this, model.GetText(false));
                SelectionChanged?.Invoke();
            }
            InvalidateVisual(); Focus();
        }

        public RenderTargetBitmap Render()
        {
            var target = new RenderTargetBitmap(Math.Max(1, (int)ActualWidth), Math.Max(1, (int)ActualHeight), 96, 96, PixelFormats.Pbgra32);
            target.Render(this); return target;
        }
    }
}
