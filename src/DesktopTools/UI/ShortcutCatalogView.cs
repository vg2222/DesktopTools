using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;
using DesktopTools.Core;
using DesktopTools.Localization;

namespace DesktopTools.UI;

internal static class ShortcutCatalogView
{
    internal static Border? AvailabilityNotice(AppController controller, Action refresh)
    {
        if (controller.UnavailableShortcuts.Count == 0) return null;
        var content = new StackPanel();
        content.Children.Add(Ui.Text(L.T("Some shortcuts could not start"), 15, true));
        var explanation = Ui.Text(L.T("The other shortcuts still work. Close any app using these keys, then retry, or choose different keys below."), 12, muted: true);
        explanation.Margin = new Thickness(0, 6, 0, 8);
        content.Children.Add(explanation);
        foreach (var failure in controller.UnavailableShortcuts)
        {
            var entry = FeatureShortcutCatalog.All.FirstOrDefault(item => item.Action == failure.Key);
            string name = entry is null ? failure.Key : L.T(entry.Title);
            string gesture = entry?.Read(controller.Settings) ?? "";
            content.Children.Add(Ui.Text($"{name} · {gesture}", 12));
        }
        var retry = Ui.Button(L.T("Retry shortcuts"), () => { controller.RetryShortcuts(); refresh(); });
        retry.Content = Ui.IconLabel("Refresh", L.T("Retry shortcuts"), 16, textSize: 13);
        retry.Margin = new Thickness(0, 12, 0, 0);
        retry.HorizontalAlignment = HorizontalAlignment.Left;
        content.Children.Add(retry);
        return Ui.Card(content, 16);
    }

    internal static Grid Row(AppController controller, FeatureShortcutCatalog.Entry entry, Action? refreshPage = null)
    {
        var controls = new StackPanel { Orientation = Orientation.Horizontal };
        var change = Ui.Button(L.T("Change shortcut"), () => { });
        change.Padding = new Thickness(10, 5, 6, 5); change.MinWidth = 214; change.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        AutomationProperties.SetName(change, L.T("Change shortcut") + ": " + L.T(entry.Title));
        void Refresh()
        {
            string value = entry.Read(controller.Settings);
            // Fixed-width button: icon on the left, key caps right-aligned so every row lines up.
            var label = new DockPanel { LastChildFill = true };
            var icon = Ui.Icon("Pen", 14); icon.Margin = new Thickness(0, 0, 12, 0); icon.VerticalAlignment = VerticalAlignment.Center; DockPanel.SetDock(icon, Dock.Left); label.Children.Add(icon);
            FrameworkElement keys = string.IsNullOrWhiteSpace(value) ? Ui.Text(L.T("Unassigned"), 12, muted: true) : Ui.Shortcut(value);
            keys.HorizontalAlignment = HorizontalAlignment.Right; label.Children.Add(keys);
            change.Content = label;
            Ui.Tip(change, L.T("Record shortcut") + " · " + L.T(entry.Title) + (value.Length > 0 ? "\n" + value : ""));
        }
        change.Click += (_, _) => { controller.RecordFeatureShortcut(entry); Refresh(); refreshPage?.Invoke(); };
        Refresh(); controls.Children.Add(change);
        CheckBox? toggle = null;
        bool updating = false;
        toggle = Ui.Toggle(FeatureShortcutCatalog.IsEnabled(controller.Settings, entry), enabled =>
        {
            if (updating) return;
            if (!controller.SetFeatureShortcutEnabled(entry, enabled))
            {
                updating = true; toggle!.IsChecked = FeatureShortcutCatalog.IsEnabled(controller.Settings, entry); updating = false;
            }
            Refresh();
            refreshPage?.Invoke();
        });
        toggle.Margin = new Thickness(8, 0, 0, 0);
        toggle.Tag = "shortcut-enabled-" + entry.Action;
        AutomationProperties.SetName(toggle, L.T("Enable shortcut") + ": " + L.T(entry.Title));
        var shortcutSwitch = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        toggle.Margin = new Thickness(16, 0, 0, 0);
        Ui.Tip(toggle, L.T("Enable shortcut"));
        shortcutSwitch.Children.Add(toggle);
        controls.Children.Add(shortcutSwitch);
        string description = entry.Optional ? "Optional · turn on to use from any app." : "Default · available while DesktopTools is running.";
        var row = Ui.Row(L.T(entry.Title), L.T(description), controls);
        void RefreshAvailability()
        {
            bool available = FeatureAvailability.IsAvailable(controller.Settings, entry.FeatureId);
            toggle.IsEnabled = available;
            AutomationProperties.SetHelpText(toggle, available ? "" : L.T("Enable the tool to use its shortcut."));
            if (!available) Ui.Tip(shortcutSwitch, L.T("Enable the tool to use its shortcut."));
            else shortcutSwitch.ClearValue(FrameworkElement.ToolTipProperty);
        }
        void OnLoaded(object sender, RoutedEventArgs args) { RefreshAvailability(); controller.SettingsChanged += RefreshAvailability; }
        void OnUnloaded(object sender, RoutedEventArgs args) => controller.SettingsChanged -= RefreshAvailability;
        row.Loaded += OnLoaded;
        row.Unloaded += OnUnloaded;
        RefreshAvailability();
        var reset = new MenuItem { Header = L.T("Restore default"), Icon = Ui.Icon("Refresh", 15) };
        reset.Click += (_, _) =>
        {
            if (!controller.UpdateSettings(s =>
            {
                entry.Write(s, entry.DefaultGesture);
                FeatureShortcutCatalog.SetEnabled(s, entry, !entry.Optional);
            })) return;
            updating = true;
            toggle.IsChecked = FeatureShortcutCatalog.IsEnabled(controller.Settings, entry);
            updating = false;
            Refresh();
            refreshPage?.Invoke();
        };
        row.ContextMenu = new ContextMenu();
        row.ContextMenu.Items.Add(reset);
        row.Tag = "feature-shortcut-row";
        return row;
    }
}
