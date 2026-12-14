using DesktopTools.Core;
using DesktopTools.Localization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace DesktopTools.UI;

internal sealed partial class MainWindow
{
    private string featureSettingsQuery = "";

    private void FeatureSettingsSearch()
    {
        var content = new StackPanel();
        var field = new Grid();
        var search = new TextBox { Text = featureSettingsQuery, FontSize = 14, Tag = "settings-feature-search",
            Padding = new Thickness(44, 8, 48, 8), MinHeight = 40 };
        System.Windows.Automation.AutomationProperties.SetName(search, L.T("Find feature settings"));
        field.Children.Add(search);
        var hint = Ui.Text(L.T("Search tools, options or shortcuts"), 14, muted: true);
        hint.Margin = new Thickness(46, 0, 15, 0);
        hint.IsHitTestVisible = false;
        field.Children.Add(hint);
        var searchIcon = Ui.Icon("Search", 18); searchIcon.HorizontalAlignment = HorizontalAlignment.Left;
        searchIcon.Margin = new Thickness(15, 0, 0, 0); searchIcon.IsHitTestVisible = false; field.Children.Add(searchIcon);
        var clearSearch = Ui.SearchClearButton(search); clearSearch.Tag = "search-clear-settings";
        field.Children.Add(clearSearch);
        content.Children.Add(field);
        var results = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
        content.Children.Add(results);
        content.Margin = new Thickness(0, 0, 0, 14);
        page.Children.Add(content);

        DashboardTool[] matches = [];
        SettingLink[] options = [];
        bool markdown = false;
        void OpenMarkdown() => MarkdownDefaultDialog.ChooseDefault(this);
        int previousState = 0; // 0: no query, 1: results, 2: empty
        void Render()
        {
            featureSettingsQuery = search.Text;
            string query = search.Text.Trim();
            hint.Visibility = query.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            results.Children.Clear();
            results.Visibility = query.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
            markdown = query.Length >= 2 && ("Markdown .md " + L.T("Default app for .md files") + " " + L.T("Text editor"))
                .Contains(query, StringComparison.CurrentCultureIgnoreCase);
            if (query.Length == 0) { previousState = 0; matches = []; options = []; return; }
            matches = DashboardTools().Where(tool => FeatureSearchText(tool).Contains(query,
                StringComparison.CurrentCultureIgnoreCase)).ToArray();
            static string LocalTitle(SettingLink link) => link.Route == "Feature:wheel" ? link.Title : L.T(link.Title);
            options = SearchableSettings().Where(link => link.Title.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                    LocalTitle(link).Contains(query, StringComparison.CurrentCultureIgnoreCase))
                .OrderBy(link => LocalTitle(link).Length).ToArray();
            foreach (var link in options)
            {
                string context = link.Route.StartsWith("Feature:", StringComparison.Ordinal)
                    ? L.T(FeatureSettingsSection(link.Route[8..])) : L.T(link.Route);
                var button = Ui.ActionButton("Settings", context == LocalTitle(link) ? context : context + "  ·  " + LocalTitle(link), () => OpenSetting(link));
                button.Tag = "option-" + link.Title;
                button.Margin = new Thickness(0, 3, 0, 3);
                results.Children.Add(button);
            }
            bool aiModels = MatchesAiModelsSearch(query);
            if (options.Length == 0 && matches.Length == 0 && !aiModels && !markdown)
            {
                var empty = Ui.SearchEmptyState(L.T("No feature settings found."), L.T("Try a different search."));
                empty.Tag = "search-empty-settings"; results.Children.Add(empty);
                if (previousState != 2) Motion.Transition(empty);
                previousState = 2;
                return;
            }
            if (markdown)
            {
                var defaults = Ui.ActionButton("File", L.T("Default app for .md files") + " · " + L.T("Windows Settings"), OpenMarkdown);
                defaults.Tag = "settings-markdown";
                results.Children.Add(defaults);
            }
            if (aiModels) results.Children.Add(AiModelsSearchResult());
            foreach (var tool in matches)
            {
                var item = tool;
                var button = Ui.Button(L.T("Feature settings") + ": " + L.T(tool.Title), () => Navigate(item.Settings));
                button.Tag = "settings-result-" + tool.Id;
                button.HorizontalContentAlignment = HorizontalAlignment.Stretch;
                button.MinHeight = 52;
                button.Padding = new Thickness(10, 7, 10, 7);
                button.Margin = new Thickness(0, 3, 0, 3);
                var row = new DockPanel();
                var arrow = Ui.Icon("Chevron", 15); DockPanel.SetDock(arrow, Dock.Right); row.Children.Add(arrow);
                var icon = Ui.Icon(tool.Icon, 20); icon.Margin = new Thickness(0, 0, 12, 0);
                DockPanel.SetDock(icon, Dock.Left); row.Children.Add(icon);
                var labels = new StackPanel();
                labels.Children.Add(Ui.Text(L.T(tool.Title), 13, true));
                labels.Children.Add(Ui.Text(L.T(tool.Group), 11, muted: true));
                row.Children.Add(labels);
                button.Content = row;
                results.Children.Add(button);
            }
            if (previousState != 1) Motion.Transition(results);
            previousState = 1;
        }
        search.TextChanged += (_, _) => Render();
        search.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) { search.Clear(); e.Handled = true; }
            else if (e.Key == Key.Enter && matches.FirstOrDefault(tool =>
                L.T(tool.Title).Equals(search.Text.Trim(), StringComparison.CurrentCultureIgnoreCase)) is { } exact)
            {
                e.Handled = true;
                Navigate(exact.Settings);
            }
            else if (e.Key == Key.Enter && options.Length > 0) { e.Handled = true; OpenSetting(options[0]); }
            else if (e.Key == Key.Enter && markdown) { e.Handled = true; OpenMarkdown(); }
            else if (e.Key == Key.Enter && matches.Length > 0)
            {
                Navigate(matches[0].Settings); e.Handled = true;
            }
            else if (e.Key == Key.Enter && MatchesAiModelsSearch(search.Text.Trim()) && search.Text.Trim().Length > 0)
            {
                settingsTab = AiModelsTab; featureSettingsQuery = ""; Navigate("Settings"); e.Handled = true;
            }
        };
        Render();
    }

    private string FeatureSearchText(DashboardTool tool)
    {
        var shortcuts = FeatureShortcutCatalog.All.Where(entry => entry.FeatureId == tool.Id)
            .SelectMany(entry => new[] { entry.Title, L.T(entry.Title), entry.Read(controller.Settings) });
        return string.Join(" ", new[] { tool.Title, L.T(tool.Title), tool.Group, L.T(tool.Group),
            tool.Detail, L.T(tool.Detail), FeatureSettingsSection(tool.Id), L.T(FeatureSettingsSection(tool.Id)) }
            .Concat(shortcuts));
    }
}
