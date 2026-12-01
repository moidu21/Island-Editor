using System.IO.Compression;
using System.Text;
using Anno1800IslandTool.Pipeline.Services;
using Xunit;
namespace Anno1800IslandTool.Tests;
public class IndexedRdaTests
{
    static byte[] Encode(byte[] data,bool compress,bool encrypt)
    {
        if(compress){using var s=new MemoryStream();using(var z=new ZLibStream(s,CompressionLevel.Fastest,true))z.Write(data);data=s.ToArray();}
        if(encrypt){int seed=0x71C71C71;for(int i=0;i+1<data.Length;i+=2){seed=unchecked(seed*214013+2531011);int mask=(seed>>16)&32767;data[i]^=(byte)mask;data[i+1]^=(byte)(mask>>8);}}
        return data;
    }
    static void Fixture(string path,bool compressed,bool encrypted,bool resident,string name="data/test.bin",string content="RDA extraction regression payload!")
    {
        byte[] original=Encoding.UTF8.GetBytes(content);
        var payload=Encode(original,compressed,encrypted);
        using var file=File.Create(path);using var w=new BinaryWriter(file);
        w.Write(Encoding.UTF8.GetBytes("Resource File V2.2"));w.Write(new byte[766]);w.Write(0UL);
        long offset=file.Position;w.Write(payload);
        using var directory=new MemoryStream();using(var d=new BinaryWriter(directory,Encoding.UTF8,true))
        {var n=new byte[520];Encoding.Unicode.GetBytes(name).CopyTo(n,0);d.Write(n);d.Write((ulong)(resident?0:offset));d.Write((ulong)(resident?original.Length:payload.Length));d.Write((ulong)original.Length);d.Write(0UL);d.Write(0UL);}
        var encoded=Encode(directory.ToArray(),compressed,encrypted);w.Write(encoded);
        if(resident){w.Write((ulong)payload.Length);w.Write((ulong)original.Length);}
        long block=file.Position;w.Write((uint)((compressed?1:0)|(encrypted?2:0)|(resident?4:0)));w.Write(1U);w.Write((ulong)encoded.Length);w.Write(560UL);w.Write(ulong.MaxValue);
        file.Position=784;w.Write((ulong)block);
    }
    [Theory]
    [InlineData(false,false,false)][InlineData(true,false,false)][InlineData(true,true,false)]
    [InlineData(false,false,true)][InlineData(true,false,true)][InlineData(true,true,true)]
    public void ReadsIndexedPayloadsWithoutReparsingDirectories(bool compressed,bool encrypted,bool resident)
    {
        string root=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString());Directory.CreateDirectory(root);
        try{string path=Path.Combine(root,"test.rda");Fixture(path,compressed,encrypted,resident);var index=IndexedRdaArchive.Read(path);
            Assert.Single(index.Entries);Assert.Equal(0,index.Extract(Path.Combine(root,"none"),"nomatch"));
            for(int i=0;i<2;i++){string output=Path.Combine(root,"out"+i);Assert.Equal(1,index.Extract(output,"test"));Assert.Equal("RDA extraction regression payload!",File.ReadAllText(Path.Combine(output,"data/test.bin")));}
        }finally{Directory.Delete(root,true);}
    }
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SelectsLatestInstalledVersionBeforeReadingPayloads(bool exactNames)
    {
        string root = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        var game = Directory.CreateDirectory(Path.Combine(root, "game")).FullName;
        var cache = Path.Combine(root, "cache");
        var process = new IslandToolProcess(new IslandTools("", "", ""));
        string asset = exactNames ? "data/textures/test.dds" : "data/islands/test.a7minfo";
        string other = exactNames ? "data/textures/unused.dds" : "data/islands/second.a7minfo";
        try
        {
            string old = Path.Combine(game, "data0.rda");
            Fixture(old, true, false, false, asset.ToUpperInvariant(), "old");
            // Leave the directory intact but poison the superseded zlib payload.
            using (var stream = File.OpenWrite(old)) { stream.Position = 792; stream.WriteByte(0); }
            Fixture(Path.Combine(game, "data2.rda"), false, false, false, other);
            Fixture(Path.Combine(game, "data10.rda"), true, false, true, asset, "latest");
            var target = Path.Combine(cache, RdaGameResources.Signature(GameIslandCatalog.Archives(game)));
            if (exactNames)
            {
                var data = Directory.CreateDirectory(Path.Combine(target, "data")).FullName;
                await new RdaGameResources(process).EnsureAsync(game, data, [asset.ToUpperInvariant(), "data/missing.dds"], null, default);
                Assert.False(File.Exists(Path.Combine(target, other)));
                Assert.Contains("data/missing.dds", File.ReadAllLines(Path.Combine(target, "requested.txt")));
            }
            else
            {
                var islands = await new GameIslandCatalog(process).ScanAsync(game, cache, null, default);
                Assert.Equal(2, islands.Length);
                Assert.Contains(islands, item => item.InternalPath == other);
            }
            Assert.Equal("latest", File.ReadAllText(Path.Combine(target, asset)));
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]public void RejectsTraversalBeforeWriting()
    {
        string root=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString());Directory.CreateDirectory(root);
        try{string path=Path.Combine(root,"test.rda");Fixture(path,false,false,false,"../escaped.bin");var index=IndexedRdaArchive.Read(path);Assert.Throws<InvalidDataException>(()=>index.Extract(Path.Combine(root,"out"),".*"));Assert.False(File.Exists(Path.Combine(root,"escaped.bin")));}finally{Directory.Delete(root,true);}
    }
}
