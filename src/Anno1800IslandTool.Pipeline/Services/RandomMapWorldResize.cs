using Anno1800IslandTool.Core.Localization;
using System.Buffers.Binary;
using System.Xml.Linq;
namespace Anno1800IslandTool.Pipeline.Services;

/// <summary>Resizes native raw-hex session grids, optionally translating coordinates.
/// The exporter separately translates embedded AreaManagerData using TranslatePositions.</summary>
public static class RandomMapWorldResize
{
 private static int Int(XElement e)=>BinaryPrimitives.ReadInt32LittleEndian(Convert.FromHexString(e.Value));
 private static string Hex(int n)=>Convert.ToHexString(BitConverter.GetBytes(n));
 public static void Apply(XDocument doc,int newSize,int[] playable,int offset=0,bool clearHeights=false,bool trimEmptyBorder=false,IReadOnlyList<PassageSection>? sections=null)
 {
  var session=doc.Root?.Element("GameSessionManager")??throw new InvalidDataException(global::Anno1800IslandTool.Core.Localization.TextCatalog.T("Session native absente."));
  var terrain=session.Element("TerrainManager")??throw new InvalidDataException(global::Anno1800IslandTool.Core.Localization.TextCatalog.T("Terrain de session absent."));
  var size=terrain.Element("WorldSize")??throw new InvalidDataException(global::Anno1800IslandTool.Core.Localization.TextCatalog.T("Taille de session absente."));
  var bytes=Convert.FromHexString(size.Value);
  if(bytes.Length!=8)throw new InvalidDataException(global::Anno1800IslandTool.Core.Localization.TextCatalog.T("Taille de session invalide."));
  int old=BinaryPrimitives.ReadInt32LittleEndian(bytes),oldY=BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(4));
  if(old!=oldY || old<=0 || newSize<old || (newSize==old && !(trimEmptyBorder && offset>0)) || newSize>4096 || newSize%64!=0)throw new InvalidDataException(global::Anno1800IslandTool.Core.Localization.TextCatalog.T("Agrandissement de session non pris en charge."));
  if(offset<0 || offset>=newSize || offset%8!=0 || (offset+old>newSize && !trimEmptyBorder))throw new InvalidDataException(TextCatalog.T("Invalid session translation."));
  var height=terrain.Element("HeightMap")??throw new InvalidDataException(global::Anno1800IslandTool.Core.Localization.TextCatalog.T("Fond marin absent."));
  var h=Convert.FromHexString(height.Element("HeightMap")!.Value);
  if(h.Length<2)throw new InvalidDataException(global::Anno1800IslandTool.Core.Localization.TextCatalog.T("Fond marin incomplet."));
  Resize(height,"Width","Height","HeightMap",old*2+1,newSize*2+1,2,[1,246],offset*2,sections,2);
  if(clearHeights)height.Element("HeightMap")!.Value=new string('0',checked((newSize*2+1)*(newSize*2+1)*4));
  size.Value=Hex(newSize)+Hex(newSize);
  if(offset!=0)foreach(var camera in session.Descendants("EditorSavedCameraStates").Descendants("From"))
  {var tmp=new XDocument(new XElement("Root",new XElement(camera)));TranslatePositions(tmp,offset,"From",sections);camera.Value=tmp.Root!.Element("From")!.Value;}
  var settings=session.Element("SessionSettings")??throw new InvalidDataException(global::Anno1800IslandTool.Core.Localization.TextCatalog.T("Réglages de session absents."));
  settings.SetElementValue("PlayableArea",string.Concat(playable.Select(Hex)));
  var world=session.Element("WorldManager")??throw new InvalidDataException(global::Anno1800IslandTool.Core.Localization.TextCatalog.T("Grilles de session absentes."));
  foreach(var name in new[]{"FogOfWarGrid","Water","RiverGrid"})
   if(world.Element(name) is {} grid)Resize(grid,"x","y","bits",old,newSize,0,[0],offset,sections);
  if(world.Element("StreetMap") is {} streets)
  {
   if(streets.Element("StreetID") is {} ids)Resize(ids,"x","y","val",old,newSize,1,[0],offset,sections);
   // Mode records are format headers. Only data blocks carry absolute coordinates.
   if(streets.Element("VarMapData") is {} sparse){Check(sparse,"x","y",old);sparse.SetElementValue("x",Hex(newSize));sparse.SetElementValue("y",Hex(newSize));
    if(offset!=0)foreach(var block in sparse.Elements("block").Where(b=>b.Element("mode") is null))
    {
     var x=block.Element("x")!;var y=block.Element("y")!;
     int px=BinaryPrimitives.ReadUInt16LittleEndian(Convert.FromHexString(x.Value))+offset;
     int py=BinaryPrimitives.ReadUInt16LittleEndian(Convert.FromHexString(y.Value))+offset;
     var delta=PassageSection.RectangleDelta(px,py,px+16,py+16,sections);
     if(px+delta.X>=newSize||py+delta.Y>=newSize)throw new InvalidDataException(TextCatalog.T("Street block outside resized map."));
     x.Value=Convert.ToHexString(BitConverter.GetBytes(checked((ushort)(px+delta.X))));
     y.Value=Convert.ToHexString(BitConverter.GetBytes(checked((ushort)(py+delta.Y))));
    }
   }
  }
  if(world.Element("EnvironmentGrid")?.Element("EnvironmentGRid") is {} env)Resize(env,"x","y","val",old/4,newSize/4,1,[0],offset/4,sections,divisor:4);
  if(session.Element("AreaIDs") is {} areas)Resize(areas,"x","y","val",old,newSize,2,[1,0],offset,sections);
  foreach(var spawn in session.Element("SpawnAreaPoints")?.Elements()??[])
  {
   if(spawn.Element("m_XSize") is null)continue;
   Check(spawn,"m_XSize","m_YSize",old);
   var entries=spawn.Element("m_AreaPointGrid")?.Elements().ToArray()??[];
   if(entries.Length%2!=0)throw new InvalidDataException(global::Anno1800IslandTool.Core.Localization.TextCatalog.T("Zones d’apparition natives invalides."));
   for(int i=1;i<entries.Length;i+=2)
   {
    var indices=Convert.FromHexString(entries[i].Value);
    if(indices.Length%4!=0)throw new InvalidDataException(global::Anno1800IslandTool.Core.Localization.TextCatalog.T("Indices de zone invalides."));
    for(int j=0;j<indices.Length;j+=4)
    {
     int index=BinaryPrimitives.ReadInt32LittleEndian(indices.AsSpan(j,4));
     if(index<0 || index>=(long)old*old)throw new InvalidDataException(global::Anno1800IslandTool.Core.Localization.TextCatalog.T("Zone hors du monde."));
     int x=index%old+offset,y=index/old+offset;
     var delta=PassageSection.Shift(x,y,sections); x+=delta.X; y+=delta.Y;
     if(x>=newSize || y>=newSize)throw new InvalidDataException(TextCatalog.T("Spawn point outside resized map."));
     BinaryPrimitives.WriteInt32LittleEndian(indices.AsSpan(j,4),checked(y*newSize+x));
    }
    entries[i].Value=Convert.ToHexString(indices);
   }
   if(offset!=0)foreach(var rect in (spawn.Element("m_AreaRect")?.Elements().ToArray()??[]).Where((_,i)=>i%2==1))
   {
    var raw=Convert.FromHexString(rect.Value);if(raw.Length!=16)throw new InvalidDataException(TextCatalog.T("Invalid spawn rectangle."));
    for(int j=0;j<16;j+=4)BinaryPrimitives.WriteInt32LittleEndian(raw.AsSpan(j,4),checked(BinaryPrimitives.ReadInt32LittleEndian(raw.AsSpan(j,4))+offset));
    var delta=PassageSection.RectangleDelta(BitConverter.ToInt32(raw,0),BitConverter.ToInt32(raw,4),
      BitConverter.ToInt32(raw,8)+1,BitConverter.ToInt32(raw,12)+1,sections);
    for(int j=0;j<16;j+=4)BinaryPrimitives.WriteInt32LittleEndian(raw.AsSpan(j,4),checked(BitConverter.ToInt32(raw,j)+(j%8==0?delta.X:delta.Y)));
    rect.Value=Convert.ToHexString(raw);
   }
   spawn.SetElementValue("m_XSize",Hex(newSize));spawn.SetElementValue("m_YSize",Hex(newSize));
  }
 }
 public static void TranslatePositions(XDocument doc,int offset,string element="Position",IReadOnlyList<PassageSection>? sections=null)
 {
  foreach(var node in doc.Descendants(element))
  {
   var b=Convert.FromHexString(node.Value);if(b.Length!=12 && b.Length!=8)throw new InvalidDataException(TextCatalog.T("Invalid spatial coordinate."));
   // Walking reservations store horizontal X/Z pairs; object positions use X/Y/Z.
   int zIndex=b.Length-4;
   float x=BitConverter.ToSingle(b,0)+offset, z=BitConverter.ToSingle(b,zIndex)+offset;
   var delta=PassageSection.Shift(x,z,sections);
   BitConverter.GetBytes(x+delta.X).CopyTo(b,0);BitConverter.GetBytes(z+delta.Y).CopyTo(b,zIndex);
   node.Value=Convert.ToHexString(b);
  }
 }
 private static void Check(XElement grid,string x,string y,int expected)
 {
  if(grid.Element(x) is not {} a||grid.Element(y) is not {} b||Int(a)!=expected||Int(b)!=expected)throw new InvalidDataException(global::Anno1800IslandTool.Core.Localization.TextCatalog.T("Dimensions de grille inattendues : ")+grid.Name);
 }
 private static void Resize(XElement grid,string x,string y,string data,int old,int size,int cell,byte[] fill,int offset=0,IReadOnlyList<PassageSection>? sections=null,int factor=1,int divisor=1)
 {
  Check(grid,x,y,old);
  if(grid.Element(data) is null && cell>0 && grid.Elements("block").Any())
  {
   var decoded=new XElement(grid);
   foreach(var leaf in decoded.Descendants().Where(e=>!e.HasElements))
   {
    var raw=Convert.FromHexString(leaf.Value);
    if(leaf.Name.LocalName is "x" or "y")leaf.Value=(raw.Length==2?BinaryPrimitives.ReadUInt16LittleEndian(raw):BinaryPrimitives.ReadInt32LittleEndian(raw)).ToString();
    else if(leaf.Name.LocalName is "mode" or "SparseEnabled")leaf.Value=raw.Length==0?"0":raw[0].ToString();
    else leaf.Value=string.Join(" ",raw);
   }
   var dense=GameplayGridCodec.Read(decoded,cell);
   grid.RemoveNodes();grid.Add(new XElement(x,Hex(old)),new XElement(y,Hex(old)),new XElement(data,Convert.ToHexString(dense.Data)));
  }
  var node=grid.Element(data)??throw new InvalidDataException(global::Anno1800IslandTool.Core.Localization.TextCatalog.T("Grille sans données."));
  var original=Convert.FromHexString(node.Value);
  // Bit grids are padded to 32-bit rows. Session sizes are multiples of 64.
  int oldStride=cell==0?((old+31)/32)*4:checked(old*cell),stride=cell==0?((size+31)/32)*4:checked(size*cell);
  if(original.Length!=checked(oldStride*old))throw new InvalidDataException(global::Anno1800IslandTool.Core.Localization.TextCatalog.T("Longueur de grille inattendue : ")+grid.Name);
  var next=new byte[checked(stride*size)];
  if(fill.Any(b=>b!=0))for(int i=0;i<next.Length;i++)next[i]=fill[i%fill.Length];
  int rows=Math.Min(old,size-offset), start=cell==0?offset/8:offset*cell;
  int count=Math.Min(oldStride,stride-start);
  for(int row=0;row<old;row++)
  {
   int copied=row<rows?count:0;
   if(copied>0)Buffer.BlockCopy(original,row*oldStride,next,(row+offset)*stride+start,copied);
   // A previous Passage export padded its east and north borders with empty sea.
   // Reuse that canvas only when everything that would be clipped is still padding.
   for(int col=copied;col<oldStride;col++)
    if(original[row*oldStride+col]!=fill[col%fill.Length])throw new InvalidDataException(
     global::Anno1800IslandTool.Core.Localization.TextCatalog.T("La bordure à déplacer contient des données de terrain.")+" "+grid.Name);
  }
  if(sections!=null)foreach(var section in sections)section.ExchangeRows(next,stride,cell,factor,divisor);
  node.Value=Convert.ToHexString(next);grid.SetElementValue(x,Hex(size));grid.SetElementValue(y,Hex(size));
 }
}
