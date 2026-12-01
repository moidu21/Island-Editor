using System.Globalization;
using System.Xml.Linq;
using Anno1800IslandTool.Core.Models;
using Anno1800IslandTool.Formats.Readers;

namespace Anno1800IslandTool.Pipeline.Services;

public sealed record AnimatedSceneryAsset(string File, string Label, int Variation);

/// <summary>Native VisualObject 100961, verified against moderate_l_10 GameData.
/// CFG effects belong to GameObject, never the PRP PropGrid.</summary>
public static class AnimatedSceneryPlacement
{
    public const string WaterfallGuid = "100961";
    public static IReadOnlyList<AnimatedSceneryAsset> Catalog { get; } = new[]
    {
        new AnimatedSceneryAsset("data/graphics/effects/water/waterfall_01.cfg", "Cascade — chute principale", 0),
        new AnimatedSceneryAsset("data/graphics/effects/water/waterfall_01_bttm.cfg", "Cascade — pied, variante 1", 1),
        new AnimatedSceneryAsset("data/graphics/effects/water/waterfall_02_bttm.cfg", "Cascade — pied, variante 2", 2),
        new AnimatedSceneryAsset("data/graphics/effects/water/waterfall_03_bttm.cfg", "Cascade — pied, variante 3", 3)
    };
    public static bool Supports(string file) => Catalog.Any(a => a.File.Equals(file.Replace('\\','/'), StringComparison.OrdinalIgnoreCase));

    public static void Add(IslandProject project, IReadOnlyList<SceneryPlacement> placements)
    {
        if (placements.Count == 0) return;
        var doc = XDocument.Parse(project.RawContent.GameDataText ?? throw new InvalidOperationException(Anno1800IslandTool.Core.Localization.TextCatalog.T("GameData absent.")));
        var container = doc.Descendants("GameObject").Elements("objects").FirstOrDefault()
            ?? throw new InvalidOperationException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Conteneur GameObject absent."));
        var protectedObjects = new Dictionary<long, string>();
        var used = doc.Descendants("ID").Select(e => long.TryParse(e.Value, out var id) ? id : 0).ToHashSet();
        long next = long.MinValue + 9_500_000;
        string F(float value) => value.ToString("R", CultureInfo.InvariantCulture).Replace('.', ',');
        foreach (var item in placements)
        {
            var asset = Catalog.FirstOrDefault(a => a.File.Equals(item.File.Replace('\\','/'), StringComparison.OrdinalIgnoreCase))
                ?? throw new ArgumentException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Effet animé non pris en charge."));
            _ = SceneryPlacementService.Serialize(item, 0); // finite transform validation
            if (item.Position.X < 0 || item.Position.Z < 0 || item.Position.X >= project.Root.MapSize || item.Position.Z >= project.Root.MapSize)
                throw new ArgumentException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Placez la cascade dans les limites de l’île."));
            using var stream = typeof(AnimatedSceneryPlacement).Assembly.GetManifestResourceStream("Anno1800IslandTool.Pipeline.Resources.Mines.Waterfall.xml")
                ?? throw new InvalidOperationException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Modèle de cascade absent."));
            var node = XElement.Load(stream);
            while (used.Contains(next)) next++;
            if (!item.Destructible) protectedObjects[next] = asset.File;
            node.SetElementValue("ID", next); used.Add(next++);
            node.SetElementValue("Variation", asset.Variation);
            node.SetElementValue("Position", $"{F(item.Position.X)} {F(item.Position.Y)} {F(item.Position.Z)}");
            float angle = item.RotationDegrees * MathF.PI / 180;
            node.SetElementValue("Direction", F(angle));
            node.Element("Mesh")!.SetElementValue("Scale", F(item.Scale));
            var rotation = System.Numerics.Quaternion.CreateFromYawPitchRoll(-angle, item.TiltDegrees * MathF.PI / 180, 0);
            node.Element("Mesh")!.SetElementValue("Orientation", $"{F(rotation.X)} {F(rotation.Y)} {F(rotation.Z)} {F(rotation.W)}");
            node.Element("Mesh")!.Element("SequenceData")!.SetElementValue("CurrentSequenceStartTime", "0");
            container.Add(node);
        }
        var text = doc.ToString(SaveOptions.DisableFormatting);
        var parsed = new GameDataReader().Read(text);
        foreach (var pair in protectedObjects) project.SceneryBlocking.Animated[pair.Key] = pair.Value;
        project.RawContent.GameDataText = text;
        project.GameData.RawManagers = parsed.RawManagers;
        project.GameData.GameplayBlocks = parsed.GameplayBlocks;
        project.IsModified = true;
        project.ModifiedSections.UnionWith(new[] { "GameData", "AnimatedScenery" });
    }
}
