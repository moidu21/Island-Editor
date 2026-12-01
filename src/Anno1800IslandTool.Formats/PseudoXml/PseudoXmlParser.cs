namespace Anno1800IslandTool.Formats.PseudoXml;

public sealed class PseudoXmlParser
{
    public PseudoXmlDocument Parse(string text) => new(text);

    /// <summary>Reads a simple, non-nested field with literal opening and closing tags. A zero end offset means the field was absent.</summary>
    public static ReadOnlySpan<char> ReadFlatTag(ReadOnlySpan<char> text, string tag, out int consumed,
        StringComparison comparison = StringComparison.Ordinal)
    {
        consumed = 0;
        string open = $"<{tag}>", close = $"</{tag}>";
        int start = text.IndexOf(open, comparison);
        if (start < 0) return default;
        start += open.Length;
        int length = text[start..].IndexOf(close, comparison);
        if (length < 0) return default;
        consumed = start + length + close.Length;
        return text.Slice(start, length);
    }
}
