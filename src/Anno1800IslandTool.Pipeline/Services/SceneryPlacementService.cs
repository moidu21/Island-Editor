using System.Globalization;
using System.Xml.Linq;
using Anno1800IslandTool.Core.Common;
using Anno1800IslandTool.Core.Models;
using Anno1800IslandTool.Pipeline.Editing;

namespace Anno1800IslandTool.Pipeline.Services;

public sealed record SceneryPlacement(string File,Float3 Position,float RotationDegrees,float Scale,bool Destructible=false, float TiltDegrees=0, bool Seeded=false);
public static class SceneryPlacementService
{
    public static void Commit(IslandProject project, IReadOnlyList<SceneryPlacement> placements,string dataRoot)
    {
        if(placements.Count==0)return;
        var ordinary=placements.Where(p=>!AnimatedSceneryPlacement.Supports(p.File)).ToArray();
        var animated=placements.Where(p=>AnimatedSceneryPlacement.Supports(p.File)).ToArray();
        if(placements.Any(p=>!p.Destructible)) SceneryConstructionBlocking.ValidateArea(project);
        var old=project.SceneryBlocking;
        var files=project.GeneratedBinaryFileReplacements.ToArray();
        var sections=project.ModifiedSections.ToArray();
        var grid=project.Rd3d.PropGrid;
        var before=(grid.FileNames,grid.Instances,project.RawContent.Rd3dText,project.RawContent.GameDataText,
            project.GameData.RawManagers,project.GameData.GameplayBlocks,project.IsModified);
        project.SceneryBlocking=new SceneryBlockingState {
            Bounds=new(old.Bounds,old.Bounds.Comparer),Animated=new(old.Animated),PreviousCells=new(old.PreviousCells),
            Width=old.Width,Height=old.Height,BlockedArea=old.BlockedArea
        };
        try
        {
            foreach(var item in animated.Where(p=>!p.Destructible))
                SceneryConstructionBlocking.RememberBounds(project,item.File,dataRoot);
            if(ordinary.Length>0) ProtectedScenery.Add(project,ordinary,dataRoot);
            AnimatedSceneryPlacement.Add(project,animated);
            SceneryConstructionBlocking.Apply(project);
        }
        catch
        {
            (grid.FileNames,grid.Instances,project.RawContent.Rd3dText,project.RawContent.GameDataText,
                project.GameData.RawManagers,project.GameData.GameplayBlocks,project.IsModified)=before;
            project.SceneryBlocking=old;
            project.GeneratedBinaryFileReplacements.Clear();
            foreach(var pair in files)project.GeneratedBinaryFileReplacements.Add(pair.Key,pair.Value);
            project.ModifiedSections.Clear();project.ModifiedSections.UnionWith(sections);
            throw;
        }
    }

    public static string Serialize(SceneryPlacement item,int index)
    {
        if(!float.IsFinite(item.TiltDegrees)||!float.IsFinite(item.Scale)||item.Scale<=0||!float.IsFinite(item.RotationDegrees)
            ||!float.IsFinite(item.Position.X)||!float.IsFinite(item.Position.Y)||!float.IsFinite(item.Position.Z))
            throw new ArgumentException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Invalid scenery placement."));
        string N(float value)=>value.ToString("R",CultureInfo.InvariantCulture).Replace('.',',');
        var q = System.Numerics.Quaternion.CreateFromYawPitchRoll(item.RotationDegrees*MathF.PI/180, item.TiltDegrees*MathF.PI/180, 0);
        return new XElement("None",new XElement("Index",index),
            new XElement("Position",$"{N(item.Position.X)} {N(item.Position.Y)} {N(item.Position.Z)}"),
            new XElement("Rotation",$"{N(q.X)} {N(q.Y)} {N(q.Z)} {N(q.W)}"),
            new XElement("Scale",$"{N(item.Scale)} {N(item.Scale)} {N(item.Scale)}"),new XElement("Color","1 1 1 1")).ToString(SaveOptions.DisableFormatting);
    }
    public static void Add(IslandProject project,IReadOnlyList<SceneryPlacement> placements)
    {
        var grid=project.Rd3d.PropGrid;
        var names=grid.FileNames.ToList();var instances=new List<PropGridInstanceDefinition>();
        var indices=names.Select((n,i)=>(Name:n.Replace('\\','/'),Index:i)).GroupBy(pair=>pair.Name,StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g=>g.Key,g=>g.First().Index,StringComparer.OrdinalIgnoreCase);
        foreach(var placement in placements)
        {
            string file=placement.File.Replace('\\','/');
            if(!file.StartsWith("data/",StringComparison.OrdinalIgnoreCase)||file.Split('/').Contains("..")||!file.EndsWith(".prp",StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Invalid prop resource."));
            if(!indices.TryGetValue(file,out int index)){index=names.Count;names.Add(file);indices.Add(file,index);}
            instances.Add(new(){RawNoneXml=Serialize(placement,index)});
        }
        var updated=grid.Instances.ToList();
        if (placements.Any(p => p.Seeded))
        {
            var oldSeeded = grid.FileNames.Select(ProtectedScenery.IsSeeded).ToArray();
            if (oldSeeded.Contains(true)) updated.RemoveAll(p =>
                oldSeeded.ElementAtOrDefault((int?)XElement.Parse(p.RawNoneXml).Element("Index") ?? -1));
        }
        updated.AddRange(instances);
        var oldNames=grid.FileNames;var oldInstances=grid.Instances;
        grid.FileNames=names;grid.Instances=updated;
        try { new ProjectTextRegenerator().RegeneratePropGridText(project); }
        catch { grid.FileNames=oldNames;grid.Instances=oldInstances;throw; }
        project.IsModified=true;project.ModifiedSections.Add("RD3D");project.ModifiedSections.Add("PropGrid");
    }
}
