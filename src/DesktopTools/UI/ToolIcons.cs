using System.Text.Json;
using System.Windows.Media;

namespace DesktopTools.UI;

// Microsoft Fluent System Icons, MIT. Original SVGs and attribution are in Assets/Icons.
internal static class ToolIcons
{
    private static readonly Dictionary<string, Geometry> Icons = Load();
    internal static Geometry GeometryFor(string name) => Icons.GetValueOrDefault(name, Icons["Chevron"]);
    private static Dictionary<string, Geometry> Load()
    {
        using var stream = typeof(ToolIcons).Assembly.GetManifestResourceStream("DesktopTools.Icons")!;
        var paths = JsonSerializer.Deserialize<Dictionary<string, string>>(stream)!;
        // An outgoing arrow above a tray distinguishes Share from the drawing arrow.
        paths["Share"] = "M11,4.9 L6.9,9 A1,1 0 0 1 5.5,7.6 L11.3,1.8 Q12,1.1 12.7,1.8 L18.5,7.6 " +
            "A1,1 0 0 1 17.1,9 L13,4.9 V15 A1,1 0 0 1 11,15 Z " +
            "M3,12 A1,1 0 0 1 5,12 V18 Q5,20 7,20 H17 Q19,20 19,18 V12 A1,1 0 0 1 21,12 V18 " +
            "Q21,22 17,22 H7 Q3,22 3,18 Z";
        // App-drawn status symbol, separate from the imported Fluent dismiss action.
        paths["Error"] = "F0 M12,2 A10,10 0 1 1 12,22 A10,10 0 1 1 12,2 Z " +
            "M12,3.6 A8.4,8.4 0 1 1 12,20.4 A8.4,8.4 0 1 1 12,3.6 Z " +
            "M11,7.5 A1,1 0 0 1 13,7.5 V13 A1,1 0 0 1 11,13 Z " +
            "M12,15.5 A1.15,1.15 0 1 1 12,17.8 A1.15,1.15 0 1 1 12,15.5 Z";
        return paths.ToDictionary(pair => pair.Key, pair =>
        {
            var geometry = Geometry.Parse(pair.Value); geometry.Freeze(); return geometry;
        });
    }
}
