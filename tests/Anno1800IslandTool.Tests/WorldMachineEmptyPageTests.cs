using Anno1800IslandTool.Core.Models;
using Anno1800IslandTool.Core.Terrain;
using Anno1800IslandTool.Pipeline.Services;
using Xunit;

namespace Anno1800IslandTool.Tests;
public class WorldMachineEmptyPageTests
{
    [Fact]
    public void ExistingEmptyPagesReceiveTheirOwnTrianglesInsteadOfRedirectingThem()
    {
        var p = new IslandProject();
        p.Root.MapSize = 256; p.Rd3d.GridWidth = p.Rd3d.GridHeight = 8192;
        foreach (var key in new[] { new TerrainPageKey(2,0,0), new TerrainPageKey(2,1,1), new TerrainPageKey(0,0,0), new TerrainPageKey(9,0,0) })
            p.MeshPages[key] = new MeshPage { Key=key, OriginalRelativePath=$"_gamedata/test/meshes/{key.Lod}/{key.X}x{key.Y}.xml", DeclaredWidth=32,DeclaredHeight=32 };
        WorldMachineImport.PrepareGeometryPages(p,256);
        Assert.False(p.MeshPages[new TerrainPageKey(0,0,0)].HasEditablePayload);
        Assert.False(p.MeshPages[new TerrainPageKey(9,0,0)].HasEditablePayload);
        var path=Path.Combine(Path.GetTempPath(),Guid.NewGuid()+".obj");
        try
        {
            File.WriteAllText(path,"v 0 5 0\nv 256 5 0\nv 256 5 256\nv 0 5 256\nf 1 3 2\nf 1 4 3\n");
            ObjTerrainImporter.Import(p,path,new ObjTerrainImportOptions(2,false,SourceSeaLevel:0));
            var pages=p.MeshPages.Values.Where(v=>v.Key.Lod==2).ToArray();
            Assert.Equal(4,pages.Length);
            foreach(var page in pages)
            {
                Assert.Contains(page.Clusters,c=>c.Indices.Count>0);
                Assert.All(page.Clusters.SelectMany(c=>c.Vertices),v=> {
                    Assert.InRange(v.X,page.Key.X*4096,(page.Key.X+1)*4096);
                    Assert.InRange(v.Z,page.Key.Y*4096,(page.Key.Y+1)*4096);
                });
            }
        }
        finally { File.Delete(path); }
    }
}
