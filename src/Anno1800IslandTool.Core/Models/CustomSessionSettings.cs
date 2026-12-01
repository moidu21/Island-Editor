namespace Anno1800IslandTool.Core.Models;
public sealed class CustomSessionSettings
{
 public const int MaximumRegionSize = 3072;
 public int Guid { get; set; }
 public string Biome { get; set; } = "";
 public string Name { get; set; } = Anno1800IslandTool.Core.Localization.TextCatalog.T("Ma région");
 public double X { get; set; } = 10;
 public double Z { get; set; } = 3;
 public double Rotation { get; set; }
 public double MaritimeFaceAngle { get; set; }
 public int LayoutSeed { get; set; } = 1;
 public int RegionSize { get; set; } = 2304;
 public List<RegionIslandPosition> IslandPositions { get; set; } = new();
 public RegionShipPoint? ShipSpawn { get; set; }
 public bool EnableShipPoint { get; set; }
 public Dictionary<int,string> ExitDirections { get; set; } = new();
 public Dictionary<int,List<RegionRoutePoint>> RouteWaypoints { get; set; } = new();
 public Dictionary<int,RegionRoutePoint> RouteDepartures { get; set; } = new();
 public Dictionary<int,RegionRoutePoint> RouteArrivals { get; set; } = new();
 public bool PreserveLayout { get; set; }
 public List<RegionFixedIsland> FixedIslands { get; set; } = new();
 public List<string> Merchants { get; set; } = new();
 public int MerchantCount { get; set; }
 public bool IncludePirates { get; set; }
 public string SourceMap { get; set; } = "";
 public string Prefix => "islandtool_session_"+Guid+"_";
 public string MapPath => $"data/sessions/maps/islandtool/session_{Guid}/session_{Guid}.a7t";
 public CustomSessionSettings Copy(){var copy=(CustomSessionSettings)MemberwiseClone();copy.ExitDirections=new(ExitDirections);copy.RouteArrivals=new(RouteArrivals);copy.RouteDepartures=new(RouteDepartures);copy.RouteWaypoints=RouteWaypoints.ToDictionary(p=>p.Key,p=>p.Value.Select(v=>v with {}).ToList());copy.ShipSpawn=ShipSpawn is null?null:ShipSpawn with {};copy.FixedIslands=FixedIslands.Select(i=>i with {}).ToList();copy.Merchants=Merchants.ToList();copy.IslandPositions=IslandPositions.Select(p=>p with {}).ToList();return copy;}
 public string? Validate(int islandGuid)
 {
  if(Guid<=0 || Guid>=int.MaxValue-256 || Guid==islandGuid || Guid+1==islandGuid)return Anno1800IslandTool.Core.Localization.TextCatalog.T("La région nécessite deux GUID consécutifs, différents de celui de l’île.");
  if(string.IsNullOrWhiteSpace(Name)||Name.Length>80)return Anno1800IslandTool.Core.Localization.TextCatalog.T("Saisissez un nom de région (80 caractères maximum).");
  if(!double.IsFinite(X)||!double.IsFinite(Z)||Math.Abs(X)>40||Math.Abs(Z)>40||!double.IsFinite(Rotation))return Anno1800IslandTool.Core.Localization.TextCatalog.T("Position de région invalide.");
  if(RegionSize is not (2048 or 2304 or 2560 or 2816 or MaximumRegionSize))return Anno1800IslandTool.Core.Localization.TextCatalog.T("Taille de région non prise en charge.");
  if(SourceMap.Length>0 && (!SourceMap.StartsWith("data/",StringComparison.Ordinal)||!SourceMap.EndsWith(".a7t",StringComparison.Ordinal)||SourceMap.Split('/').Contains("..")))return Anno1800IslandTool.Core.Localization.TextCatalog.T("Ressource de carte invalide.");
  return null;
 }
}

public sealed record RegionFixedIsland(int Guid,string Name,string Path,int Width){public string SlotLabel=>"fixed:"+Guid;public string SlotId=>SlotLabel+":0";public override string ToString()=>Name+" · "+Width+" × "+Width;}
public sealed record RegionShipPoint(int X,int Y);
public sealed record RegionIslandPosition(string Id,int X,int Y);

public sealed record RegionRoutePoint(double X,double Z);
