using System.Numerics;
using System.Xml.Linq;
using Anno1800IslandTool.Core.Models;

namespace Anno1800IslandTool.Pipeline.Services;

// The construction-area bit (8192) is also cleared by TerrainAreaGridSync for
// steep terrain. Keep the original area owner so moving/removing a prop restores
// only cells which this service changed, without damaging natural obstacles.
public static class SceneryConstructionBlocking
{
    public const string MetadataPath = "_anno1800islandtool/scenery-blocking.json";
    public static float[] ReadBounds(string root, string file)
    {
        var points = new List<Vector3>();
        foreach (var part in PreviewSceneReader.Model(root, file, CancellationToken.None, fullResolution: true))
        {
            var mesh = part.GeneratedMesh ?? PreviewRdmReader.Read(File.ReadAllBytes(part.Mesh));
            points.AddRange(mesh.Positions.Select(p => Vector3.Transform(p, part.Transform)));
        }
        if (points.Count == 0 || points.Any(p => !float.IsFinite(p.X) || !float.IsFinite(p.Y) || !float.IsFinite(p.Z)))
            throw new InvalidDataException(global::Anno1800IslandTool.Core.Localization.TextCatalog.T("Impossible de déterminer l’emprise du décor non destructible : ") + file);
        return [points.Min(p=>p.X), points.Min(p=>p.Y), points.Min(p=>p.Z), points.Max(p=>p.X), points.Max(p=>p.Y), points.Max(p=>p.Z)];
    }
    public static void ValidateArea(IslandProject project)
    {
        var doc = NativeGameDataXml.Parse(project.RawContent.GameDataText ?? "<Content/>");
        var area = doc.Descendants("AreaIDs").FirstOrDefault() ?? throw new InvalidDataException(global::Anno1800IslandTool.Core.Localization.TextCatalog.T("Validez le terrain avant de placer des décors non destructibles : AreaIDs absent."));
        _ = GameplayGridCodec.Read(area, 2);
    }
    public static void RememberBounds(IslandProject project, string file, string? root)
    {
        file = ProtectedScenery.PreviewResource(file);
        if (project.SceneryBlocking.Bounds.ContainsKey(file)) return;
        if (root is null) throw new InvalidDataException(global::Anno1800IslandTool.Core.Localization.TextCatalog.T("Les ressources du jeu sont nécessaires pour calculer l’emprise des décors non destructibles."));
        project.SceneryBlocking.Bounds[file] = ReadBounds(root, file);
    }
    public static void Restore(IslandProject project)
    {
        var state = project.SceneryBlocking;
        if (state.PreviousCells.Count == 0 || string.IsNullOrWhiteSpace(project.RawContent.GameDataText)) return;
        var doc = NativeGameDataXml.Parse(project.RawContent.GameDataText);
        var node = doc.Descendants("AreaIDs").FirstOrDefault();
        if (node is null) throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("AreaIDs absent : restauration des emprises impossible."));
        var grid = GameplayGridCodec.Read(node, 2);
        if (grid.Width != state.Width || grid.Height != state.Height)
            throw new InvalidDataException(global::Anno1800IslandTool.Core.Localization.TextCatalog.T("Restaurez les emprises des décors avant de redimensionner l’île."));
        foreach (var pair in state.PreviousCells)
        {
            int i = pair.Key;
            if (i < 0 || i >= grid.Width * grid.Height) throw new InvalidDataException(global::Anno1800IslandTool.Core.Localization.TextCatalog.T("Emprise de décor invalide."));
            if ((grid.Data[i*2] | grid.Data[i*2+1]<<8) != state.BlockedArea) continue;
            grid.Data[i*2]=(byte)pair.Value; grid.Data[i*2+1]=(byte)(pair.Value>>8);
        }
        node.ReplaceWith(GameplayGridCodec.Write("AreaIDs", grid));
        project.RawContent.GameDataText = NativeGameDataXml.Write(doc);
        state.PreviousCells.Clear();
        project.ModifiedSections.Add("GameData");
    }
    public static void Apply(IslandProject project)
    {
        Restore(project);
        var state = project.SceneryBlocking;
        var placements = new List<(string File, Matrix4x4 Transform)>();
        var gridFiles=project.Rd3d.PropGrid.FileNames;
        bool anyProtected=gridFiles.Any(f=>f.Contains("/"+ProtectedScenery.Folder,StringComparison.OrdinalIgnoreCase));
        if(!anyProtected && state.Animated.Count==0)return;
        foreach (var item in project.Rd3d.PropGrid.Instances)
        {
            var node = XElement.Parse(item.RawNoneXml);
            int index = (int?)node.Element("Index") ?? -1;
            var file = project.Rd3d.PropGrid.FileNames.ElementAtOrDefault(index);
            if (file is null || !file.Contains("/" + ProtectedScenery.Folder, StringComparison.OrdinalIgnoreCase)) continue;
            placements.Add((ProtectedScenery.PreviewResource(file), PreviewSceneReader.Placement(
                PreviewSceneReader.Vector(node.Element("Position")?.Value), PreviewSceneReader.Vector(node.Element("Scale")?.Value, Vector3.One), node.Element("Rotation")?.Value)));
        }
        if (string.IsNullOrWhiteSpace(project.RawContent.GameDataText))
        {
            if (placements.Count != 0) throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("GameData absent : blocage de construction impossible."));
            return;
        }
        var doc = NativeGameDataXml.Parse(project.RawContent.GameDataText);
        foreach (var obj in doc.Descendants("objects").Elements())
            if (long.TryParse(obj.Element("ID")?.Value, out var id) && state.Animated.TryGetValue(id, out var file))
            {
                var mesh = obj.Element("Mesh");
                placements.Add((file, PreviewSceneReader.Placement(PreviewSceneReader.Vector(obj.Element("Position")?.Value),
                    new Vector3(PreviewSceneReader.Number(mesh?.Element("Scale")?.Value, 1)), mesh?.Element("Orientation")?.Value)));
            }
        if (placements.Count == 0) return;
        var area = doc.Descendants("AreaIDs").FirstOrDefault() ?? throw new InvalidDataException(global::Anno1800IslandTool.Core.Localization.TextCatalog.T("AreaIDs absent : validez le terrain avant d’exporter les décors non destructibles."));
        var grid = GameplayGridCodec.Read(area, 2);
        var owners = Enumerable.Range(0, grid.Width*grid.Height).Select(i => grid.Data[i*2] | grid.Data[i*2+1]<<8).ToArray();
        int blocked = owners.Where(v=>v>0 && (v&8192)==0).GroupBy(v=>v).OrderByDescending(g=>g.Count()).Select(g=>g.Key).FirstOrDefault();
        var cells = new HashSet<int>();
        foreach (var placement in placements)
        {
            RememberBounds(project, placement.File, RdaGameResources.ActiveDataRoot);
            foreach (int cell in CoveredCells(state.Bounds[placement.File], placement.Transform, project.Root.MapSize, grid.Width, grid.Height))
                if ((owners[cell]&8192)!=0) cells.Add(cell);
        }
        if(cells.Count==0)return;
        if(blocked==0) throw new InvalidDataException("AreaIDs : aucune zone non constructible de référence.");
        state.Width=grid.Width; state.Height=grid.Height; state.BlockedArea=blocked;
        foreach (int i in cells)
        {
            state.PreviousCells[i]=owners[i];grid.Data[i*2]=(byte)blocked;grid.Data[i*2+1]=(byte)(blocked>>8);
        }
        area.ReplaceWith(GameplayGridCodec.Write("AreaIDs",grid));
        project.RawContent.GameDataText=NativeGameDataXml.Write(doc);
        if (cells.Count>0) project.ModifiedSections.Add("GameData");
    }
    public static IEnumerable<int> CoveredCells(float[] bounds, Matrix4x4 transform, int mapSize, int width, int height)
    {
        if (bounds.Length!=6 || bounds.Any(v=>!float.IsFinite(v)) || mapSize<=0) throw new InvalidDataException(global::Anno1800IslandTool.Core.Localization.TextCatalog.T("Emprise de décor invalide."));
        bounds = (float[])bounds.Clone();
        for (int axis=0; axis<3; axis++)
        {
            if (bounds[axis+3] < bounds[axis]) throw new InvalidDataException(global::Anno1800IslandTool.Core.Localization.TextCatalog.T("Emprise de décor inversée."));
            // Particle/decal previews can be perfectly flat. Give them a small
            // thickness so a vertical or horizontal plane still covers cells.
            if (bounds[axis+3]-bounds[axis] < .1f)
            { float middle=(bounds[axis+3]+bounds[axis])*.5f; bounds[axis]=middle-.05f; bounds[axis+3]=middle+.05f; }
        }
        var points = new List<Vector2>();
        for(int i=0;i<8;i++)
        {
            var p=Vector3.Transform(new(bounds[(i&1)==0?0:3],bounds[(i&2)==0?1:4],bounds[(i&4)==0?2:5]),transform);
            if (!float.IsFinite(p.X)||!float.IsFinite(p.Z)) throw new InvalidDataException(global::Anno1800IslandTool.Core.Localization.TextCatalog.T("Transformation de décor invalide."));
            points.Add(new(p.X,p.Z));
        }
        var sorted=points.Distinct().OrderBy(p=>p.X).ThenBy(p=>p.Y).ToArray();
        float Cross(Vector2 a,Vector2 b,Vector2 c)=>(b.X-a.X)*(c.Y-a.Y)-(b.Y-a.Y)*(c.X-a.X);
        var hull=new List<Vector2>();
        foreach(var p in sorted){while(hull.Count>=2 && Cross(hull[^2],hull[^1],p)<=0)hull.RemoveAt(hull.Count-1);hull.Add(p);}
        int lower=hull.Count;
        for(int i=sorted.Length-2;i>=0;i--){var p=sorted[i];while(hull.Count>lower && Cross(hull[^2],hull[^1],p)<=0)hull.RemoveAt(hull.Count-1);hull.Add(p);}
        if(hull.Count>1)hull.RemoveAt(hull.Count-1);
        if(hull.Count<3) throw new InvalidDataException(global::Anno1800IslandTool.Core.Localization.TextCatalog.T("L’emprise du décor est trop mince pour bloquer les constructions."));
        float dx=mapSize/(float)width,dz=mapSize/(float)height;
        int x0=Math.Max(0,(int)Math.Floor(hull.Min(p=>p.X)/dx)),x1=Math.Min(width-1,(int)Math.Floor(hull.Max(p=>p.X)/dx));
        int y0=Math.Max(0,(int)Math.Floor(hull.Min(p=>p.Y)/dz)),y1=Math.Min(height-1,(int)Math.Floor(hull.Max(p=>p.Y)/dz));
        for(int y=y0;y<=y1;y++)for(int x=x0;x<=x1;x++)
        {
            var center=new Vector2((x+.5f)*dx,(y+.5f)*dz);bool intersects=true;
            for(int i=0;i<hull.Count;i++)
            {
                var edge=hull[(i+1)%hull.Count]-hull[i];var normal=new Vector2(-edge.Y,edge.X);
                float min=hull.Min(p=>Vector2.Dot(p,normal)),max=hull.Max(p=>Vector2.Dot(p,normal));
                float c=Vector2.Dot(center,normal),radius=Math.Abs(normal.X)*dx*.5f+Math.Abs(normal.Y)*dz*.5f;
                if(c+radius<min || c-radius>max){intersects=false;break;}
            }
            if(intersects)yield return y*width+x;
        }
    }
}
