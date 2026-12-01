using System.Globalization;
using System.Xml.Linq;
using Anno1800IslandTool.Core.Common;
using Anno1800IslandTool.Core.Models;
using Anno1800IslandTool.Formats.Readers;
using Anno1800IslandTool.Pipeline.Editing;
namespace Anno1800IslandTool.Pipeline.Services;

/// <summary>Transforms complete named resource groups rather than leaving linked mine pieces behind.</summary>
public static class ResourceElementEditing
{
    public static bool CanEdit(IslandProject project, SlotObjectDefinition slot)
    {
        if (DepositSlotService.IsDepositGuid(slot.ObjectGuid)) return true;
        var doc = XDocument.Parse(project.RawContent.GameDataText!);
        return Group(doc, slot.ObjectId) is not null;
    }
    private static XElement? Group(XDocument doc, long id) => doc.Descendants("ObjectGroups").Elements()
        .FirstOrDefault(e => e.PreviousNode is XElement key && key.Value.StartsWith("IslandToolMine_", StringComparison.Ordinal) && e.Element("GameObjects")?.Elements().Any(n => n.Value == id.ToString(CultureInfo.InvariantCulture)) == true);
    public static void Change(IslandProject project, SlotObjectDefinition slot, float x, float z, float degrees, bool delete)
    {
        if (!float.IsFinite(degrees)) throw new ArgumentException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Rotation invalide."));
        var doc = XDocument.Parse(project.RawContent.GameDataText!);
        var group = Group(doc, slot.ObjectId);
        if (group is null && !DepositSlotService.IsDepositGuid(slot.ObjectGuid))
            throw new InvalidOperationException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Ce modèle de mine ne possède pas de groupe identifié. Utilisez l’outil de ressources pour préserver ses liens."));
        var ids = group?.Element("GameObjects")!.Elements().Select(n => long.Parse(n.Value, CultureInfo.InvariantCulture)).ToHashSet() ?? new HashSet<long> { slot.ObjectId };
        var objects = doc.Descendants("objects").Elements().Where(o => long.TryParse(o.Element("ID")?.Value, out var id) && ids.Contains(id)).ToArray();
        if (objects.Length != ids.Count) throw new InvalidOperationException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Groupe incomplet : aucune modification appliquée."));
        var origin = slot.Position; var target = delete ? origin : MineSlotService.TerrainPoint(project, x, z);
        if (!delete && target.Y <= 0) throw new ArgumentException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Placez la ressource sur un terrain émergé."));
        float angle = degrees * MathF.PI / 180, cos = MathF.Cos(angle), sin = MathF.Sin(angle);
        Float3 Parse(string s) { var a = s.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Select(v => float.Parse(v.Replace(',', '.'), CultureInfo.InvariantCulture)).ToArray(); return new(a[0], a[1], a[2]); }
        string N(float v) => v.ToString("R", CultureInfo.InvariantCulture).Replace('.', ',');
        string V(Float3 p) => $"{N(p.X)} {N(p.Y)} {N(p.Z)}";
        Float3 Rotate(Float3 p) => new(p.X*cos-p.Z*sin, p.Y, p.X*sin+p.Z*cos);
        Float3 Move(Float3 p) { var q = Rotate(new(p.X-origin.X, p.Y-origin.Y, p.Z-origin.Z)); return new(q.X+target.X, q.Y+target.Y, q.Z+target.Z); }
        var positions = new Dictionary<long, Float3>();
        foreach (var obj in objects)
        {
            var id = long.Parse(obj.Element("ID")!.Value, CultureInfo.InvariantCulture);
            if (delete) { obj.Remove(); continue; }
            var p = Move(Parse(obj.Element("Position")!.Value));
            _ = MineSlotService.TerrainPoint(project, p.X, p.Z);
            positions[id] = p; obj.SetElementValue("Position", V(p));
            float direction = float.TryParse(obj.Element("Direction")?.Value.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var old) ? old : 0;
            direction += angle; obj.SetElementValue("Direction", N(direction));
            obj.Element("Mesh")?.SetElementValue("Orientation", $"0 {N(-MathF.Sin(direction/2))} 0 {N(MathF.Cos(direction/2))}");
            foreach (var pnode in obj.Descendants("BezierCurve").Elements().Elements("p")) pnode.Value = V(Move(Parse(pnode.Value)));
            foreach (var tangent in obj.Descendants("BezierCurve").Elements().Elements().Where(n => n.Name.LocalName is "i" or "o")) tangent.Value = V(Rotate(Parse(tangent.Value)));
            foreach (var path in obj.Descendants("Path"))
            {
                var points = path.Descendants("BezierCurve").Elements().Elements("p").Select(n => Parse(n.Value)).ToArray();
                if (points.Length > 0) { path.SetElementValue("Minimum", V(new(points.Min(p=>p.X),points.Min(p=>p.Y),points.Min(p=>p.Z)))); path.SetElementValue("Maximum", V(new(points.Max(p=>p.X),points.Max(p=>p.Y),points.Max(p=>p.Z)))); }
            }
        }
        if (delete && group is not null) { var key = group.PreviousNode as XElement; if (key is { HasElements: false }) key.Remove(); group.Remove(); }
        // All checks have succeeded. Publish both documents together.
        project.RawContent.GameDataText = doc.ToString(SaveOptions.DisableFormatting);
        if (delete) project.Root.SlotObjects.RemoveAll(s => ids.Contains(s.ObjectId));
        else foreach (var rootSlot in project.Root.SlotObjects) if (positions.TryGetValue(rootSlot.ObjectId, out var p)) rootSlot.Position = p;
        new ProjectTextRegenerator().RegenerateRootText(project);
        project.IsModified = true; project.ModifiedSections.UnionWith(new[] { "Root", "GameData", "Slots" });
    }
}
