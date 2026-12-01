using System.Buffers;
using System.Globalization;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace Anno1800IslandTool.Pipeline.Services;

internal static class TerrainDocumentWriter
{
    private static readonly SearchValues<char> GridCharacters = SearchValues.Create("0123456789- ");

    public static string Write(XDocument document)
    {
        var xml = new StringBuilder();
        var grids = new List<(int Offset, string Value)>();
        var replaced = new List<(GridText Grid, XText Original)>();
        try
        {
            foreach (var element in document.Descendants())
            {
                // Only plain integer text round-trips without XML escaping or newline normalization.
                if (element.FirstNode is not XText text || text.GetType() != typeof(XText) || text.NextNode != null ||
                    text.Value.Length < 32768 || text.Value.AsSpan().ContainsAnyExcept(GridCharacters)) continue;
                var grid = new GridText(text.Value, xml, grids);
                replaced.Add((grid, text));
                text.ReplaceWith(grid);
            }
            if (replaced.Count == 0) return document.ToString(SaveOptions.DisableFormatting);

            using (var output = new StringWriter(xml, CultureInfo.InvariantCulture))
            using (var writer = XmlWriter.Create(output, new XmlWriterSettings { OmitXmlDeclaration = true }))
                foreach (var node in document.Nodes()) node.WriteTo(writer);

            int length = checked(xml.Length + grids.Sum(g => g.Value.Length));
            return string.Create(length, (xml, grids), static (destination, state) =>
            {
                int start = 0;
                foreach (var (offset, value) in state.grids)
                {
                    int count = offset - start;
                    state.xml.CopyTo(start, destination, count);
                    value.AsSpan().CopyTo(destination[count..]);
                    destination = destination[(count + value.Length)..];
                    start = offset;
                }
                state.xml.CopyTo(start, destination, state.xml.Length - start);
            });
        }
        finally
        {
            foreach (var (grid, original) in replaced) grid.ReplaceWith(original);
        }
    }

    // Flush the opening tag and note its position in the small XML buffer. The final
    // string copies each large grid directly from the DOM without a second large buffer.
    private sealed class GridText(string value, StringBuilder xml, List<(int Offset, string Value)> grids) : XText(value)
    {
        public override void WriteTo(XmlWriter writer)
        {
            writer.WriteString(string.Empty);
            writer.Flush();
            grids.Add((xml.Length, Value));
        }
    }
}
