using System.Text;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Data;
using Anno1800IslandTool.Core.Localization;
using Anno1800IslandTool.Core.Models;

namespace Anno1800IslandTool.UI;

internal static class TerrainDisplayNames
{
    public static string PageFamily(string key) => key switch
    {
        "Mesh" => TextCatalog.T("Maillage"),
        "NormalMap" => TextCatalog.T("Hauteurs détaillées (CTT)"),
        "TintMap" => TextCatalog.T("Carte de teinte"),
        _ => key
    };

    public static string MaterialType(string? type) => type?.Trim() switch
    {
        "0" => TextCatalog.T("Sol texturé (0)"),
        "1" => TextCatalog.T("Objet de terrain (1)"),
        _ => type ?? "?"
    };

    public static string PaletteEntry(MaterialDefinition material, string path)
    {
        string file = Path.GetFileName(path.Replace('\\', '/'));
        if (material.IsPaintableSurface())
        {
            foreach (string word in Path.GetFileNameWithoutExtension(file).ToLowerInvariant().Split('_', '-'))
            {
                string? family = word switch
                {
                    "mud" => "Boue",
                    "beach" => "Plage",
                    "sand" => "Sand",
                    "grass" or "gras" => "Grass",
                    "mountain" => "Montagne",
                    "rock" or "stone" => "Rock",
                    "snow" => "Snow",
                    _ => null
                };
                if (family is not null) return $"ID {material.Id} · {TextCatalog.T(family)} · {file}";
            }
        }
        return $"ID {material.Id} · {file}";
    }

    public static void AppendMaterialDetails(StringBuilder text, MaterialDefinition material)
    {
        text.AppendLine($"Type · {MaterialType(material.Type)}");
        void Field(string label, object? value)
        {
            if (value is not null && !string.IsNullOrWhiteSpace(value.ToString()))
                text.AppendLine($"{TextCatalog.T(label)} · {value}");
        }
        Field("Configuration du sol (FileName)", material.FileName);
        Field("Modèle d’objet (ObjectFileName)", material.ObjectFileName);
        Field("Catégorie de sol (GroundType)", material.GroundType);
        Field("Période de texture (Repetition), en unités du jeu", material.Repetition);
        Field("Netteté de transition (AlphaSharpness)", material.AlphaSharpness);
    }
}

public sealed class TerrainPageFamilyConverter : IValueConverter
{
    public static TerrainPageFamilyConverter Instance { get; } = new();

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        => value is string key ? TerrainDisplayNames.PageFamily(key) : value;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => DependencyProperty.UnsetValue;
}
