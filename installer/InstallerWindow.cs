using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using DesktopTools.Updates;
using DesktopTools.Localization;

namespace DesktopTools.Installer;

internal sealed partial class InstallerWindow : Window
{
    private static readonly Brush BackgroundBrush = Brush("#141414");
    private static readonly Brush RailBrush = new LinearGradientBrush(Color("#222224"), Color("#141414"), 90);
    private readonly Brush CardBrush = Brush("#242426");
    private readonly Brush StrokeBrush = Brush("#22FFFFFF");
    private readonly Brush TextBrush = Brush("#F3F4F6");
    private readonly Brush MutedBrush = Brush("#B8B8BE");
    private readonly Brush AccentBrush = Brush("#F5F5F6");
    private readonly Brush AccentHoverBrush = Brush("#FFFFFF");
    private readonly Brush AccentSoftBrush = Brush("#D8D8DE");
    private readonly Brush AccentInkBrush = Brush("#111112");
    private readonly Brush FaintBrush = Brush("#A2A2AA");
    private readonly Brush AccentGradientBrush = new LinearGradientBrush(Color("#F4F4F6"), Color("#D8D9DE"), new Point(0, 0), new Point(0, 1));
    private readonly bool festive;
    private readonly bool uninstall;
    private readonly bool automaticUpdate;
    private readonly Program.SetupMode setupMode;
    private TextBlock headline = null!;
    private TextBlock taskLead = null!;
    private TextBlock status = null!;
    private TextBlock statusHint = null!;
    private Border progressTrack = null!;
    private Border progressFill = null!;
    private Button primary = null!;
    private Button cancel = null!;
    private Button? browse;
    private Button? repair;
    private Button? remove;
    private Button? moreOptions;
    private Border? advancedOptions;
    private Button? downgrade;
    private Border? downgradeOptions;
    private Button? githubUpdate;
    private Button? languageChoice;
    private Popup? languageMenu;
    private CheckBox launch = null!;
    private RadioButton? keepData;
    private RadioButton? deleteData;
    private readonly CancellationTokenSource lifetime = new();
    private readonly Func<CancellationToken, Task<GitHubRelease?>> latestCheck;
    private readonly string? displayedInstalledVersion;
    private readonly string displayedSetupVersion;
    private GitHubRelease? latestRelease;
    private string selectedInstallDir;
    private bool busy;
    private bool cancellableBusy;
    private bool finished;
    private bool closed;
    private bool shellConfigured;
    private int progressValue;
    private FrameworkElement? animatedRail;
    private FrameworkElement? animatedCaption;
    private FrameworkElement? animatedContent;
    private FrameworkElement? animatedFooter;

    internal InstallerWindow(bool uninstall) : this(uninstall, false) { }

    internal InstallerWindow(bool uninstall, bool automaticUpdate) : this(uninstall, automaticUpdate, null, null, null, null) { }

    internal InstallerWindow(bool uninstall, bool automaticUpdate, Program.SetupMode? modeOverride,
        string? installedVersionOverride, string? setupVersionOverride,
        Func<CancellationToken, Task<GitHubRelease?>>? latestCheckOverride, Func<bool>? runtimeCheckOverride = null)
    {
        this.uninstall = uninstall;
        festive = !uninstall && !SystemParameters.HighContrast && Presentation.WinterBackdrop.Season(DateTime.Now);
        if (festive)
        {
            CardBrush = Brush("#131E2C");
            TextBrush = Brush("#C5D1DE");
            MutedBrush = Brush("#9AAFC4");
            StrokeBrush = Brush("#263956");
            FaintBrush = Brush("#92A6BD");
            AccentBrush = Brush("#A0BBD4");
            AccentHoverBrush = Brush("#B1C9E0");
            AccentSoftBrush = Brush("#7896B4");
            AccentInkBrush = Brush("#081523");
            AccentGradientBrush = new LinearGradientBrush(Color("#A1BCD6"), Color("#849FBB"), 90);
        }
        this.automaticUpdate = automaticUpdate;
        displayedInstalledVersion = installedVersionOverride ?? Program.InstalledVersion;
        displayedSetupVersion = setupVersionOverride ?? Program.Version;
        setupMode = uninstall ? Program.SetupMode.Maintenance : modeOverride ?? Program.DecideSetupMode(displayedInstalledVersion, displayedSetupVersion);
        latestCheck = latestCheckOverride ?? FetchLatestReleaseAsync;
        runtimeCheck = runtimeCheckOverride ?? RecordingRuntime.IsAvailable;
        selectedInstallDir = Program.InstallDir;
        L.Use(L.SystemLanguage());
        Title = L.T(uninstall ? "Remove DesktopTools" : "DesktopTools Setup");
        Icon = BitmapFrame.Create(new Uri("pack://application:,,,/DesktopTools.Installer;component/Assets/DesktopTools.ico"));
        BuildLayout();
        PreviewMouseLeftButtonDown += (_, e) =>
        {
            if (e.GetPosition(this).Y > 64 || IsInteractive(e.OriginalSource as DependencyObject)) return;
            DragMove(); e.Handled = true;
        };
        Activated += (_, _) => { if (!busy) RefreshRuntime(); };
        Closing += (_, e) =>
        {
            if (busy && !cancellableBusy) { e.Cancel = true; return; }
            if (languageMenu is not null) languageMenu.IsOpen = false;
            closed = true;
            lifetime.Cancel();
        };
        Loaded += async (_, _) =>
        {
            DesktopTools.Presentation.WindowDismissal.Attach(this, () => SystemParameters.ClientAreaAnimation && !SystemParameters.HighContrast);
            if (primary.IsVisible) primary.Focus(); else githubUpdate?.Focus();
            AnimateLayout();
            if (!uninstall)
            {
                if (automaticUpdate) await ExecuteAsync(forceLocal: true);
                else await CheckLatestAsync();
            }
        };
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape && !busy) { Close(); e.Handled = true; } };
    }

    private async Task CheckLatestAsync()
    {
        if (checkingLatest || busy || finished || closed) return;
        checkingLatest = true;
        SetStatus("Checking GitHub for updates…");
        if (githubUpdate is not null) githubUpdate.IsEnabled = false;
        try
        {
            GitHubRelease? release = await latestCheck(lifetime.Token);
            if (busy || finished || closed) return;
            latestRelease = release is not null && GitHubReleaseClient.IsNewer(release.Version, displayedSetupVersion)
                && (displayedInstalledVersion is null || GitHubReleaseClient.IsNewer(release.Version, displayedInstalledVersion)) ? release : null;
            if (latestRelease is not null)
            {
                SetStatus(L.F($"Version {latestRelease.Version} is available on GitHub"));
                statusHint.Text = L.T("Download is checksum-verified before the newer setup opens.");
                if (githubUpdate is not null)
                {
                    githubUpdate.Visibility = Visibility.Visible;
                    updateDescription!.Text = L.F($"Download version {latestRelease.Version} from GitHub. Your saved data is kept.");
                    if (advancedOptions is not null) advancedOptions.Visibility = Visibility.Visible;
                }
            }
            else
            {
                SetStatus("No newer public release found");
                statusHint.Text = L.T(setupMode == Program.SetupMode.OlderSetup
                    ? "To install this older version, open Advanced options. Your notes and settings will be kept."
                    : "You're ready to continue with this setup.");
                if (updateDescription is not null && setupMode != Program.SetupMode.Update)
                    updateDescription.Text = L.T("No newer public release found. Select to check again.");
                if (setupMode == Program.SetupMode.Install && githubUpdate is not null) githubUpdate.Visibility = Visibility.Collapsed;
            }
        }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
        catch (Exception ex)
        {
            if (busy || finished || closed) return;
            SetStatus("Could not check GitHub");
            statusHint.Text = L.T("You can continue with local maintenance. ") + ex.Message;
            if (updateDescription is not null) updateDescription.Text = L.T("Couldn't reach GitHub. Select to try again.");
        }
        finally { checkingLatest = false; if (!busy && !closed) RestoreActionState(); }
    }

    private static async Task<GitHubRelease?> FetchLatestReleaseAsync(CancellationToken cancellationToken)
    {
        using var client = new GitHubReleaseClient();
        return await client.GetLatestAsync(cancellationToken);
    }

    private async Task DownloadUpdateAsync()
    {
        if (busy || finished || closed || latestRelease is null) return;
        SetBusy(cancellable: true);
        try
        {
            SetStatus("Downloading verified update…"); SetProgress(3);
            var progress = new Progress<double>(value => SetProgress((int)Math.Round(value * 100)));
            string directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DesktopTools", "Updates");
            using var client = new GitHubReleaseClient();
            string installer = await client.DownloadInstallerAsync(latestRelease, directory, progress, lifetime.Token);
            Process.Start(new ProcessStartInfo(installer) { UseShellExecute = true });
            finished = true;
            Close();
        }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { Close(); }
        catch (Exception ex)
        {
            SetStatus("Could not download the update"); statusHint.Text = ex.Message; SetProgress(0);
            MessageBox.Show(this, ex.Message, Title, MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            busy = cancellableBusy = false;
            if (!finished && !closed) RestoreActionState();
        }
    }

    private void StartBundledUninstall()
    {
        if (busy || finished || closed) return;
        try
        {
            Program.StartBundledUninstall();
            Close();
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, Title, MessageBoxButton.OK, MessageBoxImage.Error); }
    }

    private void ShowCompletion(bool deleteManagedData, string? languageWarning)
    {
        SetProgress(100);
        headline.Text = L.T(uninstall ? "DesktopTools removed" : "You're all set");
        taskLead.Visibility = Visibility.Collapsed;
        // The description normally supplies the space above the location card.
        headline.Margin = new Thickness(0, 0, 0, 18);
        if (browse is not null) browse.Visibility = Visibility.Collapsed;
        if (keepData?.Parent is FrameworkElement choices) choices.Visibility = Visibility.Collapsed;
        if (animatedContent is ScrollViewer scroll) scroll.ScrollToTop();
        AnimateStateChange(headline);
        SetStatus(uninstall ? "Removal complete" : "Installation complete");
        statusHint.Text = L.T(uninstall ? (deleteManagedData ? "DesktopTools-managed data was deleted. Original external media was preserved." : "Your settings and notes were kept.")
            : runtimeCheck() ? "DesktopTools is ready to use." : "App installed. Complete the Microsoft runtime step above to enable screen recording.");
        if (languageWarning is not null) statusHint.Text += "\n" + languageWarning;
        finished = true; cancel.Visibility = Visibility.Collapsed; launch.Visibility = Visibility.Collapsed;
        primary.Content = L.T("Close");
        primary.Visibility = Visibility.Visible;
        if (advancedOptions is not null) advancedOptions.Visibility = Visibility.Collapsed;
        if (downgradeOptions is not null) downgradeOptions.Visibility = Visibility.Collapsed;
        if (githubUpdate is not null) githubUpdate.Visibility = Visibility.Collapsed;
        if (moreOptions is not null) moreOptions.Visibility = Visibility.Collapsed;
    }

    private async Task ExecuteAsync(bool forceLocal = false, bool allowDowngrade = false)
    {
        if (busy || closed) return;
        if (finished) { Close(); return; }
        if (!uninstall && !forceLocal && setupMode is Program.SetupMode.Maintenance or Program.SetupMode.OlderSetup)
        {
            await DownloadUpdateAsync();
            return;
        }
        if (!uninstall && setupMode == Program.SetupMode.OlderSetup && !allowDowngrade)
            throw new InvalidOperationException(L.T("This setup cannot downgrade DesktopTools. Download a matching or newer setup to repair it."));
        bool deleteManagedData = uninstall && deleteData?.IsChecked == true;
        if (deleteManagedData && MessageBox.Show(this,
            L.T("Delete all DesktopTools-managed settings, notes, and cached update files? Original media outside DesktopTools will remain untouched."),
            L.T("Delete DesktopTools data"), MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        string installDir = selectedInstallDir;
        SetBusy(cancellable: false);
        statusHint.Text = L.T("This may take a moment."); SetProgress(5);
        var reporter = new Progress<(int, string)>(report =>
        {
            SetProgress(report.Item1);
            SetStatus(report.Item2);
        });
        string? languageWarning = null;
        try
        {
            if (uninstall) await Task.Run(() => Program.Remove(reporter, deleteManagedData));
            else await Task.Run(() => Program.Install(installDir, reporter, allowDowngrade));
            if (!uninstall && setupMode == Program.SetupMode.Install)
            {
                try { Program.SaveInitialLanguage(L.Language); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                { languageWarning = L.T("The app was installed, but its initial language could not be saved: ") + ex.Message; }
            }
            ShowCompletion(deleteManagedData, languageWarning);
            if (!uninstall && launch.IsChecked == true)
            {
                try
                {
                    var start = new ProcessStartInfo(System.IO.Path.Combine(installDir, "DesktopTools.exe"))
                    { WorkingDirectory = installDir, UseShellExecute = true };
                    if (automaticUpdate || setupMode == Program.SetupMode.Update) start.ArgumentList.Add("--updated");
                    else if (setupMode == Program.SetupMode.Install) start.ArgumentList.Add("--setup");
                    Process.Start(start);
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, L.T("DesktopTools was installed, but could not be launched: ") + ex.Message,
                        Title, MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            }
        }
        catch (Exception ex)
        {
            SetStatus(L.T("Could not complete ") + L.T(uninstall ? "removal" : "setup"));
            statusHint.Text = ex.Message; SetProgress(0);
            MessageBox.Show(this, ex.Message, Title, MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            busy = cancellableBusy = false;
            if (!closed) RestoreActionState();
        }
    }

    private Button CreateMoreOptionsButton()
    {
        return CreateRailAdvancedButton(() =>
        {
            if (!busy && !finished && !closed && advancedOptions is not null)
            {
                advancedOptions.Visibility = advancedOptions.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
                if (advancedOptions.Visibility == Visibility.Visible)
                {
                    AnimateStateChange(advancedOptions);
                }
            }
        });
    }

    private Button CreateAdvancedOptionsLink()
    {
        return CreateRailAdvancedButton(() =>
        {
            if (!busy && !finished && !closed && downgradeOptions is not null)
            {
                downgradeOptions.Visibility = downgradeOptions.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
                if (downgradeOptions.Visibility == Visibility.Visible)
                {
                    AnimateStateChange(downgradeOptions);
                }
            }
        });
    }

    private Button CreateRailAdvancedButton(Action action)
    {
        var link = Button("Advanced options", false, action, double.NaN);
        link.Tag = "installer-advanced";
        link.MinHeight = 34;
        link.Height = double.NaN;
        link.HorizontalAlignment = HorizontalAlignment.Stretch;
        link.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        var row = new Grid { Margin = new Thickness(12, 0, 11, 0) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(24) });
        row.ColumnDefinitions.Add(new ColumnDefinition());
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.Children.Add(FluentIcon("settings", AccentBrush, 16));
        var label = Text("Advanced options", 12, FontWeights.SemiBold, TextBrush);
        Grid.SetColumn(label, 1); row.Children.Add(label);
        var arrow = FluentIcon("chevron_right", MutedBrush, 14);
        Grid.SetColumn(arrow, 2); row.Children.Add(arrow);
        link.Content = row;
        AutomationProperties.SetName(link, L.T("Advanced options"));
        return link;
    }

    private void SetBusy(bool cancellable)
    {
        busy = true;
        cancellableBusy = cancellable;
        if (languageMenu is not null) languageMenu.IsOpen = false;
        if (languageChoice is not null) languageChoice.IsEnabled = false;
        primary.IsEnabled = cancel.IsEnabled = false;
        launch.IsEnabled = false;
        if (keepData != null) keepData.IsEnabled = false;
        if (deleteData != null) deleteData.IsEnabled = false;
        if (browse is not null) browse.IsEnabled = false;
        if (repair is not null) repair.IsEnabled = false;
        if (remove is not null) remove.IsEnabled = false;
        if (moreOptions is not null) moreOptions.IsEnabled = false;
        if (advancedOptions is not null) advancedOptions.IsEnabled = false;
        if (downgradeOptions is not null) downgradeOptions.IsEnabled = false;
        if (downgrade is not null) downgrade.IsEnabled = false;
        if (githubUpdate is not null) githubUpdate.IsEnabled = false;
        if (runtimeDownload is not null) runtimeDownload.IsEnabled = false;
        if (runtimeRecheck is not null) runtimeRecheck.IsEnabled = false;
        progressTrack.Visibility = Visibility.Visible;
        UpdateSteps();
    }

    private void RestoreActionState()
    {
        if (languageChoice is not null) languageChoice.IsEnabled = !finished;
        cancel.IsEnabled = !finished;
        launch.IsEnabled = !finished;
        if (keepData != null) keepData.IsEnabled = !finished;
        if (deleteData != null) deleteData.IsEnabled = !finished;
        primary.IsEnabled = finished || setupMode != Program.SetupMode.OlderSetup || latestRelease is not null;
        if (browse is not null) browse.IsEnabled = !finished;
        if (repair is not null) repair.IsEnabled = !finished && setupMode != Program.SetupMode.OlderSetup;
        if (remove is not null) remove.IsEnabled = !finished;
        if (moreOptions is not null) moreOptions.IsEnabled = !finished;
        if (advancedOptions is not null) advancedOptions.IsEnabled = !finished;
        if (downgradeOptions is not null) downgradeOptions.IsEnabled = !finished;
        if (downgrade is not null) downgrade.IsEnabled = !finished;
        if (githubUpdate is not null) githubUpdate.IsEnabled = !finished && !checkingLatest;
        if (runtimeDownload is not null) runtimeDownload.IsEnabled = true;
        if (runtimeRecheck is not null) runtimeRecheck.IsEnabled = true;
        UpdateSteps();
    }

    private void ChooseFolder(TextBlock path)
    {
        var dialog = new OpenFolderDialog { Title = L.T("Choose where to install DesktopTools"), InitialDirectory = selectedInstallDir };
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            selectedInstallDir = Program.ValidatePath(dialog.FolderName);
            path.Text = selectedInstallDir;
            path.ToolTip = selectedInstallDir;
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or System.IO.IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            MessageBox.Show(this, ex.Message, Title, MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private static bool IsInteractive(DependencyObject? source)
    {
        for (DependencyObject? node = source; node is not null;
             node = node is Visual ? VisualTreeHelper.GetParent(node) : LogicalTreeHelper.GetParent(node))
            if (node is ButtonBase or TextBoxBase or ComboBox) return true;
        return false;
    }

    private void SetProgress(int value) { progressValue = Math.Clamp(value, 0, 100); UpdateProgress(); }

    private void UpdateProgress()
    {
        var fill = (ScaleTransform)progressFill.RenderTransform;
        double target = progressValue / 100d;
        double current = fill.ScaleX;
        fill.BeginAnimation(ScaleTransform.ScaleXProperty, null);
        fill.ScaleX = target;
        if (!SystemParameters.ClientAreaAnimation || SystemParameters.HighContrast || !IsLoaded || target <= current) return;
        fill.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation
        {
            From = current, To = target, FillBehavior = FillBehavior.Stop,
            Duration = TimeSpan.FromMilliseconds(180),
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        }, HandoffBehavior.SnapshotAndReplace);
    }

    private void SetStatus(string value)
    {
        if (string.Equals(status.Text, value, StringComparison.Ordinal)) return;
        status.Text = L.T(value);
        AnimateStateChange(status);
    }

    private void AnimateLayout()
    {
        if (!SystemParameters.ClientAreaAnimation || SystemParameters.HighContrast) return;
        if (Content is FrameworkElement root) AnimateStateChange(root);
    }

    private static void AnimateStateChange(FrameworkElement element)
    {
        if (!SystemParameters.ClientAreaAnimation || SystemParameters.HighContrast) return;
        if (element.Opacity < .999) return;
        element.BeginAnimation(OpacityProperty, new DoubleAnimation(.38, 1, TimeSpan.FromMilliseconds(230))
        {
            FillBehavior = FillBehavior.Stop,
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseInOut }
        }, HandoffBehavior.SnapshotAndReplace);
    }

    private static TextBlock Text(string value, double size, FontWeight weight, Brush color, Thickness? margin = null)
        => new() { Text = L.T(value), FontSize = size, FontWeight = weight, Foreground = color, TextWrapping = TextWrapping.Wrap, Margin = margin ?? new Thickness(0), VerticalAlignment = VerticalAlignment.Center };

    private static readonly Style ButtonFocus = (Style)System.Windows.Markup.XamlReader.Parse("""
        <Style xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" TargetType="Control">
          <Setter Property="Template"><Setter.Value><ControlTemplate TargetType="Control">
            <Border CornerRadius="14" Margin="-2" BorderBrush="#A8ABB4" BorderThickness="1" IsHitTestVisible="False"/>
          </ControlTemplate></Setter.Value></Setter>
        </Style>
        """);

    private Button Button(string label, bool accent, Action action, double width)
    {
        var button = new Button
        {
            Content = L.T(label), Width = width, Height = 38, FontSize = 13, FontWeight = FontWeights.SemiBold,
            FocusVisualStyle = ButtonFocus,
            Foreground = accent ? AccentInkBrush : TextBrush,
            Background = accent ? AccentGradientBrush : CardBrush,
            BorderBrush = Brushes.Transparent,
            BorderThickness = new Thickness(0), Cursor = Cursors.Hand
        };
        var border = new FrameworkElementFactory(typeof(Border));
        border.Name = "ButtonSurface";
        border.SetValue(Border.CornerRadiusProperty, new CornerRadius(12));
        border.SetValue(Border.BorderThicknessProperty, new Thickness(0));
        border.SetBinding(Border.BorderBrushProperty, new System.Windows.Data.Binding(nameof(System.Windows.Controls.Button.BorderBrush)) { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent) });
        border.SetBinding(Border.BackgroundProperty, new System.Windows.Data.Binding(nameof(System.Windows.Controls.Button.Background)) { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent) });
        var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
        presenter.SetBinding(ContentPresenter.HorizontalAlignmentProperty, new System.Windows.Data.Binding(nameof(System.Windows.Controls.Button.HorizontalContentAlignment)) { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent) });
        presenter.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
        presenter.SetBinding(FrameworkElement.MarginProperty, new System.Windows.Data.Binding(nameof(System.Windows.Controls.Button.Padding)) { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent) });
        border.AppendChild(presenter);
        var template = new ControlTemplate(typeof(Button)) { VisualTree = border };
        var pressScale = new ScaleTransform();
        button.RenderTransformOrigin = new Point(.5, .5);
        button.RenderTransform = pressScale;
        button.IsMouseCaptureWithinChanged += (_, _) => PressFeedback();
        button.IsKeyboardFocusWithinChanged += (_, _) => PressFeedback();
        button.PreviewKeyDown += (_, e) => { if (e.Key == Key.Space) PressFeedback(true); };
        button.PreviewKeyUp += (_, e) => { if (e.Key == Key.Space) PressFeedback(); };
        void PressFeedback(bool space = false)
        {
            bool animate = SystemParameters.ClientAreaAnimation && !SystemParameters.HighContrast;
            bool down = space || button.IsMouseCaptureWithin;
            double target = animate && down ? .97 : 1;
            foreach (var axis in new[] { ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty })
            {
                double current = (double)pressScale.GetValue(axis);
                pressScale.BeginAnimation(axis, null);
                pressScale.SetValue(axis, target);
                if (animate && Math.Abs(target - current) > .001)
                    pressScale.BeginAnimation(axis, new DoubleAnimation(current, target, TimeSpan.FromMilliseconds(down ? 100 : 160))
                    { FillBehavior = FillBehavior.Stop, EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
            }
        }
        var disabled = new Trigger { Property = IsEnabledProperty, Value = false };
        disabled.Setters.Add(new Setter(OpacityProperty, 0.45));
        template.Triggers.Add(disabled);
        button.Template = template;
        button.HorizontalContentAlignment = HorizontalAlignment.Center;
        button.Click += (_, _) => action();
        void Transition(Brush target)
        {
            var color = ((SolidColorBrush)target).Color;
            var current = button.Background as SolidColorBrush;
            var animated = new SolidColorBrush(current?.Color ?? color);
            button.Background = animated;
            if (!SystemParameters.ClientAreaAnimation || SystemParameters.HighContrast) animated.Color = color;
            else animated.BeginAnimation(SolidColorBrush.ColorProperty, new ColorAnimation(color, TimeSpan.FromMilliseconds(140)));
        }
        if (accent)
        {
            var glow = new System.Windows.Media.Effects.DropShadowEffect { Color = Color(festive ? "#6794C1" : "#FFFFFF"), BlurRadius = 18, ShadowDepth = 0, Opacity = .12 };
            if (!SystemParameters.HighContrast) button.Effect = glow;
            void Glow(double target)
            {
                if (!SystemParameters.ClientAreaAnimation) glow.Opacity = target;
                else glow.BeginAnimation(System.Windows.Media.Effects.DropShadowEffect.OpacityProperty, new DoubleAnimation(target, TimeSpan.FromMilliseconds(160)));
            }
            button.MouseEnter += (_, _) => { if (button.IsEnabled) Glow(.28); };
            button.MouseLeave += (_, _) => Glow(.12);
            button.IsEnabledChanged += (_, _) => glow.Opacity = button.IsEnabled ? .12 : 0;
        }
        else
        {
            Brush? resting = null;
            button.MouseEnter += (_, _) =>
            {
                if (!button.IsEnabled || button.Background is not SolidColorBrush) return;
                resting = button.Background;
                Transition(Brush(festive ? "#24364B" : "#343438"));
            };
            button.MouseLeave += (_, _) => { if (resting != null) Transition(resting); resting = null; };
        }
        return button;
    }
    private static Brush Brush(string value) => new SolidColorBrush(Color(value));
    private static Color Color(string value) => (Color)ColorConverter.ConvertFromString(value);
}

internal sealed class BackgroundUpdateWindow : Window
{
    private TextBlock status = null!;
    private readonly Border fill;
    private readonly Border track;
    private int currentPercent;

    internal IProgress<(int, string)> Progress { get; }

    internal BackgroundUpdateWindow()
    {
        Width = 448;
        SizeToContent = SizeToContent.Height;
        FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowActivated = false;
        ShowInTaskbar = false;
        Topmost = true;
        IsHitTestVisible = false;
        SourceInitialized += (_, _) =>
        {
            nint handle = new WindowInteropHelper(this).Handle;
            // Continue the app notification's privacy and non-activating, click-through behavior.
            long styles = GetWindowLongPtr(handle, -20).ToInt64();
            SetWindowLongPtr(handle, -20, new nint(styles | 0x08000000 | 0x80 | 0x20));
            SetWindowDisplayAffinity(handle, ReadNotificationHidden() ? 0x11u : 0u);
        };
        var surface = new Border
        {
            Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#141416")),
            BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#2A2A2E")),
            BorderThickness = new Thickness(0),
            CornerRadius = new CornerRadius(18),
            Padding = new Thickness(18, 14, 18, 14)
        };
        var stack = new StackPanel();
        var title = new StackPanel { Orientation = Orientation.Horizontal };
        title.Children.Add(new Image
        {
            Source = new BitmapImage(new Uri("pack://application:,,,/DesktopTools.Installer;component/Assets/Icons/AppIcon.png")),
            Width = 22,
            Height = 22,
            Margin = new Thickness(0, 0, 9, 0)
        });
        title.Children.Add(new TextBlock { Text = "Updating DesktopTools", Foreground = Brushes.White, FontSize = 14, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
        stack.Children.Add(title);
        status = new TextBlock { Text = L.T("Preparing installation…"), TextWrapping = TextWrapping.Wrap, Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#B8B8BE")), FontSize = 12, Margin = new Thickness(0, 7, 0, 12) };
        stack.Children.Add(status);
        track = new Border { Height = 4, Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#26262A")), CornerRadius = new CornerRadius(2), ClipToBounds = true };
        fill = new Border { Width = 0, Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#E4E6EC")), CornerRadius = new CornerRadius(2), HorizontalAlignment = HorizontalAlignment.Left };
        track.Child = fill;
        stack.Children.Add(track);
        surface.Child = stack;
        Content = surface;
        Loaded += (_, _) =>
        {
            DesktopTools.Presentation.WindowDismissal.Attach(this, () => SystemParameters.ClientAreaAnimation && !SystemParameters.HighContrast);
            Rect work = SystemParameters.WorkArea;
            Left = work.Left + (work.Width - Width) / 2;
            Top = work.Top + 18;
        };
        track.SizeChanged += (_, _) => UpdateProgress(currentPercent, status.Text);
        Progress = new DispatcherProgress(this);
    }

    private void UpdateProgress(int percent, string text)
    {
        currentPercent = Math.Clamp(percent, 0, 100);
        status.Text = text;
        fill.Width = Math.Max(0, track.ActualWidth * currentPercent / 100d);
    }

    private static bool ReadNotificationHidden()
    {
        string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DesktopTools", "settings.json");
        try
        {
            if (File.Exists(path) && new FileInfo(path).Length <= 1024 * 1024)
                return NotificationHiddenFromJson(File.ReadAllText(path));
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        return true;
    }

    internal static bool NotificationHiddenFromJson(string json)
    {
        try
        {
            var settings = JsonSerializer.Deserialize<NotificationPrivacy>(json, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
            if (settings?.CaptureVisibilityOverrides?.TryGetValue("Notifications", out bool hidden) == true) return hidden;
            return settings?.VisibleCaptureFeatures?.Contains("Notifications") != true;
        }
        catch (JsonException) { return true; }
    }

    private sealed class NotificationPrivacy
    {
        public Dictionary<string, bool>? CaptureVisibilityOverrides { get; set; }
        public string[]? VisibleCaptureFeatures { get; set; }
    }

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static extern nint GetWindowLongPtr(nint window, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    private static extern nint SetWindowLongPtr(nint window, int index, nint value);
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowDisplayAffinity(nint window, uint affinity);

    private sealed class DispatcherProgress(BackgroundUpdateWindow owner) : IProgress<(int, string)>
    {
        public void Report((int, string) value) => owner.Dispatcher.BeginInvoke(() => owner.UpdateProgress(value.Item1, value.Item2));
    }
}
