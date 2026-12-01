namespace Anno1800IslandTool.Pipeline.Services;

/// <summary>Version 1 header stored as centred nibbles in the raw RGB data.</summary>
public sealed record WorldMachinePixelMetadata(int BiomeIndex, int Size, int SeaLevel, int Ceiling)
{
    public string Biome => new[]{"OW","NW","AR","EN"}[BiomeIndex];
    public static WorldMachinePixelMetadata? Read(WorldMachineImage image)
    {
        if(image.Width<9 || image.Height<3)return null;
        byte[]? Row(int y)
        {
            var bytes=new byte[12];
            for(int i=0;i<24;i++) {
                int nibble=image.Rgba[(y*image.Width+1+i/3)*4+i%3]/16;
                bytes[i/2]|=(byte)(nibble<<(i%2==0?4:0));
            }
            if(!bytes.AsSpan(0,4).SequenceEqual("ANNO"u8))return null;
            if(bytes[4]!=1 || bytes[5]>3 ||
                !new[]{192,320,384,768,2040}.Contains(bytes[6]*256+bytes[7]) ||
                bytes.Take(11).Sum(b=>(int)b)%256!=bytes[11])throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Métadonnées ANNO invalides : version, dimensions, biome ou checksum incorrect."));
            return bytes;
        }
        var top=Row(0);var bottom=Row(image.Height-1);
        if(top is not null && bottom is not null && !top.SequenceEqual(bottom))
            throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Les deux en-têtes de métadonnées PNG sont incohérents."));
        var header=top??bottom;if(header is null)return null;
        if((header[8]<17 || header[8]>120) || header[9]!=140 || header[10]!=1)
            throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Métadonnées PNG : niveau de mer, plafond ou convention de noms non pris en charge."));
        foreach(int y in new[]{0,image.Height-1}) {
            int p=y*image.Width*4;
            if(Math.Abs(image.Rgba[p]-17)>1 || Math.Abs(image.Rgba[p+1]-42)>1 || Math.Abs(image.Rgba[p+2]-(30+60*header[5]))>1)
                throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Le marqueur historique du PNG contredit les métadonnées du biome."));
        }
        return new(header[5],header[6]*256+header[7],header[8],header[9]);
    }
    // The high nibbles are still the original v1 header. Regional exports put a
    // tagged terrain fingerprint in the low nibbles of both copies.
    internal static int? ReadSurfaceKey(WorldMachineImage image)
    {
        if (image.Width < 9 || image.Height < 3) return null;
        int? ReadRow(int y)
        {
            int key = 0;
            for (int n = 0; n < 24; n++)
            {
                int value = image.Rgba[(y * image.Width + 1 + n / 3) * 4 + n % 3] & 15;
                if (value is >= 10 and <= 13) key |= 1 << n;
                else if (value is < 2 or > 5) return null;
            }
            return key >> 20 == 0xA ? key : null;
        }
        var top = ReadRow(0);
        var bottom = ReadRow(image.Height - 1);
        if (top != bottom)
            throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Les deux signatures de surface World Machine sont différentes."));
        return top;
    }

    public static string NameFromWeights(string path)
    {
        string file=Path.GetFileName(path);
        const string suffix="_weights.png";
        if(!file.EndsWith(suffix,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Nom attendu : <nom>_weights.png."));
        return WorldMachineCleanImport.ValidateName(file[..^suffix.Length]);
    }
}

