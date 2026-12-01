using System.Xml;
using System.Xml.Linq;
using System.Text;

namespace Anno1800IslandTool.Pipeline.Services;

// FileDBReader can represent native string bytes as numeric control references.
// Preserve these opaque values, rather than removing data from existing islands.
public static class NativeGameDataXml
{
    public static XDocument Parse(string text, LoadOptions options = LoadOptions.None)
    {
        using var input = new StringReader(text);
        using var reader = XmlReader.Create(input, new XmlReaderSettings
        {
            CheckCharacters = false, DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null
        });
        return XDocument.Load(reader, options);
    }
    public static string Write(XDocument document)
    {
        var output = new StringBuilder();
        using (var writer = XmlWriter.Create(output, new XmlWriterSettings
        {
            CheckCharacters = false, OmitXmlDeclaration = true, Indent = false,
            NewLineHandling = NewLineHandling.Entitize
        })) document.Save(writer);
        return output.ToString();
    }
}
