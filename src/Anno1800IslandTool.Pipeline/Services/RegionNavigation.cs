using Anno1800IslandTool.Core.Models;
namespace Anno1800IslandTool.Pipeline.Services;
public sealed record RegionTravelDestination(int Id,string Name,string Direction);
public static class RegionNavigation
{
 public static readonly string[] Directions=["NorthWest","NorthEast","SouthWest","SouthEast"];
 public static string Exit(CustomSessionSettings settings,int destination,string automatic){var direction=settings.ExitDirections.GetValueOrDefault(destination,automatic);if(!Directions.Contains(direction))throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Direction maritime invalide."));return direction;}
 public static bool Safe(RegionShipPoint p,IReadOnlyList<CustomRegionLayout.Slot> slots,int size)=>p.X%8==0&&p.Y%8==0&&p.X>=32&&p.Y>=32&&p.X+32<=size&&p.Y+32<=size&&!slots.Any(s=>p.X+32>s.X-16&&p.X<s.X+s.Width+16&&p.Y+32>s.Y-16&&p.Y<s.Y+s.Width+16);
 public static bool NearEdge(RegionShipPoint p,int size)=>Math.Min(Math.Min(p.X,p.Y),Math.Min(size-32-p.X,size-32-p.Y))<=96;
 public static RegionShipPoint Spawn(CustomSessionSettings settings,IReadOnlyList<CustomRegionLayout.Slot> slots){if(settings.ShipSpawn is not null){if(!Safe(settings.ShipSpawn,slots,settings.RegionSize)||!NearEdge(settings.ShipSpawn,settings.RegionSize))throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Le point bateau doit rester près d’un bord et à distance des îles. Déplacez-le ou rétablissez son placement automatique."));return settings.ShipSpawn;}
 double angle=(settings.Rotation+settings.MaritimeFaceAngle)*Math.PI/180;double dx=Math.Sin(angle),dy=Math.Cos(angle),radius=(settings.RegionSize/2d-48)/Math.Max(Math.Abs(dx),Math.Abs(dy));double targetX=settings.RegionSize/2d+dx*radius-16,targetY=settings.RegionSize/2d+dy*radius-16;
 RegionShipPoint? best=null;double distance=double.MaxValue;for(int y=32;y+32<=settings.RegionSize;y+=32)for(int x=32;x+32<=settings.RegionSize;x+=32){var p=new RegionShipPoint(x,y);if(!NearEdge(p,settings.RegionSize))continue;double d=Math.Pow(x-targetX,2)+Math.Pow(y-targetY,2);if(d<distance&&Safe(p,slots,settings.RegionSize)){best=p;distance=d;}}return best??throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Aucun point bateau libre."));}
}
