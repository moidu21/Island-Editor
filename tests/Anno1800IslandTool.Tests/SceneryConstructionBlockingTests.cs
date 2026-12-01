using System.Numerics;
using System.Text.Json;
using System.Xml.Linq;
using Anno1800IslandTool.Core.Models;
using Anno1800IslandTool.Pipeline.Services;
using Xunit;
namespace Anno1800IslandTool.Tests;
public sealed class SceneryConstructionBlockingTests
{
    const string File = "data/graphics/rock.prp";
    static IslandProject Project(bool sparse=false)
    {
        var p=new IslandProject();p.Root.MapSize=16;
        var bytes=Enumerable.Range(0,256).SelectMany(i=>new byte[]{1,(byte)(i==0?0:32)}).ToArray();
        p.RawContent.GameDataText=new XElement("Content",new XElement("GameSessionManager",GameplayGridCodec.Write("AreaIDs",new(16,16,2,bytes,sparse)),new XElement("GameObject",new XElement("objects")))).ToString();
        p.SceneryBlocking.Bounds[File]=[-2,0,-.5f,2,3,.5f];
        return p;
    }
    static void AddProp(IslandProject p,bool protect=true,float x=8,float rotation=0,float scale=1)
    {
        p.Rd3d.PropGrid.FileNames.Add(protect?"data/islands/test/_protected_props/"+File:File);
        p.Rd3d.PropGrid.Instances.Add(new(){RawNoneXml=SceneryPlacementService.Serialize(new(File,new(x,4,8),rotation,scale),p.Rd3d.PropGrid.FileNames.Count-1)});
    }
    static int[] Values(IslandProject p)
    {
        var g=GameplayGridCodec.Read(XDocument.Parse(p.RawContent.GameDataText!).Descendants("AreaIDs").Single(),2);
        return Enumerable.Range(0,256).Select(i=>g.Data[i*2]|g.Data[i*2+1]<<8).ToArray();
    }
    [Theory][InlineData(false)][InlineData(true)]
    public void ProtectedPropsRemoveConstructionFlagAndDeletionRestoresOriginalAreas(bool sparse)
    {
        var p=Project(sparse);var before=Values(p);AddProp(p);
        SceneryConstructionBlocking.Apply(p);var blocked=Values(p);
        Assert.True(p.SceneryBlocking.PreviousCells.Count>0);
        Assert.All(p.SceneryBlocking.PreviousCells.Keys,i=>Assert.Equal(0,blocked[i]&8192));
        Assert.Equal(before[0],blocked[0]);Assert.Equal(before[255],blocked[255]);
        var json=JsonSerializer.Serialize(p.SceneryBlocking);
        p.SceneryBlocking=JsonSerializer.Deserialize<SceneryBlockingState>(json)!;
        SceneryConstructionBlocking.Apply(p);Assert.Equal(blocked,Values(p));
        p.Rd3d.PropGrid.Instances.Clear();SceneryConstructionBlocking.Apply(p);Assert.Equal(before,Values(p));
        Assert.Empty(p.SceneryBlocking.PreviousCells);
    }
    [Fact] public void DestructiblePropsDoNotBlock()
    {
        var p=Project();var before=Values(p);AddProp(p,false);
        SceneryConstructionBlocking.Apply(p);Assert.Equal(before,Values(p));Assert.Empty(p.SceneryBlocking.PreviousCells);
    }
    [Fact] public void MovingRotatingScalingAndOverlappingRestoreOnlyReleasedCells()
    {
        var p=Project();AddProp(p);AddProp(p);
        SceneryConstructionBlocking.Apply(p);var old=p.SceneryBlocking.PreviousCells.Keys.ToHashSet();
        p.Rd3d.PropGrid.Instances.RemoveAt(0);SceneryConstructionBlocking.Apply(p);Assert.Equal(old.Order(),p.SceneryBlocking.PreviousCells.Keys.Order());
        p.Rd3d.PropGrid.Instances[0].RawNoneXml=SceneryPlacementService.Serialize(new(File,new(3,4,8),90,2),0);
        SceneryConstructionBlocking.Apply(p);var current=p.SceneryBlocking.PreviousCells.Keys.ToHashSet();var values=Values(p);
        Assert.NotEmpty(old.Except(current));Assert.All(old.Except(current),i=>Assert.Equal(8193,values[i]));
        Assert.True(current.Count>old.Count);
    }
    [Fact] public void ProtectedAnimatedEffectUsesInclinedOrientationAndDeletionRestores()
    {
        var p=Project();var before=Values(p);var file=AnimatedSceneryPlacement.Catalog[0].File;
        p.SceneryBlocking.Bounds[file]=[-1,0,-.2f,1,6,.2f];
        AnimatedSceneryPlacement.Add(p,[new(file,new(8,5,8),30,1,false,50)]);
        SceneryConstructionBlocking.Apply(p);Assert.NotEmpty(p.SceneryBlocking.PreviousCells);
        XDocument doc=XDocument.Parse(p.RawContent.GameDataText!);doc.Descendants("objects").Single().RemoveNodes();p.RawContent.GameDataText=doc.ToString();
        SceneryConstructionBlocking.Apply(p);Assert.Equal(before,Values(p));
    }
    [Fact] public void RestorePreservesLaterExternalChangesAndDoesNotCreateRecoveryRevision()
    {
        var p=Project();AddProp(p);SceneryConstructionBlocking.Apply(p);long revision=p.ModificationRevision;
        SceneryConstructionBlocking.Apply(p);Assert.Equal(revision,p.ModificationRevision);
        int cell=p.SceneryBlocking.PreviousCells.Keys.First();var doc=XDocument.Parse(p.RawContent.GameDataText!);var node=doc.Descendants("AreaIDs").Single();
        var grid=GameplayGridCodec.Read(node,2);grid.Data[cell*2]=9;grid.Data[cell*2+1]=0;node.ReplaceWith(GameplayGridCodec.Write("AreaIDs",grid));p.RawContent.GameDataText=doc.ToString();
        p.Rd3d.PropGrid.Instances.Clear();SceneryConstructionBlocking.Apply(p);Assert.Equal(9,Values(p)[cell]);
    }
    [Fact] public void MissingAreaGridCannotSilentlyExportUnblockedProtectedProp()
    {
        var p=Project();AddProp(p);p.RawContent.GameDataText="<Content/>";
        Assert.Throws<InvalidDataException>(()=>SceneryConstructionBlocking.Apply(p));
    }
    [Theory][InlineData(0)][InlineData(90)] public void FlatWaterfallStillBlocksAtAnyInclination(float degrees)
    {
        var cells=SceneryConstructionBlocking.CoveredCells([-2,0,-2,2,0,2], Matrix4x4.CreateRotationX(degrees*MathF.PI/180)*Matrix4x4.CreateTranslation(8,2,8),16,16,16).ToArray();
        Assert.NotEmpty(cells);
    }
    [Fact] public void OrientedFootprintIsNotAnAxisAlignedBoundingRectangle()
    {
        var cells=SceneryConstructionBlocking.CoveredCells([-4,0,-.25f,4,2,.25f],Matrix4x4.CreateRotationY(MathF.PI/4)*Matrix4x4.CreateTranslation(8,0,8),16,16,16).ToHashSet();
        Assert.Contains(8*16+8,cells);Assert.DoesNotContain(5*16+5,cells);Assert.DoesNotContain(11*16+11,cells);
    }
}
