using Anno1800IslandTool.Core.Terrain;
using System.Globalization;
using System.Text.RegularExpressions;

namespace Anno1800IslandTool.Pipeline.Services;

/// <summary>FileDBReader's TMC interpreter expects signed Int16 text for all eight packed words.</summary>
public static class MeshInt16Text
{
    // Terrain pages repeat the same 16-bit words millions of times on large islands.
    private static readonly string[] Words = Enumerable.Range(0, ushort.MaxValue + 1)
        .Select(word => unchecked((short)word).ToString(CultureInfo.InvariantCulture)).ToArray();

    internal static void AppendIndices(System.Text.StringBuilder text, List<int> indices)
    {
        for (int i = 0; i < indices.Count; i++)
        {
            if (i != 0) text.Append(' ');
            int index = indices[i];
            // Small local indices already have cached decimal words. Larger indices
            // are ordinary integers, not signed packed vertex components.
            if ((uint)index <= short.MaxValue) text.Append(Words[index]);
            else text.Append(index);
        }
    }

    internal static void AppendVertices(System.Text.StringBuilder text, IReadOnlyList<MeshVertex> vertices)
    {
        for (int i = 0; i < vertices.Count; i++)
        {
            if (i != 0) text.Append(' ');
            var v = vertices[i];
            text.Append(Word(v.Raw0)).Append(' ').Append(Word(v.Raw1)).Append(' ').Append(Word(v.Raw2))
                .Append(' ').Append(Word(v.Raw3)).Append(' ').Append(Word(v.Raw4)).Append(' ').Append(Word(v.Raw5))
                .Append(' ').Append(Word(v.Raw6)).Append(' ').Append(Word(v.Raw7));
        }

        static string Word(int value) => value >= short.MinValue && value <= ushort.MaxValue
            ? Words[unchecked((ushort)value)] : Format(value);
    }

    public static string Format(float value)
    {
        if (!float.IsFinite(value) || value != MathF.Truncate(value) || value < short.MinValue || value > ushort.MaxValue)
            throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.F($"Mot de sommet TMC invalide : {value.ToString(CultureInfo.InvariantCulture)}."));
        // Change only the textual interpretation, never the 16 stored bits or the height.
        return Words[unchecked((ushort)(int)value)];
    }

    public static string NormalizeXml(string xml) => Regex.Replace(xml,
        @"(<Vertices\b[^>]*>)(.*?)(</Vertices>)",
        match => match.Groups[1].Value + Regex.Replace(match.Groups[2].Value, @"\S+",
            token => Format(float.Parse(token.Value, CultureInfo.InvariantCulture))) + match.Groups[3].Value,
        RegexOptions.Singleline | RegexOptions.IgnoreCase);
}
