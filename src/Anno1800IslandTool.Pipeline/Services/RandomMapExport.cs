using System.Security.Cryptography;

using System.Text;

using System.Xml;

using System.Xml.Linq;

using Anno1800IslandTool.Core.Models;

using Anno1800IslandTool.Pipeline.Export;

using Anno1800IslandTool.Formats.Readers;

namespace Anno1800IslandTool.Pipeline.Services;



public sealed class RandomMapExport(IslandTools tools,IslandToolProcess process)

{

 private static readonly SemaphoreSlim Gate=new(1,1);

 public static string[] MapPaths(string assetsPath,string region)

 {

  var paths=new HashSet<string>(StringComparer.OrdinalIgnoreCase);

  using var reader=XmlReader.Create(assetsPath,new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit});

  while(!reader.EOF)

  {

   if(reader.NodeType!=XmlNodeType.Element||reader.Name!="Asset"){reader.Read();continue;}

   var asset=(XElement)XNode.ReadFrom(reader);

   var map=asset.Element("Values")?.Element("MapTemplate");

   if(map?.Element("TemplateRegion")?.Value!=region)continue;

   foreach(var name in new[]{"TemplateFilename","EnlargedTemplateFilename"})

   {

    var path=map.Element(name)?.Value.Replace('\\','/');

    if(path is not null && path.Contains("/sessions/maps/",StringComparison.OrdinalIgnoreCase) && !path.Contains("/scenario",StringComparison.OrdinalIgnoreCase) && !path.Contains("/green_game_jam/",StringComparison.OrdinalIgnoreCase))paths.Add(Path.ChangeExtension(path,"a7tinfo"));

   }

  }

  if(paths.Count==0)throw new InvalidDataException(global::Anno1800IslandTool.Core.Localization.TextCatalog.T("Aucune carte du jeu trouvée pour la région ")+region);

  return paths.Order(StringComparer.Ordinal).ToArray();

 }

 public async Task ApplyAsync(RandomIslandSettings settings,int activeSize,string gameFolder,string compiledRoot,string work,IProgress<string>? progress,CancellationToken token,string? existingModRoot=null,int? terrainSize=null)

 {

  var custom = settings.CustomSession;
  if (!settings.Enabled || custom == null) return;

  var archives=GameIslandCatalog.Archives(gameFolder);

  var signature=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join("|",archives.Select(p=>p+new FileInfo(p).Length+File.GetLastWriteTimeUtc(p).Ticks)))));

  var cache=Path.Combine(Path.GetDirectoryName(work)!,"random-map-cache",signature);

  await Gate.WaitAsync(token);

  try

  {

   Directory.CreateDirectory(cache);

   if(!File.Exists(Path.Combine(cache,"complete")))

   {

    for(int i=0;i<archives.Length;i++)

    {

     progress?.Report(global::Anno1800IslandTool.Core.Localization.TextCatalog.F($"Préparation des cartes régionales : {i+1}/{archives.Length}"));

     await process.RdaAsync(cache,["extract","-f",archives[i],"-o",cache,"--filter",@"(?i)(\.a7tinfo$|\.a7minfo$|^data/config/export/main/asset/assets\.xml$)","-y","-n"],token);

    }

    token.ThrowIfCancellationRequested();File.WriteAllText(Path.Combine(cache,"complete"),signature);

   }

  }

  finally{Gate.Release();}

  var paths=MapPaths(GameIslandCatalog.SafePath(cache,RandomIslandIntegration.AssetsPath),settings.Region);

  int mapSize = terrainSize ?? activeSize;
  string currentPool = IslandTemplatePools.LayoutLabel(mapSize, activeSize, custom);
  var worldRoot=await CustomSessionExport.PrepareAsync(process,gameFolder,Path.Combine(RdaGameResources.WorkspaceFolder,"session-worldmap"),progress,token);
  new SessionWorldMap(GameIslandCatalog.SafePath(worldRoot,RandomIslandIntegration.AssetsPath),GameIslandCatalog.SafePath(worldRoot,SessionWorldMap.WorldFile)).SetMaritimeFace(custom);

  if(custom.RegionSize is not (2048 or 2304 or 2560 or 2816 or CustomSessionSettings.MaximumRegionSize))throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Choisissez une taille de région comprise entre 2048 et 3072 dans la fenêtre de création de région."));

  // Select a technical container internally; its story layout is never used.

  string? path = null;
  XDocument? template = null;
  string probe = Path.Combine(work,"region-container");
  Directory.CreateDirectory(probe);
  string format = Path.Combine(Path.GetDirectoryName(tools.FileDbReader)!,"FileFormats","a7tinfo.xml");
  foreach (var candidate in paths.OrderBy(p => Path.ChangeExtension(p,"a7t") == custom.SourceMap ? 0 : 1))
  {
   string file = Path.Combine(probe,Path.GetFileName(candidate));
   File.Copy(GameIslandCatalog.SafePath(cache,candidate),file,true);
   await process.FileDbAsync(probe,["decompress","-f",file,"-i",format,"-y"],token);
   var document = XDocument.Load(Path.ChangeExtension(file,"xml"));
   var dimensions = MapPlacement.Numbers(document.Descendants("MapTemplate").Single().Element("Size")!.Value);
   if (dimensions[0] != dimensions[1] || dimensions[0] > custom.RegionSize) continue;
   path = candidate;
   template = document;
   break;
  }
  if (path == null || template == null) throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Aucun conteneur de carte compatible avec cette taille et ce biome."));
  custom.SourceMap = Path.ChangeExtension(path,"a7t");
  string OutputPath(string source) => Path.ChangeExtension(custom.MapPath,Path.GetExtension(source));

  var stage=Path.Combine(work,"adapted-maps");Directory.CreateDirectory(stage);

  var sizes=new Dictionary<string,int>(StringComparer.OrdinalIgnoreCase);

  var slotFootprints=new Dictionary<string,int>(StringComparer.Ordinal);

  var poolAssets=new Dictionary<string,string>(StringComparer.Ordinal);

  var poolWidths=new Dictionary<string,int>(StringComparer.Ordinal);

  var modIslands=new Dictionary<int,RegionFixedIsland>();

  // Pool membership is native. Local records supply dimensions and choices for fixed placement.

  foreach(var modRoot in new[]{existingModRoot,compiledRoot}.Where(p=>p is not null).Distinct())

  {

   var assets=GameIslandCatalog.SafePath(modRoot!,RandomIslandIntegration.AssetsPath);

   if(!File.Exists(assets))continue;

   foreach(var island in XDocument.Load(assets).Descendants("RandomIsland"))

   {

    if(island.Element("IslandRegion")?.Value!=settings.Region)continue;

    var label=island.Element("AllowedIslandTemplateLabel")?.Value;var file=island.Element("FilePath")?.Value;

    if(file is null)continue;

    var layoutLabel = IslandTemplatePools.LayoutLabelForAsset(label, custom);

    if(layoutLabel is null)continue;

    var guid=island.Parent?.Element("Standard")?.Element("GUID")?.Value??file;

    var relative=Path.ChangeExtension(file,"a7minfo");var info=GameIslandCatalog.SafePath(stage,relative);

    Directory.CreateDirectory(Path.GetDirectoryName(info)!);File.Copy(GameIslandCatalog.SafePath(modRoot!,relative),info,true);

    await process.FileDbAsync(stage,["decompress","-f",info,"-i",Path.Combine(tools.Formats,"a7minfo.xml"),"-y"],token);

    var width=new IslandRootReader().Read(File.ReadAllText(Path.ChangeExtension(info,"xml"))).MapSize;

    sizes[file]=width;

    if(int.TryParse(guid,out int assetGuid))modIslands[assetGuid]=new(assetGuid,island.Parent?.Element("Standard")?.Element("Name")?.Value??guid,file,width);


    poolAssets[guid]=layoutLabel;poolWidths[guid]=width;

   }

  }


  if(!modIslands.TryGetValue(settings.Guid,out var exportedIsland))throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Île fixe absente du mod : ")+settings.Guid);

  CustomRegionLayout.PrepareExportedIsland(custom,exportedIsland,currentPool);

  foreach(var chosen in custom.FixedIslands.ToArray())

  {

   var source=new[]{compiledRoot,existingModRoot}.Where(r=>r is not null).Select(r=>GameIslandCatalog.SafePath(r!,chosen.Path)).FirstOrDefault(File.Exists)??throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Île fixe absente du mod : ")+chosen.Name);

   var info=Path.Combine(stage,"fixed-"+chosen.Guid+".a7minfo");File.Copy(Path.ChangeExtension(source,"a7minfo"),info,true);

   await process.FileDbAsync(stage,["decompress","-f",info,"-i",Path.Combine(tools.Formats,"a7minfo.xml"),"-y"],token);

   var width=new IslandRootReader().Read(File.ReadAllText(Path.ChangeExtension(info,"xml"))).MapSize;

   custom.FixedIslands[custom.FixedIslands.IndexOf(chosen)]=chosen with{Width=width};sizes[chosen.Path]=width;poolAssets.Remove(chosen.Guid.ToString());

  }


  foreach(var pool in poolAssets.GroupBy(p=>p.Value))slotFootprints[pool.Key]=pool.Max(p=>poolWidths[p.Key]);

  slotFootprints[RegionalPlacement.LargeLimit] = CustomRegionLayout.VanillaLargeFootprint;
  slotFootprints["$npc_ThirdParty"] = 128;
  slotFootprints["$npc_Pirate"] = 256;

  var reports=new List<string>();
  token.ThrowIfCancellationRequested();
  progress?.Report(global::Anno1800IslandTool.Core.Localization.TextCatalog.T("Création de la carte de la région personnalisée : ")+custom.Name);
  var local = Path.Combine(stage,Path.GetFileName(path));
  var xml = Path.ChangeExtension(local,"xml");
  foreach (var id in custom.Merchants)
  {
   var merchant = RegionMerchants.Get(id);
   sizes[merchant.Path] = merchant.Width;
  }
  RandomMapLayout.Result result;
  try
  {
   var label=currentPool;
   var counts=poolAssets.Values.GroupBy(v=>v).ToDictionary(g=>g.Key,g=>g.Count());

   if(!custom.FixedIslands.Any(i=>i.Guid==settings.Guid))counts[label]=Math.Max(1,counts.GetValueOrDefault(label));

   var planned=CustomRegionLayout.Build(template,custom,slotFootprints,counts);

   reports.Add(path+Anno1800IslandTool.Core.Localization.TextCatalog.T(" : emplacements personnalisés — ")+string.Join(", ",planned.Descendants("TemplateElement").Where(RegionalPlacement.Random).Select(n=>n.Element("Element")?.Element("IslandLabel")?.Value).Where(l=>l is not null&&l.StartsWith("islandtool_",StringComparison.Ordinal)).GroupBy(l=>l).OrderBy(g=>g.Key).Select(g=>g.Key+" : "+g.Count())));

   var position=MapPlacement.Numbers(planned.Descendants("TemplateElement").First(n=>n.Element("Element")?.Element("IslandLabel")?.Value==label || custom.FixedIslands.Any(i=>(i.Guid==settings.Guid || label==IslandTemplatePools.SharedLabel && i.Width==768) && i.Path==n.Element("Element")?.Element("MapFilePath")?.Value)).Element("Element")!.Element("Position")!.Value);

   result=new(planned,0,position[0],position[1],MapPlacement.Footprint(label,slotFootprints));
  }

  catch(InvalidDataException ex){throw new InvalidDataException(path+" : "+ex.Message,ex);}

  var originalSize=int.Parse(template.Descendants("MapTemplate").Single().Element("Size")!.Value.Split(' ')[0]);

  var newSize=int.Parse(result.Document.Descendants("MapTemplate").Single().Element("Size")!.Value.Split(' ')[0]);

  await Gate.WaitAsync(token);

  try

  {

   var marker=Path.Combine(cache,"worlds-editors-"+settings.Region+"-"+Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(path)))[..12]+".complete");

   if(!File.Exists(marker))

   {

    var filter="(?i)^(?:"+string.Join("|",new[]{Path.ChangeExtension(path,"a7t"),Path.ChangeExtension(path,"a7te")}.Select(System.Text.RegularExpressions.Regex.Escape))+")$";

    for(int i=0;i<archives.Length;i++)

    {

     progress?.Report(global::Anno1800IslandTool.Core.Localization.TextCatalog.F($"Lecture des mondes {settings.Region} : {i+1}/{archives.Length}"));

     await process.RdaAsync(cache,["extract","-f",archives[i],"-o",cache,"--filter",filter,"-y","-n"],token);

    }

    token.ThrowIfCancellationRequested();File.WriteAllText(marker,"1");

   }

  }

  finally{Gate.Release();}


  var worldPath=Path.ChangeExtension(path,"a7t");

  var pack=Path.Combine(stage,"world-"+Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(path)))[..16]);Directory.CreateDirectory(pack);


  await process.RdaAsync(pack,["extract","-f",GameIslandCatalog.SafePath(cache,worldPath),"-o",pack,"--filter",".*","-y","-n"],token);

  var data=Path.Combine(pack,"gamedata.data");

  await process.FileDbAsync(pack,["decompress","-f",data,"-y"],token);

  var gameXml=Path.ChangeExtension(data,"xml");var gameDoc=XDocument.Load(gameXml);

  gameDoc.Root!.Element("GameSessionManager")!.Element("SessionSettings")!.SetElementValue("EditorSessionGUID",Convert.ToHexString(BitConverter.GetBytes(custom.Guid)));

  var playable=result.Document.Descendants("PlayableArea").Single().Value.Split(' ').Select(int.Parse).ToArray();

  if(newSize!=originalSize)RandomMapWorldResize.Apply(gameDoc,newSize,playable,0,false);
  else gameDoc.Root!.Element("GameSessionManager")!.Element("SessionSettings")!.SetElementValue("PlayableArea",string.Concat(playable.Select(v=>Convert.ToHexString(BitConverter.GetBytes(v)))));
  var editorPath=Path.ChangeExtension(path,"a7te");

  var previousEditor=GameIslandCatalog.SafePath(cache,editorPath);

  var editorDoc=RegionalMapLayout.ResizeEditor(File.Exists(previousEditor)?XDocument.Load(previousEditor):null,newSize);

  var editorOut=GameIslandCatalog.SafePath(compiledRoot,OutputPath(editorPath));Directory.CreateDirectory(Path.GetDirectoryName(editorOut)!);

  File.WriteAllText(editorOut,editorDoc.Root!.ToString());

  File.WriteAllText(gameXml,gameDoc.Root!.ToString(SaveOptions.DisableFormatting));

  gameDoc=null;

  await process.FileDbAsync(pack,["compress","-f",gameXml,"-c","2","-o","data","-y"],token);

  // Keep the original non-gamedata components; the XML is only a work file.

  File.Delete(gameXml);

  var packed=GameIslandCatalog.SafePath(compiledRoot,OutputPath(worldPath));Directory.CreateDirectory(Path.GetDirectoryName(packed)!);

  var arguments=new List<string>{"pack","-v","2","-f"};arguments.AddRange(Directory.GetFileSystemEntries(pack).Select(Path.GetFileName)!);

  arguments.AddRange(["-r","-o",packed,"-y","-n"]);await process.RdaAsync(pack,arguments,token);

  if(!File.Exists(packed))throw new InvalidDataException(global::Anno1800IslandTool.Core.Localization.TextCatalog.T("Monde agrandi non produit : ")+worldPath);

  RegionalPlacement.Validate(result.Document,p=>sizes[p],slotFootprints);

  MapPlacement.Validate(result.Document,p=>sizes[p],slotFootprints);

  foreach(var l in result.Document.Descendants("IslandLabel"))l.Value=IslandTemplatePools.NativeLabel(l.Value,custom);

  File.WriteAllText(xml,result.Document.Root!.ToString());

  await process.FileDbAsync(stage,["compress","-f",xml,"-i",format,"-c","2","-o","a7tinfo","-y"],token);

  if(!File.Exists(local)||new FileInfo(local).Length<40)throw new InvalidDataException(global::Anno1800IslandTool.Core.Localization.TextCatalog.T("Carte non compilée : ")+path);

  // Verify native round trip before adding anything to the final ZIP.

  await process.FileDbAsync(stage,["decompress","-f",local,"-i",format,"-y"],token);

  var reread=XDocument.Load(xml);

  if(!XNode.DeepEquals(result.Document.Root,reread.Root))throw new InvalidDataException(global::Anno1800IslandTool.Core.Localization.TextCatalog.T("Vérification native de la carte échouée : ")+path);

  var target=GameIslandCatalog.SafePath(compiledRoot,OutputPath(path));Directory.CreateDirectory(Path.GetDirectoryName(target)!);File.Copy(local,target,true);

  reports.Add(global::Anno1800IslandTool.Core.Localization.TextCatalog.F($"{path}: emplacement {result.X},{result.Y}, réserve {result.Footprint}; monde {originalSize} → {newSize}; {result.Removed} île(s) ordinaire(s) retirée(s). Îles fixes et spéciales conservées."));

  reports.Add(Anno1800IslandTool.Core.Localization.TextCatalog.T("Région indépendante : gabarit nettoyé, sans îles fixes scénarisées, étiquettes scénarisées ni tiers placés automatiquement."));

  File.WriteAllLines(Path.Combine(compiledRoot,"cartes-adaptees.txt"),reports);


  await CustomSessionExport.ApplyAsync(settings,gameFolder,compiledRoot,process,progress,token);

 }

}

