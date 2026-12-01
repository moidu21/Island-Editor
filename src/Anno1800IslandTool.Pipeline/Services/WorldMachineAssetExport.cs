using Anno1800IslandTool.Core.Localization;
using System.Text;
using System.Text.Json;
using System.Xml;
using System.Xml.Linq;
using Anno1800IslandTool.Core.Models;
using Anno1800IslandTool.Formats.Readers;
using Anno1800IslandTool.Formats.Writers;
namespace Anno1800IslandTool.Pipeline.Services;
public static class WorldMachineAssetExport
{
    public static void ApplyInternalName(IslandProject project)
    {
        var state=project.WorldMachineImport;
        if(state?.CleanImport!=true)return;
        project.Metadata.IslandInternalName=WorldMachineCleanImport.ValidateName(project.Metadata.IslandInternalName);
        string name=project.Metadata.IslandInternalName+".xml";
        string reference="data/config/engine/material_sets/"+name;
        state.SetName=project.EffectiveMaterialSetName=name;
        state.SetReference=project.Rd3d.MaterialSetFileName=reference;
        project.MaterialSetFilePath=reference;
        if(project.MaterialSet is not null)project.MaterialSet.FileName=name;
        var doc=XDocument.Parse(project.RawContent.Rd3dText!);
        doc.Root!.Element("Terrain")!.SetElementValue("MaterialSetFileName",reference);
        project.RawContent.Rd3dText=doc.Root.ToString();
    }
    public static void Overlay(IslandProject project,Dictionary<string,byte[]> files)
    {
        var state=project.WorldMachineImport;if(state is null)return;
        if(!Guid.TryParseExact(state.Key,"N",out _)||string.IsNullOrEmpty(project.Rd3dFilePath)||!files.TryGetValue(project.Rd3dFilePath,out var data))throw new InvalidDataException("World Machine export state");
        state.SetReference=project.Rd3d.MaterialSetFileName;state.SetName=project.EffectiveMaterialSetName;
        state.SetText=project.RawContent.MaterialSetText??state.SetText;
        var rd=XDocument.Parse(Encoding.UTF8.GetString(data));var tag=rd.Descendants("MaterialSetFileName").FirstOrDefault();
        var current=tag?.Value??"";
        string setPath=state.CleanImport ? "data/config/engine/material_sets/"+WorldMachineCleanImport.ValidateName(project.Metadata.IslandInternalName)+".xml" : "data/config/engine/material_sets/island_surface_"+state.Key+".xml";
        string text=project.RawContent.MaterialSetText??state.SetText;
        if(files.TryGetValue(current,out var existing)){if(!state.CleanImport)setPath=current;text=Encoding.UTF8.GetString(existing);}
        var set=new MaterialSetReader().Read(state.SetName,text);
        // Three-channel legacy imports use linear transitions. Regional masks and
        // topological painting preserve the sharpening values of the native set.
        if(!state.NativeMaterialBlending)
            foreach(var material in set.Materials.Where(m=>state.MaterialIds.Contains(m.Id)))material.AlphaSharpness=0;
        files[setPath]=Encoding.UTF8.GetBytes(new MaterialSetWriter().WritePreserving(set,text));
        if(tag is null)(rd.Descendants("Terrain").FirstOrDefault()??throw new InvalidDataException(TextCatalog.T("Terrain missing"))).Add(new XElement("MaterialSetFileName",setPath));else tag.Value=setPath;
        files[project.Rd3dFilePath]=Encoding.UTF8.GetBytes(rd.Root!.ToString());
        files[WorldMachineImport.StatePath]=JsonSerializer.SerializeToUtf8Bytes(state);
    }
    public static void Restore(IslandProject project)
    {
        var state=project.WorldMachineImport;if(state is null||project.SurfaceDetails is not null)return;
        project.Rd3d.MaterialSetFileName=state.SetReference;
        project.EffectiveMaterialSetName=state.SetName;
        project.MaterialSet=new MaterialSetReader().Read(state.SetName,state.SetText);
        project.RawContent.MaterialSetText=state.SetText;
        project.MaterialSetFilePath=null;
        var source = project.RawContent.Rd3dText!;
        if (source is not null && source.StartsWith("<Content>", StringComparison.Ordinal) &&
            !string.IsNullOrEmpty(state.SetReference) && HasCurrentReference(source, state.SetReference)) return;
        var rd=XDocument.Parse(source!);var tag=rd.Descendants("MaterialSetFileName").FirstOrDefault();
        if(tag is not null)tag.Value=state.SetReference??"";
        project.RawContent.Rd3dText=rd.Root!.ToString();
    }

    private static bool HasCurrentReference(string source, string reference)
    {
        // The editor normally reopens the same reference it saved. Validate the entire
        // document but avoid materializing and serializing the large numeric terrain maps.
        using var reader = XmlReader.Create(new StringReader(source));
        bool found = false;
        while (reader.Read())
        {
            if (found || reader.NodeType != XmlNodeType.Element || reader.Name != "MaterialSetFileName" ||
                reader.NamespaceURI.Length != 0) continue;
            if (reader.IsEmptyElement || !reader.Read() || reader.NodeType != XmlNodeType.Text ||
                reader.Value != reference || !reader.Read() || reader.NodeType != XmlNodeType.EndElement) return false;
            found = true;
        }
        return found;
    }
}
