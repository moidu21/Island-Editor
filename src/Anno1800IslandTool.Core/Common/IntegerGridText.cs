using System.Globalization;
namespace Anno1800IslandTool.Core.Common;

/// <summary>Read fixed-size whitespace-delimited grids without allocating per token.</summary>
public static class IntegerGridText
{
    // A matching first token and a period of exactly one token plus its space
    // prove equality across the entire native grid, including the final token.
    public static bool IsRepeated(ReadOnlySpan<char> text, ReadOnlySpan<char> token, int count)
    {
        if (count == 0) return text.IsEmpty;
        if (count < 0 || text.Length != (token.Length + 1L) * count - 1 || !text.StartsWith(token)) return false;
        if (count == 1) return true;
        int period = token.Length + 1;
        return text[token.Length] == ' ' && text[period..].SequenceEqual(text[..^period]);
    }

    public static string Repeat(string token, int count)
    {
        if (count == 0) return string.Empty;
        return string.Create(checked((token.Length + 1) * count - 1), token, static (chars, value) =>
        {
            value.AsSpan().CopyTo(chars);
            int written = value.Length;
            if (written == chars.Length) return;
            chars[written++] = ' ';
            while (written < chars.Length)
            {
                int next = Math.Min(written, chars.Length - written);
                chars[..next].CopyTo(chars[written..]);
                written += next;
            }
        });
    }

    // Native terrain maps contain unsigned decimal words. Use their declared shape
    // only when the body confirms it. Legacy or irregular input uses the caller's parser.
    public static bool TryReadUnsigned<T>(ReadOnlySpan<char> text, long count, out T[] values)
        where T : struct, System.Numerics.INumberBase<T>
    {
        values = [];
        if (count <= 0 || count > (text.Length + 1L) / 2) return false;
        var result = new T[(int)count];
        int index = 0, offset = 0;
        while (offset < text.Length)
        {
            if (char.IsWhiteSpace(text[offset])) { offset++; continue; }
            if (index == result.Length || !char.IsAsciiDigit(text[offset])) return false;
            uint word = 0;
            do
            {
                uint digit = (uint)(text[offset++] - '0');
                if (word > (uint.MaxValue - digit) / 10) return false;
                word = word * 10 + digit;
            } while (offset < text.Length && char.IsAsciiDigit(text[offset]));
            if (offset < text.Length && !char.IsWhiteSpace(text[offset])) return false;
            // Larger integers can depend on decimal-to-float rounding in legacy files.
            if (typeof(T) == typeof(float) && word > ushort.MaxValue) return false;
            result[index++] = T.CreateChecked(word);
        }
        if (index != result.Length) return false;
        values = result;
        return true;
    }

    public static bool TryRead(string text, int expectedCount, out int[] values)
    {
        values = Array.Empty<int>();
        if (expectedCount < 0) return false;
        // Match counts first: malformed short input must not allocate a huge grid.
        int count = 0;
        var span = text.AsSpan();
        for (int i = 0; i < span.Length;)
        {
            while (i < span.Length && char.IsWhiteSpace(span[i])) i++;
            if (i == span.Length) break;
            if (++count > expectedCount) return false;
            while (i < span.Length && !char.IsWhiteSpace(span[i])) i++;
        }
        if (count != expectedCount) return false;
        var parsed = new int[count];
        int index = 0;
        for (int i = 0; i < span.Length;)
        {
            while (i < span.Length && char.IsWhiteSpace(span[i])) i++;
            if (i == span.Length) break;
            int start = i;
            while (i < span.Length && !char.IsWhiteSpace(span[i])) i++;
            if (!int.TryParse(span.Slice(start, i-start), NumberStyles.Integer,
                    CultureInfo.InvariantCulture, out parsed[index++])) return false;
        }
        values = parsed;
        return true;
    }
}
