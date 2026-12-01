using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using Anno1800IslandTool.Core.Models;
using Anno1800IslandTool.Core.Terrain;

namespace Anno1800IslandTool.Pipeline.Services;

// World-space luminance gain sampled by both the streamed tint pages and the
// island-wide BC1 map. The native textures already supply the surface colour.
internal sealed class WorldMachineReliefTint
{
    private readonly float[] luminance;
    private readonly int size;
    private static readonly ulong[] blocks = Enumerable.Range(0,256).Select(EncodeGray).ToArray();
    private static readonly string[] tokens = blocks.Select(block => string.Join(" ",
        Enumerable.Range(0,4).Select(i => unchecked((short)(block >> (16*i))).ToString(CultureInfo.InvariantCulture)))).ToArray();

    public static WorldMachineReliefTint? From(IslandProject project)
    {
        var state = project.WorldMachineImport;
        if (state is null || state.Biome is not ("OW" or "NW" or "AR" or "EN") ||
            !(state.RegionalReliefTint || (state.TemperateReliefTint && state.Biome == "OW")) ||
            project.GameData.TerrainHeightMap is not { Width: >1, Height: >1, Samples.Length: >0 } heights)
            return null;
        return new(project.Root.MapSize, heights, state.Biome, state.RegionalReliefTint);
    }

    private WorldMachineReliefTint(int world, CoarseHeightMap heights, string biome, bool regional)
    {
        size = Math.Max(2, world + 1);
        luminance = new float[checked(size * size)];
        float[] terrain = new float[luminance.Length];
        Parallel.For(0,size,z => {
            for (int x=0; x<size; x++)
                terrain[z*size+x] = TerrainHeightEncoding.SampleCoarseHeightMapWorld(heights,
                    (double)x*(heights.Width-1)/(size-1), (double)z*(heights.Height-1)/(size-1));
        });
        float peak = Math.Max(12, terrain.Max());
        Parallel.For(0,size,z => {
            for (int x=0; x<size; x++)
            {
                int index=z*size+x;
                float h=terrain[index];
                if (h<=0) { luminance[index]=128; continue; }
                float dx=terrain[z*size+Math.Min(size-1,x+2)]-terrain[z*size+Math.Max(0,x-2)];
                float dz=terrain[Math.Min(size-1,z+2)*size+x]-terrain[Math.Max(0,z-2)*size+x];
                float slope=MathF.Sqrt(dx*dx+dz*dz)*.25f;
                float crest=Smooth(.10f,.57f,slope);
                if (h>14 && crest<1)
                {
                    float low=Math.Min(Math.Min(terrain[z*size+Math.Max(0,x-8)],terrain[z*size+Math.Min(size-1,x+8)]),
                        Math.Min(terrain[Math.Max(0,z-8)*size+x],terrain[Math.Min(size-1,z+8)*size+x]));
                    crest=Math.Max(crest,Smooth(1.2f,5,h-low));
                }
                // Large OW islands 09 and 10 have a median encoded luminance of
                // about 117 at 8–15 m, 145 at 15–22 m and 205 above 28 m.
                float meadow=(float)(19*MaterialFineNormals.Noise(x/513d,z/513d,24,113) +
                    9*MaterialFineNormals.Noise(x/513d,z/513d,83,233));
                float raised=Smooth(12,34,h+.80f*meadow/10);
                float gain=123+meadow-6*crest + raised*98*crest;
                if (regional)
                {
                    float crown = Smooth(.26f,.87f,h/peak);
                    float face = Smooth(.18f,.55f,slope);
                    float ribs = 0;
                    if (face > 0)
                    {
                        float west=terrain[z*size+Math.Max(0,x-6)], east=terrain[z*size+Math.Min(size-1,x+6)];
                        float north=terrain[Math.Max(0,z-6)*size+x], south=terrain[Math.Min(size-1,z+6)*size+x];
                        ribs = Math.Clamp((h-.25f*(west+east+north+south))/2.8f,-1,1)*face;
                        if (h>8 && ribs!=0)
                        {
                            // A long flute curves across its axis only. Its geometry already
                            // casts light and shade; reserve the extra tint for rounded forms.
                            int left=Math.Max(0,x-4), right=Math.Min(size-1,x+4);
                            int top=Math.Max(0,z-4)*size, bottom=Math.Min(size-1,z+4)*size;
                            float bendX = h-.5f*(west+east), bendZ = h-.5f*(north+south);
                            float diagonal=(terrain[top+right]+terrain[bottom+left]-terrain[top+left]-terrain[bottom+right])*(.5f*36/32);
                            float gap=MathF.Sqrt((bendX-bendZ)*(bendX-bendZ)+diagonal*diagonal);
                            float directionality=Math.Clamp(gap/Math.Max(.0001f,Math.Abs(bendX+bendZ)),0,1);
                            ribs *= 1-.82f*directionality*Smooth(8,18,h);
                        }
                    }
                    gain = biome switch
                    {
                        "NW" => 139+meadow - 14*crest + 79*crown*crest + 16*ribs,
                        "EN" => 105+.60f*meadow - 9*crest + 43*crown*crest + 11*ribs,
                        "AR" => 129+.18f*meadow + 6*crest + 22*crown*crest + 12*ribs,
                        _ => gain + Smooth(8,19,h)*(17*ribs + 12*face*crown)
                    };
                }
                luminance[index]=128+(gain-128)*Smooth(0,2,h);
            }
        });
    }

    private static float Smooth(float a,float b,float v)
    {
        float t=Math.Clamp((v-a)/(b-a),0,1);
        return t*t*(3-2*t);
    }

    // Constant BC1 blocks use the two adjacent RGB565 luminances and a single
    // interpolant. At LOD 0 a block spans 1/8 of one game unit.
    private static ulong EncodeGray(int value)
    {
        if (value==128) return 0x000000007bef8410UL;
        int level=value*63/255, next=Math.Min(63,level+1);
        int phase=(int)Math.Round((value*63/255d-level)*3);
        uint selector=phase switch {0=>1u,1=>3u,2=>2u,_=>0u};
        ushort high=(ushort)(0x8010 | next<<5), low=(ushort)(0x780f | level<<5);
        return high | ((ulong)low<<16) | ((ulong)(selector*0x55555555u)<<32);
    }

    private int Sample(double x,double z)
    {
        if (x<0 || z<0 || x>size-1 || z>size-1) return 128;
        int ix=Math.Min((int)x,size-2), iz=Math.Min((int)z,size-2);
        float fx=(float)(x-ix),fz=(float)(z-iz);
        int i=iz*size+ix;
        float a=luminance[i]+fx*(luminance[i+1]-luminance[i]);
        float b=luminance[i+size]+fx*(luminance[i+size+1]-luminance[i+size]);
        return Math.Clamp((int)MathF.Round(a+fz*(b-a)),0,255);
    }

    public void WritePage(byte[] dds, TerrainPageKey key, int width, int height)
    {
        double span=TerrainPageCoverage.ResolvePageWorldSize(TerrainPageCoverage.TintMapFamily,key.Lod)/32d;
        int i=128;
        for (int y=0;y<height;y+=4)
        for (int x=0;x<width;x+=4,i+=8)
        {
            int value=Sample((key.X+(x+2d)/width)*span,(key.Y+(y+2d)/height)*span);
            BinaryPrimitives.WriteUInt64LittleEndian(dds.AsSpan(i,8),blocks[value]);
        }
    }

    public string GlobalBlocks(int width,int height)
    {
        var result=new StringBuilder(checked(width*height*20));
        for (int y=0;y<height;y++)
        for (int x=0;x<width;x++)
        {
            if(result.Length!=0)result.Append(' ');
            result.Append(tokens[Sample((x+.5)*(size-1)/width,(y+.5)*(size-1)/height)]);
        }
        return result.ToString();
    }
}
