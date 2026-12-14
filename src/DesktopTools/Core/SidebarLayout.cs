namespace DesktopTools.Core;

internal static class SidebarLayout
{
    // Divider IDs are transient drag handles. Only their positions are serialized.
    internal static bool IsDivider(string id) => id.StartsWith("Divider:", StringComparison.Ordinal);

    internal static List<string> Rows(AppSettings settings)
    {
        var rows = new List<string>();
        int divider = 0;
        for (int i = 0; i <= settings.SidebarPages.Length; i++)
        {
            while (divider < settings.SidebarDividers.Length && settings.SidebarDividers[divider] == i)
                rows.Add($"Divider:{divider++}");
            if (i < settings.SidebarPages.Length) rows.Add(settings.SidebarPages[i]);
        }
        return rows;
    }

    internal static void Store(AppSettings settings, IEnumerable<string> rows)
    {
        var pages = new List<string>();
        var dividers = new List<int>();
        foreach (var id in rows)
        {
            if (IsDivider(id)) dividers.Add(pages.Count);
            else pages.Add(id);
        }
        settings.SidebarPages = pages.ToArray();
        settings.SidebarDividers = dividers.ToArray();
    }
}
