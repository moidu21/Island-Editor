using Anno1800IslandTool.Core.Localization;
namespace Anno1800IslandTool.Pipeline.Services;

/// <summary>A translation of a complete authored section into reserved open sea.
/// The inverse exchange keeps grids, sparse records and world coordinates in register.</summary>
public readonly record struct PassageSection(int X, int Y, int Width, int Height, int ToX, int ToY)
{
    internal (int X, int Y) Delta(float x, float y)
    {
        if (x >= X && x < X + Width && y >= Y && y < Y + Height) return (ToX-X, ToY-Y);
        if (x >= ToX && x < ToX + Width && y >= ToY && y < ToY + Height) return (X-ToX, Y-ToY);
        return (0, 0);
    }

    internal static (int X, int Y) Shift(float x, float y, IReadOnlyList<PassageSection>? sections)
    {
        if (sections != null)
            foreach (var section in sections)
            {
                var delta = section.Delta(x, y);
                if (delta != (0, 0)) return delta;
            }
        return (0, 0);
    }

    internal void ExchangeRows(byte[] bytes, int stride, int cellBytes, int factor, int divisor)
    {
        int Row(int y) => y * factor / divisor;
        int Column(int x) => cellBytes == 0 ? Row(x) / 8 : Row(x) * cellBytes;
        int count = Column(Width);
        var buffer = new byte[count];
        for (int i = 0; i < Row(Height); ++i)
        {
            int from = (Row(Y)+i) * stride + Column(X), to = (Row(ToY)+i) * stride + Column(ToX);
            Buffer.BlockCopy(bytes, from, buffer, 0, count);
            Buffer.BlockCopy(bytes, to, bytes, from, count);
            Buffer.BlockCopy(buffer, 0, bytes, to, count);
        }
    }

    // Only relocate complete native map records. A cut through a spawn region or
    // a sparse street block needs a different placement, not a distorted rectangle.
    internal static (int X, int Y) RectangleDelta(int x, int y, int right, int bottom, IReadOnlyList<PassageSection>? moves)
    {
        var delta = Shift(x, y, moves);
        if (moves != null)
            foreach (var move in moves)
                foreach (var origin in new[]{(move.X,move.Y),(move.ToX,move.ToY)})
                {
                    if (x >= origin.Item1 + move.Width || y >= origin.Item2 + move.Height || right <= origin.Item1 || bottom <= origin.Item2) continue;
                    if (x < origin.Item1 || y < origin.Item2 || right > origin.Item1 + move.Width || bottom > origin.Item2 + move.Height)
                        throw new InvalidDataException(TextCatalog.T("A native spatial record crosses a Passage section boundary."));
                }
        return delta;
    }
}
