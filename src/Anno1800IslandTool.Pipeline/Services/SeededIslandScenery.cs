using Anno1800IslandTool.Core.Localization;
using System.Globalization;
using System.Xml.Linq;
using Anno1800IslandTool.Core.Common;
using Anno1800IslandTool.Core.Models;
using Anno1800IslandTool.Core.Terrain;

namespace Anno1800IslandTool.Pipeline.Services;

public static class SeededIslandScenery
{
    private sealed record Reference(string Biome, int Size, int Habitat, string File, double Rate);
    private static readonly Lazy<Reference[]> Profiles = new(() =>
    {
        using var input = typeof(SeededIslandScenery).Assembly.GetManifestResourceStream(
            "Anno1800IslandTool.Pipeline.Resources.VanillaScenery.tsv")!;
        using var reader = new StreamReader(input);
        var rows = new List<Reference>();
        while (reader.ReadLine() is string line)
        {
            if(line.StartsWith("#"))continue;
            var c = line.Split('\t');
            rows.Add(new(c[0], int.Parse(c[1]), int.Parse(c[2]), c[3], double.Parse(c[4], CultureInfo.InvariantCulture)));
        }
        return rows.ToArray();
    });

    // The water surface can sit above sea level. Use the same triangles as the viewport.
    public static bool BelowRiver(Float3 p, IReadOnlyList<PreviewRiverVertex> vertices)
    {
        for(int i=0;i+2<vertices.Count;i+=3)
        {
            var a=vertices[i].Position; var b=vertices[i+1].Position-a; var c=vertices[i+2].Position-a;
            float det=b.X*c.Z-c.X*b.Z;
            if(Math.Abs(det)<1e-8f)continue;
            float x=p.X-a.X,z=p.Z-a.Z,u=(x*c.Z-z*c.X)/det,v=(b.X*z-b.Z*x)/det;
            if(u>=0 && v>=0 && u+v<=1 && p.Y<a.Y+u*b.Y+v*c.Y) return true;
        }
        return false;
    }

    private static readonly string[] AquaticNames=["underwater", "water_reed", "aquatic", "seaweed", "coral", "water_lily", "lotus", "kelp", "grass_reed"];
    public static bool Aquatic(string file)
    {
        var path = file.Replace('\\','/').ToLowerInvariant();
        return path.EndsWith(".prp") && (path.Contains("/water/") ||
            AquaticNames.Any(path.Contains));
    }

    public static List<SceneryPlacement> Generate(IslandProject project, int seed, IEnumerable<string> available,
        IEnumerable<SceneryPlacement> manual, Func<Float3, Float3?>? mesh = null, CancellationToken token = default)
    {
        var biome = MaterialSetEnvironmentSynchronizer.ResolveCurrentBiome(project);
        var size = project.Root.MapSize;
        var samples = project.GameData.TerrainHeightMap;
        if (size < 1 || samples.Width < 2 || samples.Height < 2 || samples.Samples.Length != samples.Width*samples.Height)
            throw new InvalidOperationException(TextCatalog.T("Les hauteurs du terrain sont indisponibles."));
        var rows = Profiles.Value.Where(r => r.Biome == biome).ToArray();
        if (rows.Length == 0) throw new InvalidOperationException(TextCatalog.T("Aucun profil de décors vanilla pour ce biome."));
        int reference = rows.MinBy(r => Math.Abs(size-r.Size))!.Size;
        var files = available.ToHashSet(StringComparer.OrdinalIgnoreCase);
        rows = rows.Where(r => r.Size == reference && files.Contains(r.File)).ToArray();
        if (rows.Length == 0) throw new InvalidOperationException(TextCatalog.T("Les modèles de ce biome sont absents du catalogue du jeu."));
        var choices = Enumerable.Range(0,6).Select(zone => rows.Where(r => r.Habitat == zone).ToArray()).ToArray();
        var rates = choices.Select(group => group.Sum(r => r.Rate)).ToArray();
        var mask = ActiveMapGridMaskCodec.Decode(project.Root.ActiveMapGrid,project.Root.ActiveMapGridBits,project.Root.ActiveMapRect);
        bool restrict = ActiveMapGridMaskCodec.HasAnyActiveCell(mask);
        var occupied = new HashSet<int>();
        var nativeCount = new int[6];
        var profiled = rows.Select(r => r.File).ToHashSet(StringComparer.OrdinalIgnoreCase);
        double sx=(samples.Width-1d)/size, sz=(samples.Height-1d)/size;
        float Height(double x,double z) => TerrainHeightEncoding.SampleCoarseHeightMapWorld(samples,x*sx,z*sz);
        int Habitat(float x,float z,float h)
        {
            if(h < -10) return 0;
            if(h < -.01f) return 1;
            if(h < 1.25f) return 2;
            float dx=(Height(x+1,z)-Height(x-1,z))*.5f, dz=(Height(x,z+1)-Height(x,z-1))*.5f;
            float squared=dx*dx+dz*dz;
            return squared < .22f*.22f ? 3 : squared < .65f*.65f ? 4 : 5;
        }
        void Reserve(string file,float x,float z)
        {
            if(x<0 || z<0 || x>=size || z>=size)return;
            occupied.Add((int)z*size+(int)x);
            if(profiled.Contains(ProtectedScenery.PreviewResource(file))) nativeCount[Habitat(x,z,Height(x,z))]++;
        }
        var grid=project.Rd3d.PropGrid;
        foreach(var prop in grid.Instances)
        {
            var xml=XElement.Parse(prop.RawNoneXml);
            var file=grid.FileNames.ElementAtOrDefault((int?)xml.Element("Index") ?? -1);
            if(file is null || ProtectedScenery.IsSeeded(file))continue;
            var p=PreviewSceneReader.Vector(xml.Element("Position")?.Value);
            Reserve(file,p.X,p.Z);
        }
        foreach(var item in manual) Reserve(item.File,item.Position.X,item.Position.Z);
        foreach(var slot in project.Root.SlotObjects)
            for(int dz=-2;dz<=2;dz++) for(int dx=-2;dx<=2;dx++)
                Reserve("",slot.Position.X+dx,slot.Position.Z+dz);

        var random = new Random(seed);
        var targetCount=new int[6];
        var candidates = Enumerable.Range(0,6).Select(_ => new List<SceneryPlacement>()).ToArray();
        for(int z=0;z<size;z++)
        {
            token.ThrowIfCancellationRequested();
            for(int x=0;x<size;x++)
            {
                float px=x+random.NextSingle(), pz=z+random.NextSingle();
                if(restrict && !ActiveMapGridMaskCodec.IsRootPointActive(mask,project.Root.ActiveMapGrid,px,pz)) continue;
                float h=Height(px,pz);
                int zone=Habitat(px,pz,h);
                double pick=random.NextDouble();
                if(pick>=rates[zone])continue;
                var group=choices[zone];
                var chosen=group[^1];
                foreach(var r in group) { pick-=r.Rate; if(pick<=0) {chosen=r;break;} }
                targetCount[zone]++;
                if(occupied.Contains(z*size+x)) continue;
                var coarse=new Float3(px,h,pz);
                var surface=mesh is null ? coarse : mesh(coarse);
                if(surface is not Float3 p || Aquatic(chosen.File) && p.Y>=0)continue;
                candidates[zone].Add(new(chosen.File,p,random.NextSingle()*360,.85f+.30f*random.NextSingle(),true,Seeded:true));
            }
        }
        var result=new List<SceneryPlacement>();
        for(int zone=0;zone<candidates.Length;zone++)
        {
            var group=candidates[zone].ToArray();
            random.Shuffle(group);
            result.AddRange(group.Take(Math.Max(0,targetCount[zone]-nativeCount[zone])));
        }
        return result;
    }
}
