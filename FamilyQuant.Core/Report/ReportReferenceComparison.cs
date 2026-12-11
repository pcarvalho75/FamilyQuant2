using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace FamilyQuant.Report;

/// <summary>One exact native table shared by Word, workbook, HTML and CSV, including input rows,
/// exclusions, base, raw sum and metrics. No report writer recomputes a comparison.</summary>
public static class ReportReferenceComparison
{
    public const string Prefix = "reference-comparison:";
    public const string VariantsPrefix = "reference-variants:";
    public const string Method = "Arithmetic mean of native per-run headline shares on the selected Normalize to base. Only families with positive values on both sides enter; both profiles are rescaled to 100 over those families. Rescaling makes the comparison independent of the base's total; different per-run denominators can still change the weighting. Overlap is the sum of minima; Spearman rho uses average ranks for ties. Differences are FamilyQuant minus reference in percentage points; ratios use the rescaled values. A mapped family in assignment conflict is excluded with that reason. It is not compared as zero and it is not described as missing from the project.";
    public static string Number(double? value) => value?.ToString("R", CultureInfo.InvariantCulture) ?? "";

    public static ReportTable Table(ReferenceComparisonResult result)
    {
        var rows = new List<IReadOnlyList<string>>();
        void Row(string type, string label, string fq = "", string reference = "", string difference = "", string ratio = "", string details = "") =>
            rows.Add(new[] { type, label, fq, reference, difference, ratio, details });
        var r = result.Reference;
        Row("Metadata", "Name", details: r.Name); Row("Metadata", "Citation", details: r.Citation);
        Row("Metadata", "Figure title", details: r.FigureTitle); Row("Metadata", "Figure method subtitle", details: r.FigureSubtitle);
        Row("Metadata", "Reference basis / note", details: r.BasisNote); Row("Metadata", "Normalize to", details: result.BaseName);
        Row("Metadata", "Input numeric sum (%)", reference: Number(result.InputSum), details: "As entered; traces have no numeric value.");
        if (Math.Abs(result.InputSum - 100) > 1) Row("Warning", "Input total", details: "The input sum differs from 100 by more than 1 percentage point.");
        Row("Metric", "Profile overlap (%)", fq: Number(result.Overlap));
        Row("Metric", "Spearman rho", fq: result.Rho.HasValue ? Number(result.Rho) : result.RhoStatus);
        Row("Metric", "n", fq: result.N.ToString(CultureInfo.InvariantCulture));
        Row("Method", "Comparison", details: Method);
        foreach (var f in result.Families)
            Row("Compared", f.Label, Number(f.FamilyQuantPercent), Number(f.ReferencePercent), Number(f.Difference), Number(f.Ratio), f.Key);
        foreach (var f in result.Families)
            Row("Before rescaling", f.Label, f.HeadlinePercent.ToString("R", CultureInfo.InvariantCulture), f.PublishedPercent.ToString("R", CultureInfo.InvariantCulture), details: f.Key);
        foreach (var row in r.Rows)
            Row("Input", row.Label, reference: row.Percent?.ToString("R", CultureInfo.InvariantCulture) ?? "traces", details: row.FamilyKey ?? "Unmapped");
        foreach (var f in result.Families)
            Row("Native", f.Label, f.FamilyQuantPercent.ToString("R", CultureInfo.InvariantCulture), f.ReferencePercent.ToString("R", CultureInfo.InvariantCulture),
                f.Difference.ToString("R", CultureInfo.InvariantCulture), f.Ratio?.ToString("R", CultureInfo.InvariantCulture) ?? "", f.Key);
        foreach (var row in result.Excluded)
            Row("Excluded", row.Label, reference: row.Percent.HasValue ? Number(row.Percent) : "", details: row.Reason + (row.FamilyKey == null ? "" : "; " + row.FamilyKey));
        return new(Prefix + r.Id, r.Name, new[] { "Record", "Family or label", "FamilyQuant (%)", "Reference (%)", "Difference (pp)", "Ratio", "Details" }, rows,
            "Reference: " + r.Citation + ". " + r.BasisNote + ". Normalize to: " + result.BaseName + ". " + Method);
    }

    public static ReportCsvContent Csv(ReportTable table)
    {
        using var text = new ReportCsvBuilder();
        void Row(IReadOnlyList<string> row) => text.AppendJoin(',', row.Select(CsvFormatting.AlwaysQuoted)).Append('\n');
        Row(table.Columns); foreach (var row in table.Rows) Row(row);
        return text.Complete();
    }

    public static IReadOnlyList<ReferenceComparisonResult> Build(FamilyClusterFile project, QuantManifest manifest) =>
        (project.ReferenceCompositions ?? new()).SelectMany(ReferenceComparisonStudy.Expand).Select(r => ReferenceComparisonStudy.Build(project, manifest, r)).ToArray();

    public static ReportResultPacket Apply(ReportResultPacket packet, IReadOnlyList<ReferenceComparisonResult> comparisons)
    {
        if (comparisons.Count == 0) return packet;
        var tables = comparisons.Select(Table).ToArray();
        var exports = packet.CsvExports.ToDictionary(p => p.Key, p => p.Value, StringComparer.Ordinal);
        for (int i = 0; i < tables.Length; i++) exports.Add("reference_comparison_" + (i + 1).ToString(CultureInfo.InvariantCulture) + ".csv", Csv(tables[i]));
        var variants = comparisons.GroupBy(c => c.Reference.SourceReferenceId ?? c.Reference.Id, StringComparer.Ordinal).Where(g => g.Count() > 1).Select(g =>
            new ReportTable(VariantsPrefix + g.Key, g.First().Reference.Name + " - mapping variants",
                new[] { "Mapping", "Input sum (%)", "Common n", "Overlap (%)", "Spearman rho", "Basis and mapping reason" },
                g.Select(c => (IReadOnlyList<string>)new[] { c.Reference.SourceReferenceId == null ? "As mapped" : c.Reference.Name,
                    Number(c.InputSum), c.N.ToString(CultureInfo.InvariantCulture), Number(c.Overlap), c.Rho.HasValue ? Number(c.Rho) : c.RhoStatus, c.Reference.BasisNote }).ToArray(),
                "Alternative mappings of the same unmodified raw table, compared together. Each row retains its own common families and metrics. " + g.First().Reference.Citation)).ToArray();
        for (int i = 0; i < variants.Length; i++) exports.Add("reference_variants_" + (i + 1).ToString(CultureInfo.InvariantCulture) + ".csv", Csv(variants[i]));
        return new(packet.Sections.Select(s => s.Id == ReportSectionIds.Results ? s with { Blocks = s.Blocks.Concat(variants).Concat(tables).ToArray() } : s).ToArray(), exports);
    }
}
