using System.Globalization;
using System.Text;
using Anno1800IslandTool.Core.Terrain;
using Anno1800IslandTool.Formats.PseudoXml;

namespace Anno1800IslandTool.Formats.Readers;

public sealed class NormalMapPageReader
{
    public NormalMapPage Read(string relativePath, TerrainPageKey key, string text, bool retainRawText = true)
    {
        var result = ReadSamples(relativePath, key, text, retainRawText);
        if (retainRawText) result.RawUnknownFields["__raw"] = text;
        return result;
    }

    public NormalMapPage ReadSamples(string relativePath, TerrainPageKey key, ReadOnlySpan<char> text)
        => ReadSamples(relativePath, key, text, false);

    private static NormalMapPage ReadSamples(string relativePath, TerrainPageKey key, ReadOnlySpan<char> text, bool retainRawText)
    {
        var result = new NormalMapPage
        {
            Key = key,
            OriginalRelativePath = relativePath,
            DownsampledEncoding = TerrainHeightSampleEncoding.MeshOrNormalRawUInt16
        };

        var downsampled = Value(text, "Downsampled");
        result.DownsampledWidth = ReadInt(downsampled, "width") ?? 0;
        result.DownsampledHeight = ReadInt(downsampled, "height") ?? 0;
        var map = Value(downsampled, "map");
        result.DownsampledSamples = ParseIntArray(map, result.DownsampledWidth, result.DownsampledHeight);
        if (retainRawText) result.DownsampledData = RawBytes(map);

        var remaining = Value(text, "Deltas");
        while (TryBlock(remaining, "None", out var body, out int consumed))
        {
            remaining = remaining[consumed..];
            if (!TryBlock(body, "Data", out var data, out _)) data = body;
            var rawMap = Value(data, "map");
            int width = ReadInt(data, "width") ?? 0;
            int height = ReadInt(data, "height") ?? 0;
            result.DeltaLevels.Add(new QuantizedDeltaLevel
            {
                Width = width,
                Height = height,
                ScaleFactor = ReadInt(body, "ScaleFactor"),
                QuantBits = ReadInt(body, "QuantBits"),
                RawData = retainRawText ? RawBytes(rawMap) : Array.Empty<byte>(),
                QuantizedSamples = ParseIntArray(rawMap, width, height)
            });
        }

        return result;
    }

    private static byte[] RawBytes(ReadOnlySpan<char> text)
    {
        var bytes = new byte[Encoding.UTF8.GetByteCount(text)];
        Encoding.UTF8.GetBytes(text, bytes);
        return bytes;
    }

    private static int[] ParseIntArray(ReadOnlySpan<char> span, int width, int height)
    {
        if (span.IsEmpty) return Array.Empty<int>();
        // A signed number requires at least one character. Treat dimensions as
        // a capacity hint and preserve extra or missing samples in imported files.
        long declared = (long)width * height;
        int capacity = width > 0 && height > 0 && declared <= 1 + (span.Length - 1) / 2
            ? (int)declared : Math.Max(4, span.Length / 4);
        var values = GC.AllocateUninitializedArray<int>(capacity);
        int count = 0;
        int i = 0;
        while (i < span.Length)
        {
            char c = span[i++];
            bool negative = c == '-';
            if (negative)
            {
                if (i == span.Length || !char.IsAsciiDigit(span[i])) continue;
                c = span[i++];
            }
            else if (!char.IsAsciiDigit(c)) continue;

            int value = c - '0';
            while (i < span.Length && char.IsAsciiDigit(span[i]))
                value = unchecked(value * 10 + (span[i++] - '0'));
            if (count == values.Length) Array.Resize(ref values, (int)Math.Min(span.Length, (long)count * 2));
            values[count++] = negative ? -value : value;
        }
        if (count != values.Length) Array.Resize(ref values, count);
        return values;
    }

    private static int? ReadInt(ReadOnlySpan<char> text, string tag)
        => int.TryParse(Value(text, tag), NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed) ? parsed : null;

    private static ReadOnlySpan<char> Value(ReadOnlySpan<char> text, string tag)
        => TryBlock(text, tag, out var value, out _) ? value : default;

    private static bool TryBlock(ReadOnlySpan<char> text, string tag, out ReadOnlySpan<char> value, out int consumed)
    {
        value = PseudoXmlParser.ReadFlatTag(text, tag, out consumed, StringComparison.OrdinalIgnoreCase).Trim();
        return consumed != 0;
    }
}
