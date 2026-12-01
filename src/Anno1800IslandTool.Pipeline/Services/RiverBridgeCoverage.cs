using System.Xml.Linq;

namespace Anno1800IslandTool.Pipeline.Services;

internal static class RiverBridgeCoverage
{
    // On native islands a crossing belongs to the same construction area as both approaches.
    // Water's set bit denotes island ground, including the submerged bed of an inland river.
    internal static void Apply(XDocument document, int size, bool[] channel,int maximumSpan)
    {
        var area=document.Descendants("GameSessionManager").Elements("AreaIDs").FirstOrDefault();
        var water=document.Descendants("WorldManager").Elements("Water").FirstOrDefault();
        if (area is null || water?.Element("bits") is not { } bits ||
            (int?)water.Element("x")!=size || (int?)water.Element("y")!=size ||
            (int?)area.Element("x")!=size || (int?)area.Element("y")!=size) return;
        var grid=GameplayGridCodec.Read(area,2);
        var land=WaterMaskEncoding.Unpack(bits.Value.Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries).Select(byte.Parse).ToArray(),size,size);
        var crossings=new ushort[channel.Length];
        int Owner(int i) => grid.Data[2*i] | grid.Data[2*i+1]<<8;
        void Scan(int start,int step)
        {
            int lo=0;
            while(lo<size)
            {
                if(!channel[start+lo*step]) { lo++; continue; }
                int hi=lo+1;
                while(hi<size && channel[start+hi*step])hi++;
                if(lo>0 && hi<size && hi-lo<=maximumSpan)
                {
                    int left=start+(lo-1)*step,right=start+hi*step,owner=Owner(left);
                    if (land[left] && land[right] && (owner&8192)!=0 && Owner(right)==owner)
                        for(int k=lo;k<hi;k++)
                        {
                            int cell=start+k*step;
                            if(crossings[cell]==0) crossings[cell]=(ushort)owner;
                        }
                }
                lo=hi;
            }
        }
        for(int i=0;i<size;i++) { Scan(i*size,1); Scan(i,size); }
        bool changed=false;
        for(int i=0;i<channel.Length;i++)
        {
            int owner=crossings[i];
            if(owner==0 || (land[i] && Owner(i)==owner))continue;
            // Do not merge distinct plateaus or revive inactive (zero-owner) ocean cells.
            if(Owner(i)==0 || (Owner(i)&8192)!=0 && Owner(i)!=owner)continue;
            land[i]=true;grid.Data[2*i]=(byte)owner;grid.Data[2*i+1]=(byte)(owner>>8);
            changed=true;
        }
        if(!changed)return;
        area.ReplaceWith(GameplayGridCodec.Write("AreaIDs",grid));
        bits.Value=string.Join(" ",WaterMaskEncoding.Pack(land,size,size));
    }
}
