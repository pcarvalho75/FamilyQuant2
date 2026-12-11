using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace FamilyQuant.Report;

public static class CompositionPublicationExport
{
    private static string Number(double? value) => value.HasValue ? value.Value.ToString("R", CultureInfo.InvariantCulture) : "NA";
    private static string Percent(double? value) => value.HasValue ? (100 * value.Value).ToString("F6", CultureInfo.InvariantCulture) : "NA";
    private static string Csv(IEnumerable<string> header, IEnumerable<IEnumerable<string>> rows)
    {
        var text = new StringBuilder();
        void Row(IEnumerable<string> cells) => text.AppendJoin(',', cells.Select(CsvFormatting.AlwaysQuoted)).Append('\n');
        Row(header); foreach (var row in rows) Row(row); return text.ToString();
    }
    public static string ClosureCsv(CompositionFigureData data)
    {
        var rows = new List<string[]>();
        string Display(string value) => string.IsNullOrEmpty(value) ? "NA" : value;
        foreach (var bucket in data.Closure)
        {
            rows.Add(new[] { bucket.Label, "Run mean", "", "NA", "NA", Display(bucket.DisplayMean), Number(bucket.Mean),
                Display(bucket.DisplaySd), Number(bucket.SampleSd), bucket.AvailableRuns.ToString(CultureInfo.InvariantCulture), bucket.Unit, bucket.Reason });
            rows.AddRange(bucket.Runs.Select(run => new[] { bucket.Label, run.Run == "Across runs" ? "Across runs" : "Per run", run.Run,
                Number(run.Numerator), Number(run.Base), Display(run.Display), Number(run.Fraction), "NA", "NA", "NA", bucket.Unit, bucket.Reason }));
        }
        return Csv(new[] { "bucket", "statistic", "run", "numerator", "base", "value", "value_fraction", "sample_sd", "sample_sd_fraction", "available_runs", "unit", "reason" }, rows);
    }
    public static string CvCsv(CompositionFigureData data) => Csv(new[] { "family_key", "family_id", "family", "status", "mean_pct", "sample_sd_pp", "cv_pct",
        "available_runs", "mean_fraction", "sample_sd_fraction", "cv_ratio", "identified_mean_pct", "de_novo_mean_pct", "per_run_fractions_json" },
        data.AllFamilies.Select(row => new[] { row.Key, string.Join(";", row.FamilyIds), row.Label, row.Kind, Percent(row.Mean), Percent(row.SampleSd), Percent(row.Cv),
            row.Runs.Count(run => run.Fraction.HasValue).ToString(CultureInfo.InvariantCulture), Number(row.Mean), Number(row.SampleSd), Number(row.Cv),
            Percent(row.IdentifiedMean), Percent(row.DeNovoMean), JsonSerializer.Serialize(row.Runs.ToDictionary(run => run.Run, run => run.Fraction)) }));
    public static string OwnershipCsv(CompositionFigureData data) => Csv(new[] { "run", "unresolved_ownership_representatives", "ambiguous_moved_candidate_representatives" },
        data.ExcludedOwnership.Select(row => new[] { row.Run, row.UnresolvedRepresentatives.ToString(CultureInfo.InvariantCulture), row.AmbiguousMovedCandidates.ToString(CultureInfo.InvariantCulture) }));
    public static string InputsCsv(CompositionFigureData data) => Csv(new[] { "kind", "file", "sha256", "status" },
        data.Inputs.Select(row => new[] { row.Kind, row.File, row.Sha256, row.Status }));

    /// <summary>One data packet supplies TABLE 1, S4 and both publication widths.</summary>
    public static IReadOnlyList<PublicationFigureFiles> Write(CompositionFigureData data, string output, string? panelTitle = null)
    {
        output = Path.GetFullPath(output);
        if (Directory.Exists(output) && Directory.EnumerateFileSystemEntries(output).Any()) throw new IOException("Choose a fresh composition output directory.");
        Directory.CreateDirectory(output);
        var exports = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["closure.csv"] = ClosureCsv(data), ["cv.csv"] = CvCsv(data), ["ownership_counts.csv"] = OwnershipCsv(data), ["input_sources.csv"] = InputsCsv(data),
        };
        foreach (var pair in exports) File.WriteAllText(Path.Combine(output, pair.Key), pair.Value, new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(output, "composition_data.json"), JsonSerializer.Serialize(data, new JsonSerializerOptions { WriteIndented = true }), new UTF8Encoding(false));
        var document = new ReportDocument
        {
            Title = CompositionPublication.Title,
            Sections = new[] { new ReportSection(ReportSectionIds.Results, "Composition tables", new ReportBlock[]
            {
                ReportCsvTable.Build("composition-closure", "Closure", exports["closure.csv"], "PSM and de novo measured base; NA retains the input or ownership reason. Decoy counts are global PSM counts.",
                    "bucket", "statistic", "run", "value", "sample_sd", "unit", "reason"),
                ReportCsvTable.Build("composition-cv", "CV per family", exports["cv.csv"], "Native assigned denominator; all stored families, including zero and unavailable statistics.",
                    "family", "status", "mean_pct", "sample_sd_pp", "cv_pct", "available_runs"),
            }) },
        };
        var layout = ReportSupplementLayout.Apply(document, exports);
        var sheets = ReportTableSupplements.Complete(layout.Document, layout.Sheets);
        ReportSupplementWorkbook.Write(Path.Combine(output, "composition_tables.xlsx"), layout.Document, sheets);
        var figures = new List<PublicationFigureFiles>(); var captions = new List<string>();
        foreach (var size in new[] { PublicationSize.SingleColumn, PublicationSize.DoubleColumn })
        {
            var figure = CompositionPublication.Build(data, size, panelTitle);
            string name = size == PublicationSize.SingleColumn ? "composition_85mm" : "composition_175mm";
            figures.Add(PublicationFigureWriter.Write(figure, Path.Combine(output, name)));
            captions.Add(name + "\n" + figure.Caption + "\n" + figure.LabelKeyText());
        }
        File.WriteAllText(Path.Combine(output, "caption.txt"), string.Join("\n\n", captions), new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(output, "composition_method_notes.txt"), CompositionPublication.MethodNotes(data) + "\n", new UTF8Encoding(false));
        return figures;
    }
}
