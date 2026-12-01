using System.Globalization;
using System.Text.RegularExpressions;
using Anno1800IslandTool.Core.Models;
using Anno1800IslandTool.Core.Validation;
using Anno1800IslandTool.Pipeline.Abstractions;
using static Anno1800IslandTool.Formats.PseudoXml.PseudoXmlParser;

namespace Anno1800IslandTool.Pipeline.Validation;

public sealed class Rd3dContractValidator : IValidator<IslandProject>
{
    public ValidationReport Validate(IslandProject project)
    {
        var report = new ValidationReport();
        var rd3d = project.Rd3d;

        ValidateValue(report, rd3d.NodeSize, 32, "NodeSize", project.Rd3dFilePath);
        ValidateValue(report, rd3d.PageSize, 512, "PageSize", project.Rd3dFilePath);
        ValidateValue(report, rd3d.TintPageSize, 512, "TintPageSize", project.Rd3dFilePath);
        ValidateValue(report, rd3d.NodesPerMeshCluster, 32, "NodesPerMeshCluster", project.Rd3dFilePath);
        ValidateValue(report, rd3d.MinMeshLevel, 2, "MinMeshLevel", project.Rd3dFilePath);
        ValidateValue(report, rd3d.HeightPageBorderTexels, 8, "HeightPageBorderTexels", project.Rd3dFilePath);

        if (rd3d.UnitScale != 0f && Math.Abs(rd3d.UnitScale - 0.03125f) > 0.0001f)
        {
            report.Add(
                ValidationSeverity.Warning,
                ValidationCode.SuspiciousRd3dSetting,
                Anno1800IslandTool.Core.Localization.TextCatalog.F($"UnitScale inattendu. Attendu 0.03125, obtenu {rd3d.UnitScale.ToString(CultureInfo.InvariantCulture)}."),
                project.Rd3dFilePath ?? "rd3d.xml");
        }

        if (!rd3d.UsingSplitImageHeightMaps && !string.IsNullOrWhiteSpace(project.Rd3dFilePath))
        {
            report.Add(
                ValidationSeverity.Warning,
                ValidationCode.SuspiciousRd3dSetting,
                Anno1800IslandTool.Core.Localization.TextCatalog.T("UsingSplitImageHeightMaps vaut False alors que les îles interprétées connues utilisent True."),
                project.Rd3dFilePath);
        }

        ValidateHasMeshArrayRowStride(report, project);
        ValidateLevelDimensions(report, project);
        ValidateCompressedSurfaceMaps(report, project);

        return report;
    }

    private static void ValidateCompressedSurfaceMaps(ValidationReport report, IslandProject project)
    {
        var text = project.RawContent.Rd3dText;
        if (string.IsNullOrWhiteSpace(text)) return;
        foreach (var (tag, wordsPerBlock) in new[] { ("GritMap2", 8), ("SlushMap", 4) })
        {
            var body = ReadFlatTag(text, tag, out int consumed);
            if (consumed == 0) continue;
            int width = ReadIntTag(body, "width") ?? 0, height = ReadIntTag(body, "height") ?? 0;
            var map = ReadFlatTag(body, "map", out _);
            long count = 0;
            bool inToken = false;
            foreach (char c in map)
            {
                if (char.IsWhiteSpace(c)) inToken = false;
                else if (!inToken) { count++; inToken = true; }
            }
            long expected = (long)width * height * wordsPerBlock;
            if (width <= 0 || height <= 0 || count != expected)
                report.Add(ValidationSeverity.Error, ValidationCode.TerrainCoverageDiagnostic,
                    global::Anno1800IslandTool.Core.Localization.TextCatalog.F($"{tag} : données compressées incomplètes ({count} valeurs, attendu {expected} pour {width}x{height})."),
                    project.Rd3dFilePath ?? "rd3d.xml");
        }
    }

    private static void ValidateHasMeshArrayRowStride(ValidationReport report, IslandProject project)
    {
        var text = project.RawContent.Rd3dText;
        if (string.IsNullOrWhiteSpace(text))
        {
            return;
        }

        var remaining = text.AsSpan();
        for (var lod = 0; !remaining.IsEmpty; lod++)
        {
            var body = ReadFlatTag(remaining, "HasMeshArray", out int consumed, StringComparison.OrdinalIgnoreCase);
            if (consumed == 0) break;
            remaining = remaining[consumed..];
            var width = ReadIntTag(body, "x") ?? 0;
            var height = ReadIntTag(body, "y") ?? 0;
            if (width <= 0 || height <= 0)
            {
                continue;
            }

            var bitCount = CountIntegerValues(body, "bits");
            var expected = Align4((width + 7) / 8) * height;
            if (bitCount == expected)
            {
                report.Add(
                    ValidationSeverity.Info,
                    ValidationCode.TerrainCoverageDiagnostic,
                    Anno1800IslandTool.Core.Localization.TextCatalog.F($"[OK] HasMeshArray LOD{lod} : {width}x{height}, {bitCount} octets, stride align4 valide."),
                    project.Rd3dFilePath ?? "rd3d.xml");
                continue;
            }

            report.Add(
                ValidationSeverity.Error,
                ValidationCode.TerrainCoverageDiagnostic,
                Anno1800IslandTool.Core.Localization.TextCatalog.F($"HasMeshArray LOD{lod} invalide : {bitCount} octets, attendu {expected} pour {width}x{height} avec stride align4(ceil(width/8)). Export à risque de dalles/culling/crash."),
                project.Rd3dFilePath ?? "rd3d.xml");
        }
    }

    private static int? ReadIntTag(ReadOnlySpan<char> text, string tag)
    {
        string open = $"<{tag}>";
        int start;
        while ((start = text.IndexOf(open, StringComparison.OrdinalIgnoreCase)) >= 0)
        {
            text = text[(start + open.Length)..].TrimStart();
            int digits = !text.IsEmpty && text[0] == '-' ? 1 : 0;
            int end = digits;
            while (end < text.Length && char.IsDigit(text[end])) end++;
            if (end > digits) return int.Parse(text[..end], CultureInfo.InvariantCulture);
        }
        return null;
    }

    private static void ValidateLevelDimensions(ValidationReport report, IslandProject project)
    {
        var text = project.RawContent.Rd3dText;
        if (string.IsNullOrWhiteSpace(text)) return;
        var levels = ReadFlatTag(text, "Levels", out _);
        var lod = 0;
        while (!levels.IsEmpty)
        {
            var body = ReadFlatTag(levels, "None", out int consumed);
            if (consumed == 0) break;
            levels = levels[consumed..];
            var x = ReadIntTag(body, "LevelSizeX");
            var z = ReadIntTag(body, "LevelSizeZ");
            foreach (var tag in new[] { "MinYArray", "MaxYArray", "HasMeshArray" })
            {
                var array = ReadFlatTag(body, tag, out _);
                var w = ReadIntTag(array, tag == "HasMeshArray" ? "x" : "width");
                var h = ReadIntTag(array, tag == "HasMeshArray" ? "y" : "height");
                if ((x.HasValue && w.HasValue && x != w) || (z.HasValue && h.HasValue && z != h))
                    report.Add(ValidationSeverity.Error, ValidationCode.TerrainCoverageDiagnostic,
                        Anno1800IslandTool.Core.Localization.TextCatalog.F($"LOD{lod} : LevelSize {x}x{z} différent de {tag} {w}x{h}."), project.Rd3dFilePath);
            }
            var step = ReadIntTag(body, "NodeSizeWS");
            if (step > 0 && x.HasValue && z.HasValue && project.Rd3d.GridWidth > 0 && project.Rd3d.GridHeight > 0)
            {
                var expectedX = (int)Math.Ceiling(project.Rd3d.GridWidth / (32.0 * step.Value));
                var expectedZ = (int)Math.Ceiling(project.Rd3d.GridHeight / (32.0 * step.Value));
                if (x != expectedX || z != expectedZ)
                    report.Add(ValidationSeverity.Error, ValidationCode.TerrainCoverageDiagnostic,
                        Anno1800IslandTool.Core.Localization.TextCatalog.F($"LOD{lod} : LevelSize {x}x{z}, attendu {expectedX}x{expectedZ} pour NodeSizeWS={step}."), project.Rd3dFilePath);
            }
            lod++;
        }
    }

    private static int CountIntegerValues(ReadOnlySpan<char> text, string tag)
    {
        string open = $"<{tag}>";
        int start = text.IndexOf(open, StringComparison.OrdinalIgnoreCase);
        if (start < 0) return 0;
        var values = text[(start + open.Length)..];
        int end = values.IndexOf('<');
        if (end >= 0) values = values[..end];
        int count = 0;
        foreach (var token in Regex.EnumerateMatches(values, @"-?\d+", RegexOptions.CultureInvariant))
        {
            _ = int.Parse(values.Slice(token.Index, token.Length), CultureInfo.InvariantCulture);
            count++;
        }
        return count;
    }

    private static int Align4(int value)
        => value <= 0 ? 0 : ((value + 3) / 4) * 4;

    private static void ValidateValue(ValidationReport report, int value, int expected, string label, string? relatedFile)
    {
        if (value != 0 && value != expected)
        {
            report.Add(
                ValidationSeverity.Warning,
                ValidationCode.SuspiciousRd3dSetting,
                Anno1800IslandTool.Core.Localization.TextCatalog.F($"{label} inattendu. Attendu {expected}, obtenu {value}."),
                relatedFile ?? "rd3d.xml");
        }
    }
}
