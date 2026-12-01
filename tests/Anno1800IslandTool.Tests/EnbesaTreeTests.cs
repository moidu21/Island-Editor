using Anno1800IslandTool.Core.Models;
using Anno1800IslandTool.Pipeline.Services;
using Xunit;
namespace Anno1800IslandTool.Tests;
public class EnbesaTreeTests
{
    [Theory][InlineData("EN")][InlineData("Enbesa")][InlineData("Africa")][InlineData("Colony02")]
    public void EmptyRenamedImportedIslandHasPlantableTrees(string hint)
    {
        var p = new IslandProject { MaterialSet = new MaterialSetDefinition { FileName="my_island.xml" }, WorldMachineImport = new WorldMachineImportState { Biome=hint } };
        var trees = new MaterialSetEnvironmentSynchronizer().GetCompatibleTreePaths(p,out var biome);
        Assert.Equal("Colony02",biome);Assert.NotEmpty(trees);
        Assert.Contains(trees,t=>t.Contains("acacia",StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(trees,t=>t.Contains("orange_tree",StringComparison.OrdinalIgnoreCase));
    }
    [Fact] public void RenamedMaterialSetUsesTextureReferencesWithoutImportMetadata()
    {
        var p=new IslandProject { MaterialSet=new MaterialSetDefinition { FileName="custom.xml", Materials=[new MaterialDefinition { FileName="data/graphics/landscape/terrain/colony02/grass.xml" }] } };
        Assert.NotEmpty(new MaterialSetEnvironmentSynchronizer().GetCompatibleTreePaths(p,out var biome));Assert.Equal("Colony02",biome);
    }
    [Fact] public void ExplicitMaterialChangeOverridesOldImportMetadata()
    {
        var p=new IslandProject { MaterialSet=new MaterialSetDefinition { FileName="arctic_01.xml" },WorldMachineImport=new WorldMachineImportState { Biome="EN" } };
        Assert.Equal("Arctic",MaterialSetEnvironmentSynchronizer.ResolveCurrentBiome(p));
    }
    [Fact] public void RegionHintAndEffectiveNameAreUsedWhenMaterialSetIsUnknown()
    {
        var p=new IslandProject { MaterialSet=new MaterialSetDefinition { FileName="custom.xml" } };p.Metadata.RegionHint="Africa";
        Assert.NotEmpty(new MaterialSetEnvironmentSynchronizer().GetCompatibleTreePaths(p,out var biome));Assert.Equal("Colony02",biome);
        p.Metadata.RegionHint="";p.EffectiveMaterialSetName="enbesa.xml";
        Assert.Equal("Colony02",MaterialSetEnvironmentSynchronizer.ResolveCurrentBiome(p));
    }
}
