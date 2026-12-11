using FamilyQuant.Report;
using Microsoft.VisualBasic.FileIO;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace FamilyQuant;

/// <summary>Raw CSV/TSV transcription with metadata, literal traces and explicit mapping.
/// Import preserves percentages and does not normalize or infer a biological mapping.</summary>
public static class ReferenceCompositionText
{
    public static ReferenceComposition Read(string text, IReadOnlyList<ReferenceFamilyOption> families, bool validate = true)
    {
        string separator = text.Contains('\t') ? "\t" : ",";
        using var parser = new TextFieldParser(new StringReader(text)) { HasFieldsEnclosedInQuotes = true, TrimWhiteSpace = false };
        parser.SetDelimiters(separator);
        var reference = new ReferenceComposition();
        var metadata = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        ReferenceMappingVariant? variant = null;
        bool header = false;
        try
        {
            while (!parser.EndOfData)
            {
                string[] fields = parser.ReadFields() ?? Array.Empty<string>();
                if (fields.Length == 0 || fields.All(string.IsNullOrWhiteSpace)) continue;
                string first = fields[0].Trim().TrimStart('\uFEFF');
                if (first.StartsWith('#'))
                {
                    string name = first.TrimStart('#').Trim().ToLowerInvariant();
                    if (name == "variant")
                    {
                        if (header || fields.Length != 3) throw new InvalidDataException("A variant header needs a name and reason before the table.");
                        variant = new() { Name = fields[1], Reason = fields[2] }; reference.Variants.Add(variant); continue;
                    }
                    if (name is "unmap" or "map")
                    {
                        if (header || variant == null || fields.Length != (name == "unmap" ? 2 : 3)) throw new InvalidDataException("Put mapping overrides after their variant header, before the table.");
                        if (!variant.Mappings.TryAdd(fields[1], name == "unmap" ? null : ReferenceComparisonStudy.Resolve(fields[2], families)))
                            throw new InvalidDataException("A variant overrides one row more than once.");
                        continue;
                    }
                    if (!new[] { "name", "figure_title", "figure_subtitle", "citation", "basis", "note", "normalize_to" }.Contains(name)) continue;
                    if (header || fields.Length != 2 || !metadata.Add(name)) throw new InvalidDataException("Reference metadata needs one unique header and one value before the row header.");
                    switch (name)
                    {
                        case "name": reference.Name = fields[1]; break;
                        case "figure_title": reference.FigureTitle = fields[1]; break;
                        case "figure_subtitle": reference.FigureSubtitle = fields[1]; break;
                        case "citation": reference.Citation = fields[1]; break;
                        case "basis": case "note": reference.BasisNote = fields[1]; break;
                        case "normalize_to": reference.NormalizeTo = fields[1].Trim(); break;
                    }
                    continue;
                }
                if (!header)
                {
                    if (fields.Length is not (2 or 3) || first.ToLowerInvariant() is not ("label" or "category")
                        || fields[1].Trim().ToLowerInvariant() != "percent" || fields.Length == 3 && fields[2].Trim().ToLowerInvariant() != "family")
                        throw new InvalidDataException("Use label,percent,family (or category,percent) as the row header.");
                    header = true; continue;
                }
                if (fields.Length is not (2 or 3)) throw new InvalidDataException("Each input row needs a label, percent and optional family.");
                string value = fields[1].Trim();
                double? percent = value.Equals("traces", StringComparison.OrdinalIgnoreCase) ? null
                    : double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double number) ? number
                    : throw new InvalidDataException("Use a decimal percent or the word traces.");
                reference.Rows.Add(new() { Label = first, Percent = percent,
                    FamilyKey = fields.Length == 3 ? ReferenceComparisonStudy.Resolve(fields[2], families) : null });
            }
        }
        catch (MalformedLineException ex) { throw new InvalidDataException("Malformed quoted CSV/TSV reference row.", ex); }
        if (!header) throw new InvalidDataException("The reference row header is missing.");
        if (validate) { ReferenceComparisonStudy.Validate(reference); _ = ReferenceComparisonStudy.Expand(reference); }
        return reference;
    }

    public static string Write(ReferenceComposition reference)
    {
        var text = new StringBuilder();
        void Row(params string[] cells) => text.AppendJoin(',', cells.Select(CsvFormatting.AlwaysQuoted)).Append('\n');
        Row("#name", reference.Name);
        if (!string.IsNullOrWhiteSpace(reference.FigureTitle)) Row("#figure_title", reference.FigureTitle);
        if (!string.IsNullOrWhiteSpace(reference.FigureSubtitle)) Row("#figure_subtitle", reference.FigureSubtitle);
        Row("#citation", reference.Citation); Row("#basis", reference.BasisNote); Row("#normalize_to", reference.NormalizeTo);
        foreach (var variant in reference.Variants)
        {
            Row("#variant", variant.Name, variant.Reason);
            foreach (var mapping in variant.Mappings)
                if (mapping.Value == null) Row("#unmap", mapping.Key); else Row("#map", mapping.Key, mapping.Value);
        }
        Row("label", "percent", "family");
        foreach (var row in reference.Rows) Row(row.Label, row.Percent?.ToString("R", CultureInfo.InvariantCulture) ?? "traces", row.FamilyKey ?? "");
        return text.ToString();
    }
}
