using System.Text;
using System.Text.RegularExpressions;
using Anno1800IslandTool.Core.Terrain;

namespace Anno1800IslandTool.Formats.Writers;

public sealed class NormalMapPageWriter
{
    // Native eight-bit residuals usually have three decimal digits. Copy a whole
    // token into the final XML in one store and advance by its actual character count.
    private static readonly string[] ByteTokens = Enumerable.Range(0, 256)
        .Select(n => n.ToString(System.Globalization.CultureInfo.InvariantCulture)).ToArray();
    private static readonly ulong[] PackedTokens = ByteTokens.Select(token =>
        System.Runtime.InteropServices.MemoryMarshal.Read<ulong>(
            System.Runtime.InteropServices.MemoryMarshal.AsBytes((token + "   ").AsSpan()))).ToArray();

    public string WriteGeneratedSamples(NormalMapPage page)
    {
        // Reuse the canonical writer for all metadata, ordering and line endings.
        string template = Write(page, string.Empty, Array.Empty<string>());
        var values = new int[page.DeltaLevels.Count + 1][];
        values[0] = page.DownsampledSamples;
        for (int i = 1; i < values.Length; i++) values[i] = page.DeltaLevels[i - 1].QuantizedSamples;
        var formatted = new string?[values.Length];
        int length = template.Length;
        for (int i = 0; i < values.Length; i++)
        {
            var map = values[i];
            if (i == 0 || map.AsSpan().IndexOfAnyExceptInRange(0, 255) >= 0)
            {
                formatted[i] = string.Join(" ", map);
                length = checked(length + formatted[i]!.Length);
                continue;
            }
            long chars = Math.Max(0, map.Length - 1);
            foreach (int value in map) chars += ByteTokens[value].Length;
            length = checked(length + (int)chars);
        }
        return string.Create(length, (template, values, formatted), static (output, data) =>
        {
            int from = 0, pos = 0;
            for (int i = 0; i < data.values.Length; i++)
            {
                int at = data.template.IndexOf("</map>", i == 0 ? from : from + 6, StringComparison.Ordinal);
                var prefix = data.template.AsSpan(from, at - from);
                prefix.CopyTo(output[pos..]); pos += prefix.Length;
                from = at;
                if (data.formatted[i] is string text)
                {
                    text.AsSpan().CopyTo(output[pos..]); pos += text.Length;
                    continue;
                }
                int[] map = data.values[i];
                for (int j = 0; j < map.Length; j++)
                {
                    int value = map[j];
                    // The closing tag provides four spare characters even for the
                    // last value. The next token or tag overwrites the extra spaces.
                    System.Runtime.InteropServices.MemoryMarshal.Write(
                        System.Runtime.InteropServices.MemoryMarshal.AsBytes(output.Slice(pos, 4)), in PackedTokens[value]);
                    pos += ByteTokens[value].Length + 1;
                }
                if (map.Length != 0) pos--;
            }
            data.template.AsSpan(from).CopyTo(output[pos..]);
        });
    }

    public string Write(NormalMapPage page, string downsampledMap, IReadOnlyList<string> deltaMaps)
    {
        var sb = new StringBuilder();
        sb.AppendLine("<Content>");
        sb.AppendLine("  <HeightMap>");
        sb.AppendLine("    <Downsampled>");
        sb.AppendLine($"      <width>{page.DownsampledWidth}</width>");
        sb.AppendLine($"      <height>{page.DownsampledHeight}</height>");
        sb.AppendLine($"      <map>{downsampledMap}</map>");
        sb.AppendLine("    </Downsampled>");
        sb.AppendLine("    <Deltas>");
        for (var i = 0; i < page.DeltaLevels.Count; i++)
        {
            var level = page.DeltaLevels[i];
            sb.AppendLine("      <None>");
            sb.AppendLine("        <Data>");
            sb.AppendLine($"          <width>{level.Width}</width>");
            sb.AppendLine($"          <height>{level.Height}</height>");
            sb.AppendLine($"          <map>{(i < deltaMaps.Count ? deltaMaps[i] : string.Empty)}</map>");
            sb.AppendLine("        </Data>");
            if (level.ScaleFactor.HasValue)
            {
                sb.AppendLine($"        <ScaleFactor>{level.ScaleFactor.Value}</ScaleFactor>");
            }
            if (level.QuantBits.HasValue)
            {
                sb.AppendLine($"        <QuantBits>{level.QuantBits.Value}</QuantBits>");
            }
            sb.AppendLine("      </None>");
        }
        sb.AppendLine("    </Deltas>");
        sb.AppendLine("  </HeightMap>");
        sb.Append("</Content>");
        return sb.ToString();
    }

    public string WritePreserving(NormalMapPage page, string downsampledMap, IReadOnlyList<string> deltaMaps)
    {
        if (!page.RawUnknownFields.TryGetValue("__raw", out var originalText) || string.IsNullOrWhiteSpace(originalText))
        {
            return Write(page, downsampledMap, deltaMaps);
        }

        var values = new List<string>(1 + deltaMaps.Count) { downsampledMap };
        values.AddRange(deltaMaps);

        var replaced = ReplaceSequentialMapValues(originalText, values, out var replacedCount);
        replaced = Regex.Replace(replaced, @"<Deltas>(?<body>.*?)</Deltas>", deltas =>
        {
            var levelIndex = 0;
            var body = Regex.Replace(deltas.Groups["body"].Value, @"<None>.*?</None>", match =>
            {
                if (levelIndex >= page.DeltaLevels.Count) return match.Value;
                var scale = page.DeltaLevels[levelIndex++].ScaleFactor;
                if (!scale.HasValue) return match.Value;
                var tag = $"<ScaleFactor>{scale.Value}</ScaleFactor>";
                return Regex.IsMatch(match.Value, @"<ScaleFactor>.*?</ScaleFactor>", RegexOptions.Singleline)
                    ? Regex.Replace(match.Value, @"<ScaleFactor>.*?</ScaleFactor>", tag, RegexOptions.Singleline)
                    : match.Value.Replace("</None>", tag + "</None>");
            }, RegexOptions.Singleline);
            return "<Deltas>" + body + "</Deltas>";
        }, RegexOptions.Singleline);
        return replacedCount == values.Count
            ? replaced
            : Write(page, downsampledMap, deltaMaps);
    }

    private static string ReplaceSequentialMapValues(string text, IReadOnlyList<string> values, out int replacedCount)
    {
        replacedCount = 0;
        if (values.Count == 0)
        {
            return text;
        }

        var regex = new Regex(@"(<map>)(?<value>.*?)(</map>)", RegexOptions.Singleline | RegexOptions.IgnoreCase);
        var sb = new StringBuilder(text.Length);
        var cursor = 0;
        foreach (Match match in regex.Matches(text))
        {
            if (replacedCount >= values.Count)
            {
                break;
            }

            sb.Append(text, cursor, match.Index - cursor);
            sb.Append(match.Groups[1].Value);
            sb.Append(values[replacedCount]);
            // Named captures are numbered after unnamed ones in .NET.
            // Group 2 is </map>; group 3 is the old named "value" payload.
            sb.Append(match.Groups[2].Value);
            cursor = match.Index + match.Length;
            replacedCount++;
        }

        sb.Append(text, cursor, text.Length - cursor);
        return sb.ToString();
    }
}
