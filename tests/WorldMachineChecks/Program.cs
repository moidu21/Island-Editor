using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Windows;
using Anno1800IslandTool.Core.Models;
using Anno1800IslandTool.Core.Terrain;
using Anno1800IslandTool.Pipeline.Services;
using Anno1800IslandTool.Pipeline.Import;
using Anno1800IslandTool.Pipeline.Export;
using Anno1800IslandTool.UI;
class Program {
 static bool Equivalent(System.Text.Json.JsonElement a,System.Text.Json.JsonElement b)=>a.ValueKind==b.ValueKind && (a.ValueKind switch {
 System.Text.Json.JsonValueKind.Number=>Math.Abs(a.GetDouble()-b.GetDouble())<.00001,
 System.Text.Json.JsonValueKind.Array=>a.GetArrayLength()==b.GetArrayLength()&&a.EnumerateArray().Zip(b.EnumerateArray()).All(p=>Equivalent(p.First,p.Second)),
 System.Text.Json.JsonValueKind.Object=>a.EnumerateObject().Count()==b.EnumerateObject().Count()&&a.EnumerateObject().All(p=>b.TryGetProperty(p.Name,out var v)&&Equivalent(p.Value,v)),
 _=>a.GetRawText()==b.GetRawText()});
 static string Signature(IslandProject project){using var stream=new MemoryStream();using var writer=new BinaryWriter(stream);
 foreach(var page in project.MeshPages.Values.Where(p=>MeshPageClassifier.IsGeometryCandidateLod(p.Key)).OrderBy(p=>p.Key.Lod).ThenBy(p=>p.Key.X).ThenBy(p=>p.Key.Y))foreach(var cluster in page.Clusters){writer.Write(cluster.Vertices.Count);foreach(var v in cluster.Vertices)foreach(var value in v.RawValues)writer.Write(unchecked((ushort)value));foreach(var i in cluster.Indices)writer.Write(i);}
 return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(stream.ToArray()));}
 static void Check(bool condition,string message){if(!condition)throw new Exception(message);}
 [STAThread] static void Main(string[] args){
 if(args[0]=="--make-base"){
 var project=new IslandImporter().Import(args[1],new ImportOptions{ReadPagePayloads=false});
 WorldMachineCleanImport.Reset(project,192,"WorldMachineBase");
 new IslandExporter().Export(project,args[2]);
 var reopened=new IslandImporter().Import(args[2],new ImportOptions{ReadPagePayloads=false});
 Check(reopened.Root.MapSize==192,"small base");Console.WriteLine("PASS small clean base");return;
 }
 if(args[0]=="--named-import"){
 var namedApp=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
 var prepared=WorldMachinePreparation.PrepareIfNeeded(args[1]);var package=WorldMachinePackage.Read(prepared);
 var project=new IslandImporter().Import(args[2],new ImportOptions{ReadPagePayloads=false});
 var window=new Terrain3DWindow(project,true);
 var method=typeof(Terrain3DWindow).GetMethod("ApplyObjTerrainFromGpuCore",BindingFlags.Instance|BindingFlags.NonPublic)!;
 method.Invoke(window,[new GpuObjTerrainImportDefinition(prepared,2,false,32,0,package.SeaLevel,true,true,package.Biome,Path.GetFileNameWithoutExtension(args[1]))]);
 var validation=new Anno1800IslandTool.Pipeline.Validation.IslandValidator().Validate(project);
 Check(!validation.HasErrors,validation.ToDisplayText());
 new IslandExporter().Export(project,args[3]);
 var reopened=new IslandImporter().Import(args[3],new ImportOptions{ReadPagePayloads=false});
 Check(reopened.Root.MapSize==package.Size,"size roundtrip");
 Check(reopened.Metadata.IslandInternalName==WorldMachineCleanImport.ValidateName(Path.GetFileNameWithoutExtension(args[1])),"name roundtrip");
 Check(reopened.WorldMachineImport?.Biome==package.Biome,"biome roundtrip");
 if (package.Files.TryGetValue("textures/surface.png",out var regionalSurface))
 {
     var expected=WorldMachineImport.ResolveMaterials(package,project).Ids;
     Check(reopened.WorldMachineImport!.NativeMaterialBlending && expected.Length==6 && expected.SequenceEqual(reopened.WorldMachineImport.MaterialIds),"regional palette roundtrip");
     Check(project.Rd3d.MaterialMap.PackedMaterialIds.SequenceEqual(reopened.Rd3d.MaterialMap.PackedMaterialIds) && project.Rd3d.MaterialMap.PackedMaterialAlphas.SequenceEqual(reopened.Rd3d.MaterialMap.PackedMaterialAlphas),"paint roundtrip");
     using var zip=ZipFile.OpenRead(args[3]);
     using var saved=zip.GetEntry(WorldMachineImport.Root+"textures/surface.png")!.Open();using var bytes=new MemoryStream();saved.CopyTo(bytes);
     Check(regionalSurface.SequenceEqual(bytes.ToArray()),"regional surface roundtrip");
 }
 Console.WriteLine($"PASS full named import and ZIP reopen: {project.Metadata.IslandInternalName}, {package.Size}, {package.Biome}");window.Close();return;
 }
 if(args[0]=="--resize-material-heightmap"){
 var project=new IslandImporter().Import(args[1],new ImportOptions{ReadPagePayloads=false});
 var size=int.Parse(args[2]);
 IslandCanvasResizer.Resize(project,size);
 var expected=project.GameData.TerrainHeightMap.Samples.ToArray();
 new Anno1800IslandTool.Pipeline.Editing.IslandProjectEditor().ReplaceMaterialSet(project,project.EffectiveMaterialSetName,project.RawContent.MaterialSetText);
 Check(project.GameData.TerrainHeightMap.Width==size*2+1 && project.GameData.TerrainHeightMap.Height==size*2+1,"material change must preserve resized height dimensions");
 Check(expected.SequenceEqual(project.GameData.TerrainHeightMap.Samples),"material change must preserve every resized height sample");
 Console.WriteLine($"PASS resize {size} followed by material change: dimensions and all heights preserved");return;
 }
 if(args[0]=="--repair-lod"){
 var doc=System.Xml.Linq.XDocument.Load(args[1]);
 Check(TerrainTexturePageLayout.Normalize(doc),"layout must need repair");
 File.WriteAllText(args[2],doc.Root!.ToString(System.Xml.Linq.SaveOptions.DisableFormatting));
 Check(!TerrainTexturePageLayout.Normalize(doc),"idempotent layout");
 Console.WriteLine("PASS repair texture page dimensions");return;
 }
 if(args[0]=="--repair-pages"){
 var project=new IslandImporter().Import(args[1],new ImportOptions{ReadPagePayloads=false});
 var repairOutput=Path.GetFullPath(args[2]);Directory.CreateDirectory(repairOutput);
 using var archive=ZipFile.OpenRead(args[1]);
 var sourceDir=Path.Combine(repairOutput,"source");Directory.CreateDirectory(sourceDir);
 foreach(var entry in archive.Entries.Where(e=>e.FullName.StartsWith(WorldMachineImport.Root)&&!e.FullName.EndsWith("/"))){
 var dest=Path.Combine(sourceDir,entry.FullName[WorldMachineImport.Root.Length..]);Directory.CreateDirectory(Path.GetDirectoryName(dest)!);entry.ExtractToFile(dest,true);}
 var source=WorldMachinePackage.Read(sourceDir);
 source.Positions.Clear();source.Normals.Clear();source.Uvs.Clear();source.Triangles.Clear();
 foreach(var pair in project.MeshPages.Where(p=>p.Key.Lod==4).ToArray()){
 using var reader=new StreamReader(archive.GetEntry(pair.Value.OriginalRelativePath)!.Open());
 var page=new Anno1800IslandTool.Formats.Readers.MeshPageReader().Read(pair.Value.OriginalRelativePath,pair.Key,reader.ReadToEnd(),false);
 foreach(var cluster in page.Clusters){int offset=source.Positions.Count;
 foreach(var v in cluster.Vertices){source.Positions.Add(new(v.X/32f,v.WorldHeight+source.SeaLevel,v.Z/32f));source.Normals.Add(new(v.Attributes.Normal.X,v.Attributes.Normal.Y,v.Attributes.Normal.Z));source.Uvs.Add(new(v.X/(32f*source.Size),v.Z/(32f*source.Size)));}
 for(int i=0;i+2<cluster.Indices.Count;i+=3){int a=offset+cluster.Indices[i],b=offset+cluster.Indices[i+1],c=offset+cluster.Indices[i+2];var u=source.Positions[b]-source.Positions[a];var v=source.Positions[c]-source.Positions[a];
 if(Math.Abs(u.X*v.Z-u.Z*v.X)>.000001f)source.Triangles.Add((a,b,c));}
 }}
 // Repartition the intact LOD4 surface, including its existing river bed.
 WorldMachineImport.PrepareGeometryPages(project,source.Size);
 foreach(int lod in new[]{2,3}){
 ObjTerrainImporter.Import(project,source.MeshPath,new ObjTerrainImportOptions(lod,false,SourceSeaLevel:source.SeaLevel,WorldMachine:source));
 foreach(var page in project.MeshPages.Values.Where(p=>p.Key.Lod==lod)){
 var dest=Path.Combine(repairOutput,"meshes",lod.ToString(),$"{page.Key.X}x{page.Key.Y}.xml");Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
 File.WriteAllText(dest,new MeshPageXmlWriter().WriteFullPageFromModel(page));
 Check(page.Clusters.Any(c=>c.Indices.Count>0),"missing rebuilt page "+page.Key);
 }
 }
 Console.WriteLine("PASS rebuilt LOD2/3 from intact LOD4, with existing river surface; other files untouched");return;
 }
 if(args[0]=="--repair-preview"){
 var project=new IslandImporter().Import(args[1],new ImportOptions{ReadPagePayloads=false});
 var type=typeof(Terrain3DWindow).Assembly.GetType("Anno1800IslandTool.UI.IslandPreviewImages")!;
 type.GetMethod("Refresh",new[]{typeof(IslandProject)})!.Invoke(null,new object[]{project});
 foreach(var pair in project.GeneratedBinaryFileReplacements.Where(p=>p.Key.Contains("mapimage"))){var dest=Path.Combine(args[2],pair.Key);Directory.CreateDirectory(Path.GetDirectoryName(dest)!);File.WriteAllBytes(dest,pair.Value);}
 Console.WriteLine("PASS preview regeneration");return;
 }
 if(args[0]=="--repair-bounds"){
 var pages=Directory.GetFiles(args[2],"*.xml",SearchOption.AllDirectories).Select(path=>{
 int lod=int.Parse(Path.GetFileName(Path.GetDirectoryName(path)));var xy=Path.GetFileNameWithoutExtension(path).Split('x');
 return new Anno1800IslandTool.Formats.Readers.MeshPageReader().Read(path,new TerrainPageKey(lod,int.Parse(xy[0]),int.Parse(xy[1])),File.ReadAllText(path),false);}).ToArray();
 File.WriteAllText(args[3],TerrainVisibilityBounds.Apply(File.ReadAllText(args[1]),pages));
 Console.WriteLine("PASS synchronized rebuilt page visibility bounds");return;
 }
 if(args[0]=="--prepare"){
 var result=WorldMachinePreparation.PrepareIfNeeded(args[1]);Console.WriteLine(result);
 var prepared=WorldMachinePackage.Read(result);
 if(args.Length>2){var reference=WorldMachinePackage.Read(args[2]);
 Check(prepared.Positions.SequenceEqual(reference.Positions),"positions");Check(prepared.Normals.SequenceEqual(reference.Normals),"normals");Check(prepared.Uvs.SequenceEqual(reference.Uvs),"UV0");Check(prepared.Triangles.SequenceEqual(reference.Triangles),"indices");
 foreach(var name in new[]{"basecolor","orm","normal","weights"}){var a=WorldMachineImage.Read(prepared.Files["textures/"+name+".png"]);var b=WorldMachineImage.Read(reference.Files["textures/"+name+".png"]);Check(a.Width==b.Width&&a.Height==b.Height&&a.Rgba.SequenceEqual(b.Rgba),"pixels "+name);}
 foreach(var key in new[]{"schemaVersion","biome","units","upAxis","seaLevel","heightCeiling","horizontalSpan","bounds","heightRange","terrainProfile","weights","preserveGeometry","editorImportRequired","textures","vertices","triangles"})Check(Equivalent(prepared.Manifest.GetProperty(key),reference.Manifest.GetProperty(key)),"metadata "+key);
 Console.WriteLine("PASS native preparation vs Python reference: geometry, normals, UV, indices, all pixels and metadata "+prepared.Biome);}
 return;
 }
 if(args[0]=="--invalid"){
 var root=Path.GetFullPath(args[2]);Directory.CreateDirectory(root);
 var source=WorldMachinePackage.Read(args[1]);foreach(var file in source.Files){var target=Path.Combine(root,file.Key);Directory.CreateDirectory(Path.GetDirectoryName(target)!);File.WriteAllBytes(target,file.Value);}
 Check(WorldMachinePackage.Read(root).VerifiedHashes==5,"canonical saved package");
 var path=Path.Combine(root,"textures/weights.png");var bytes=File.ReadAllBytes(path);bytes[^1]^=1;File.WriteAllBytes(path,bytes);
 bool rejected=false;try{WorldMachinePackage.Read(root);}catch(InvalidDataException e){rejected=e.Message.Contains("SHA-256");}Check(rejected,"corrupt SHA rejected");
 Console.WriteLine("PASS canonical source reimport and corrupt SHA rejection");return;
 }
 if(args[0]=="--decode"){
 var tools=new IslandTools(args[3],args[4],args[5]);var converter=new NativeIslandConverter(tools,new IslandToolProcess(tools,args[6]));
 var work=Path.GetFullPath(args[2]);Directory.CreateDirectory(work);ZipFile.ExtractToDirectory(args[1],Path.Combine(work,"compiled"));
 var info=Directory.GetFiles(Path.Combine(work,"compiled"),"*.a7minfo",SearchOption.AllDirectories).Single();
 var decoded=converter.DecodeAsync(info,"test",Path.Combine(work,"decoded"),new Progress<string>(Console.WriteLine),CancellationToken.None).GetAwaiter().GetResult();
 var before=new IslandImporter().Import(args[7],new ImportOptions{ReadPagePayloads=true});var after=new IslandImporter().Import(decoded,new ImportOptions{ReadPagePayloads=true});
 Check(Signature(before)==Signature(after),"compiled geometry and shading roundtrip");Check(after.WorldMachineImport?.Biome==before.WorldMachineImport?.Biome,"compiled biome");
 Check(before.Rd3d.MaterialMap.PackedMaterialAlphas.SequenceEqual(after.Rd3d.MaterialMap.PackedMaterialAlphas),"compiled weights");
 Console.WriteLine("PASS binary Anno encode/decode: geometry, shading, biome, weights and source state");return;
 }
 if(args[0]=="--compile"){
 var tools=new IslandTools(args[3],args[4],args[5]);var converter=new NativeIslandConverter(tools,new IslandToolProcess(tools,args[6]));
 var zip=converter.EncodeAsync(Path.GetFullPath(args[1]),Path.GetFullPath(args[2]),new Progress<string>(Console.WriteLine),CancellationToken.None).GetAwaiter().GetResult();
 using var archive=ZipFile.OpenRead(zip);var links=archive.Entries.Where(e=>e.FullName.EndsWith(".xml.lnk")).ToArray();Check(links.Length>0,"compiled material links");
 foreach(var link in links){using var reader=new StreamReader(link.Open());Check(archive.GetEntry(reader.ReadToEnd()) is not null,"compiled link resolves");}
 Check(archive.Entries.Any(e=>e.FullName.EndsWith(WorldMachineImport.StatePath)),"compiled import state");
 Console.WriteLine("PASS compiled island, material-set links and source assets: "+zip);return;
 }

 var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
 var output=Path.GetFullPath(args[1]);Directory.CreateDirectory(output);
 foreach(var biome in (args.Length>3 && (args[3]=="--enbesa320" || args[3]=="--target-ar") ? new[]{"EN"} : new[]{"OW","NW","AR","EN"})){
 var input=Path.Combine(args[0],biome);bool native=args.Length>3 && args[3]=="--native";var selected=native?Path.Combine(input,"exports/island.glb"):Path.Combine(input,"island.anno.json");var source=WorldMachinePackage.Read(native?WorldMachinePreparation.PrepareIfNeeded(selected):input);
 Check(source.VerifiedHashes==5,"hash count");Check(source.Biome==biome,"biome");
 var alone=Path.Combine(output,biome+"-alone");Directory.CreateDirectory(alone);File.Copy(source.MeshPath,Path.Combine(alone,"island.glb"),true);
 var embedded=WorldMachinePackage.Read(Path.Combine(alone,"island.glb"));Check(embedded.Positions.SequenceEqual(source.Positions),"GLB alone positions");
 foreach(var name in new[]{"basecolor","orm","normal","weights"})Check(embedded.Files["textures/"+name+".png"].SequenceEqual(source.Files["textures/"+name+".png"]),"GLB image "+name);
 var target=args.Length>3 && args[3]=="--target-ar"?"AR":biome;var mapping=WorldMachineImport.ResolveMaterials(source,new IslandProject(),target);var baked=WorldMachineImport.Bake(source,mapping.Ids,mapping.Set.Materials.Select(m=>m.Id).ToArray(),target);
 for(int i=0;i<baked.Map.PackedMaterialAlphas.Length;i+=17)Check(TerrainMaterialPackEncoding.DecodeAlphaWeights(baked.Map.PackedMaterialAlphas[i]).Max()==31,"opaque foundation for ordered normalized weights");
 Console.WriteLine($"PASS {biome}: {source.Positions.Count} vertices, {source.Triangles.Count} triangles; hashes=5; standalone GLB+4 images; weights IDs={string.Join(',',mapping.Ids)}; Y={source.Minimum.Y-source.SeaLevel:F4}..{source.Maximum.Y-source.SeaLevel:F4}");
 if(args.Length>2){
 var project=new IslandImporter().Import(args[2],new ImportOptions{ReadPagePayloads=true});if(args.Length>3 && args[3]=="--enbesa320")IslandCanvasResizer.Resize(project,320);var window=new Terrain3DWindow(project,true);
 var method=typeof(Terrain3DWindow).GetMethod("ApplyObjTerrainFromGpu",BindingFlags.Instance|BindingFlags.NonPublic)!;
 int lod=project.MeshPages.Values.Where(p=>p.HasEditablePayload&&MeshPageClassifier.IsGeometryCandidateLod(p.Key)).Min(p=>p.Key.Lod);
  if(native){
 var before=Signature(project);var oldSize=project.Root.MapSize;var bad=Path.Combine(output,"invalid-"+biome);Directory.CreateDirectory(bad);File.Copy(selected,Path.Combine(bad,"island.glb"),true);
 bool rejected=false;try{method.Invoke(window,[new GpuObjTerrainImportDefinition(Path.Combine(bad,"island.glb"),lod,false,32,0,null,true,true)]);}catch(TargetInvocationException e){rejected=e.InnerException is InvalidDataException;}
 Check(rejected&&Signature(project)==before&&project.Root.MapSize==oldSize&&project.WorldMachineImport is null,"invalid raw input leaves project unchanged");Console.WriteLine("PASS missing weights: project unchanged");
 }
 Console.WriteLine("UI IMPORT "+biome);var report=(string)method.Invoke(window,[new GpuObjTerrainImportDefinition(selected,lod,false,32,0,null,true,true,target)])!;
 File.WriteAllText(Path.Combine(output,biome+"-report.txt"),report);
 Check(project.Root.MapSize==source.Size,"size");Check(project.WorldMachineImport?.SourceBiome==biome,"source biome retained");Check(project.WorldMachineImport?.Biome==target,"state");
 foreach(var page in project.MeshPages.Values.Where(p=>MeshPageClassifier.IsGeometryCandidateLod(p.Key)))foreach(var cluster in page.Clusters)foreach(var vertex in cluster.Vertices)
  Check(TerrainHeightEncoding.MeshRawToWorldHeight(vertex.Raw1)<=source.Maximum.Y-source.SeaLevel+.002f,"peak clipping or overshoot");
 var shadingSampler=new WorldMachineSampler(source);
 foreach(var page in project.MeshPages.Values.Where(p=>MeshPageClassifier.IsGeometryCandidateLod(p.Key)))
 foreach(var cluster in page.Clusters)foreach(var v in cluster.Vertices){
  if(!shadingSampler.Sample(v.X/32f,v.Z/32f,out _,out var expected,out _))continue;
  var actual=v.Attributes.Normal;
  Check(Math.Abs(actual.X-expected.X)<.012f && Math.Abs(Math.Abs(actual.Y)-expected.Y)<.012f && Math.Abs(actual.Z-expected.Z)<.012f,"source normals survive commit at every LOD");
 }
 Console.WriteLine("PASS source geometric normals survive final commit across all LODs");
 var signature=Signature(project);
 var zip=Path.Combine(output,biome+".zip");new IslandExporter().Export(project,zip);
 var reopened=new IslandImporter().Import(zip,new ImportOptions{ReadPagePayloads=true});Check(reopened.WorldMachineImport?.Biome==target,"state roundtrip");
 Check(Signature(reopened)==signature,"all vertex fields and indices roundtrip");
 var footprint=ActiveMapGridMaskCodec.Decode(project.Root.ActiveMapGrid,project.Root.ActiveMapGridBits,project.Root.ActiveMapRect);
 Check(footprint.Any(v=>v)&&footprint.Any(v=>!v),"automatic non-rectangular footprint");
 Check(project.Root.ActiveMapGridBits.SequenceEqual(reopened.Root.ActiveMapGridBits),"footprint roundtrip");
 Console.WriteLine($"FOOTPRINT {biome}: {footprint.Count(v=>v)}/{footprint.Length} active cells");
 Check(RegisteredCoasts.Read(reopened.RawContent.GameDataText).Count==0,"old coastlines removed");
 Check(reopened.MaterialSet!.Materials.Where(m=>mapping.Ids.Contains(m.Id)).All(m=>m.AlphaSharpness==0),"smooth private material set");
 Check(project.Rd3d.MaterialMap.PackedMaterialAlphas.SequenceEqual(reopened.Rd3d.MaterialMap.PackedMaterialAlphas),"material roundtrip");
 Check(reopened.WorldMachineImport!.BaseColorRgba.SequenceEqual(project.WorldMachineImport!.BaseColorRgba),"tint roundtrip");
 using(var archive=ZipFile.OpenRead(zip)){
 foreach(var name in source.Files.Keys)Check(archive.GetEntry(WorldMachineImport.Root+name)!=null,"source archive "+name);
 Check(archive.Entries.Any(e=>e.FullName.StartsWith("data/config/engine/material_sets/island_surface_")),"private material set exported");
 }
 Console.WriteLine("PASS "+biome+" UI import, ZIP save/reopen, source assets, material weights and colour atlas");window.Close();
 }
 }
 }
}
