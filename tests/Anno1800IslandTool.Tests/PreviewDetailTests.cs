using Anno1800IslandTool.Core.Models;
using Anno1800IslandTool.Pipeline.Services;
using Xunit;
namespace Anno1800IslandTool.Tests;
public class PreviewDetailTests
{
 [Fact] public void PreviewCopiesOwnedNormalsWithoutMutatingProject()
 {
  var state=new SurfaceDetailState{FineNormalsEnabled=true};
  var project=new IslandProject{SurfaceDetails=state};
  var material=new MaterialDefinition{Id=7,Type="0",FileName="data/rock.xml"};
  state.FineNormalSources[7]=material.FileName;
  var path=SurfaceDetailExport.TextureRoot+state.Key+"/fine/7/normal_0.dds";
  state.Files[path]=new byte[]{1,2,3};
  var snapshot=PreviewPrivateNormals.Snapshot(project,new[]{material});
  Assert.Equal(new byte[]{1,2,3},snapshot[7]);snapshot[7][0]=99;
  Assert.Equal(1,state.Files[path][0]);Assert.False(state.Enabled);Assert.Empty(state.FilePaths);
 }
 [Fact] public void DisabledOrChangedMaterialDoesNotReuseStaleNormals()
 {
  var state=new SurfaceDetailState{FineNormalsEnabled=true};var project=new IslandProject{SurfaceDetails=state};
  state.FineNormalSources[7]="old.xml";state.Files[SurfaceDetailExport.TextureRoot+state.Key+"/fine/7/normal_0.dds"]=new byte[]{1};
  var material=new MaterialDefinition{Id=7,Type="0",FileName="new.xml"};
  Assert.Empty(PreviewPrivateNormals.Snapshot(project,new[]{material}));
  material.FileName="old.xml";state.FineNormalsEnabled=false;
  Assert.Empty(PreviewPrivateNormals.Snapshot(project,new[]{material}));
 }
 [Theory][InlineData(.5,true)][InlineData(1,false)]
 public void HillNormalSelectionMatchesExport(double strength,bool expected)
 {
  var state=new SurfaceDetailState{HillNormalEnabled=true,HillNormalStrength=strength,HillNormalSource="hill.xml"};
  state.Files[SurfaceDetailExport.TextureRoot+state.Key+"/hill_normal/normal_0.dds"]=new byte[]{1};
  Assert.Equal(expected,PreviewPrivateNormals.Snapshot(new IslandProject{SurfaceDetails=state},new[]{new MaterialDefinition{Id=1,Type="0",FileName="hill.xml"}}).Count==1);
 }
}
