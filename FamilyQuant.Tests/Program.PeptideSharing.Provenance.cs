using FamilyQuant.Report;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace FamilyQuant.Tests;

internal static partial class Program
{
    private static void PeptideSharingProvenanceTests()
    {
        const string method = "method, \"quoted\" sentinel";
        const string deNovo = "de novo source";
        const string family = "family source";
        var labels = new Dictionary<int, string>();
        var study = SyntheticSharingStudy(method, deNovo, family, 0);
        string csv = PeptideSharingReport.Csv(study, labels);
        string provenance = PeptideSharingReport.ProvenanceCsv(study);
        var parsed = ReportCsvTable.Build("peptide-sharing-provenance", "provenance", provenance, "", "field", "value");
        string Field(string name) => parsed.Rows.Single(r => r[0] == name)[1];
        Check("PU1 known answer companion carries the texts verbatim",
            parsed.Rows.Count == 3 && Field("definition") == method && Field("homology_source") == deNovo && Field("attribution_source") == family);
        Check("PU1 known answer rows omit provenance columns and texts",
            csv.StartsWith("\"basis\",\"scope\",\"rule\",\"statistic\",\"run\",\"numerator\",\"base\",\"value\",\"unit\",\"sample_sd\",\"available_runs\",\"value_fraction\",\"sample_sd_fraction\"\n", StringComparison.Ordinal)
            && !csv.Contains(method, StringComparison.Ordinal)
            && !csv.Contains(deNovo, StringComparison.Ordinal)
            && !csv.Contains(family, StringComparison.Ordinal)
            && !csv.Contains("homology_source", StringComparison.Ordinal)
            && csv.Contains("\"20.000000\"", StringComparison.Ordinal));
        string directory = Path.Combine(Path.GetTempPath(), "peptide-sharing-provenance");
        Directory.CreateDirectory(directory);
        var packet = PeptideSharingReport.Apply(new(new[]
        {
            new ReportSection(ReportSectionIds.Results, "Results", Array.Empty<ReportBlock>()),
        }, new Dictionary<string, string>()), study, labels);
        var utf8 = new UTF8Encoding(false);
        string dataPath = Path.Combine(directory, PeptideSharingReport.CsvFile);
        string provenancePath = Path.Combine(directory, PeptideSharingReport.ProvenanceFile);
        File.WriteAllText(dataPath, packet.CsvExports[PeptideSharingReport.CsvFile], utf8);
        File.WriteAllText(provenancePath, packet.CsvExports[PeptideSharingReport.ProvenanceFile], utf8);
        Check("PU1 known answer files match the export packet", File.ReadAllText(dataPath) == csv && File.ReadAllText(provenancePath) == provenance);
        var document = new ReportDocument { Title = "Synthetic provenance selection", Sections = packet.Sections };
        var layout = ReportSupplementLayout.Apply(document, packet.CsvExports);
        var companion = layout.Sheets.Single(sheet => sheet.Id == "export:" + PeptideSharingReport.ProvenanceFile);
        byte[] excluded = ReportSupplementWorkbook.BuildBytes(layout.Document, layout.Sheets,
            new ReportSelection { ExcludedIds = new[] { PeptideSharingReport.Id } });
        using (var zip = new System.IO.Compression.ZipArchive(new MemoryStream(excluded)))
        using (var reader = new StreamReader(zip.GetEntry("xl/workbook.xml")!.Open()))
            Check("PU1 excluding the study also excludes its provenance worksheet", !reader.ReadToEnd().Contains(companion.Name, StringComparison.Ordinal));

        string reportPath = Path.Combine(directory, "preserved-" + Guid.NewGuid().ToString("N") + ".html");
        const string previous = "previous complete report";
        File.WriteAllText(reportPath, previous, utf8);
        var invalidPayload = new HtmlReportPayload { Fields = new Dictionary<string, HtmlReportField>
            { ["invalid"] = new("not finite", double.NaN, "", new()) } };
        Check("HTML streaming preserves an existing report when serialization refuses a value",
            Throws<ArgumentException>(() => HtmlReportWriter.Write(reportPath, invalidPayload)) && File.ReadAllText(reportPath) == previous);
        string[] temporaryBefore = Directory.GetFiles(directory, ".fq-html-*.tmp");
        string absentPath = Path.Combine(directory, "absent-" + Guid.NewGuid().ToString("N") + ".html");
        Check("HTML serializer refusal leaves no incomplete target or temporary page",
            Throws<ArgumentException>(() => HtmlReportWriter.Write(absentPath, invalidPayload)) && !File.Exists(absentPath)
            && Directory.GetFiles(directory, ".fq-html-*.tmp").Order().SequenceEqual(temporaryBefore.Order()));
        var validPayload = new HtmlReportPayload { Title = "Quoted \" < & > text", Fields = new Dictionary<string, HtmlReportField>
        {
            ["z"] = new("last", .125, "%", new()), ["a"] = new("first \" < & >", 1, "", new()),
        } };
        // Independent replay of the pre-streaming insertion path, with the unchanged
        // serializer options. This checks byte parity, not just two calls to the new helper.
        var options = (System.Text.Json.JsonSerializerOptions)typeof(HtmlReportWriter)
            .GetField("Options", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)!.GetValue(null)!;
        using (var templateStream = typeof(HtmlReportWriter).Assembly.GetManifestResourceStream("FamilyQuant.Report.Html.Template")!)
        using (var templateReader = new StreamReader(templateStream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true))
        {
            string template = templateReader.ReadToEnd().ReplaceLineEndings("\n");
            const string marker = "<script id=\"fq-data\" type=\"application/json\"></script>";
            int insertion = template.IndexOf(marker, StringComparison.Ordinal) + marker.IndexOf('>') + 1;
            var ordered = validPayload with { Fields = new SortedDictionary<string, HtmlReportField>(validPayload.Fields.ToDictionary(p => p.Key, p => p.Value), StringComparer.Ordinal) };
            byte[] legacy = utf8.GetBytes(template.Insert(insertion, System.Text.Json.JsonSerializer.Serialize(ordered, options)));
            HtmlReportWriter.Write(reportPath, validPayload);
            Check("HTML streamed file and byte helper match the pre-streaming template insertion bytes",
                legacy.SequenceEqual(File.ReadAllBytes(reportPath)) && legacy.SequenceEqual(HtmlReportWriter.BuildBytes(validPayload)));
        }

        const int rows = 451234;
        string mark = "SENTINEL-PROVENANCE";
        string scaleMethod = ProvenanceText(2112, mark), scaleDeNovo = ProvenanceText(224, mark), scaleFamily = ProvenanceText(42, mark);
        var scale = SyntheticSharingStudy(scaleMethod, scaleDeNovo, scaleFamily, rows - 10);
        string scaleCsv = PeptideSharingReport.Csv(scale, labels);
        string scaleProvenance = PeptideSharingReport.ProvenanceCsv(scale);
        int newlines = 0;
        foreach (char c in scaleCsv) if (c == '\n') newlines++;
        var scaleParsed = ReportCsvTable.Build("peptide-sharing-provenance", "provenance", scaleProvenance, "", "field", "value");
        string ScaleField(string name) => scaleParsed.Rows.Single(r => r[0] == name)[1];
        Check("PU1 scale export stays under the single-string limit",
            newlines == rows + 1 && scaleCsv.Length > 0 && scaleCsv.Length < 1073741791
            && !scaleCsv.Contains(mark, StringComparison.Ordinal)
            && scaleCsv.Contains("\"Identified peptides\",\"Count\",\"Across runs\",\"R1\",\"1\",\"1\",\"1\",\"count\",\"\",\"1\",\"1\",\"\"", StringComparison.Ordinal));
        Check("PU1 scale companion keeps the three texts",
            ScaleField("definition") == scaleMethod && ScaleField("homology_source") == scaleDeNovo && ScaleField("attribution_source") == scaleFamily
            && scaleMethod.Length == 2112 && scaleDeNovo.Length == 224 && scaleFamily.Length == 42);
        string scaleDirectory = Path.Combine(directory, "scale");
        Directory.CreateDirectory(scaleDirectory);
        File.WriteAllText(Path.Combine(scaleDirectory, PeptideSharingReport.CsvFile), scaleCsv, utf8);
        File.WriteAllText(Path.Combine(scaleDirectory, PeptideSharingReport.ProvenanceFile), scaleProvenance, utf8);
        Check("PU1 scale files are the exported strings",
            new FileInfo(Path.Combine(scaleDirectory, PeptideSharingReport.CsvFile)).Length == utf8.GetByteCount(scaleCsv)
            && File.ReadAllText(Path.Combine(scaleDirectory, PeptideSharingReport.ProvenanceFile)) == scaleProvenance);
    }

    private static string ProvenanceText(int length, string mark) => mark + new string('x', length - mark.Length);

    private static PeptideSharingResult SyntheticSharingStudy(string method, string deNovo, string family, int bulkRows)
    {
        var series = new List<PeptideSharingSeries>(10 + bulkRows);
        foreach (string basis in new[] { "PSM only", "PSM and de novo" })
            foreach (string metric in new[] { "Family-unique", "Shared between families", "Unattributed", "Contaminants", PeptideSharingStudy.AssignmentConflicts })
                series.Add(new PeptideSharingSeries
                {
                    Basis = basis, Population = "Ion current", Metric = metric, Unit = "%", AcrossRuns = true, Mean = 0.2,
                    Runs = new() { new() { Run = "R1", Numerator = 0.2, Base = 1, Fraction = 0.2 } },
                });
        var shared = new List<PeptideSharingReading> { new() { Run = "R1", Numerator = 1, Base = 1, Fraction = 1 } };
        for (int i = 0; i < bulkRows; i++)
            series.Add(new PeptideSharingSeries
            {
                Basis = "PSM only", Population = "Peptides", Metric = "Count", Unit = "count", AcrossRuns = true, Mean = 1, Runs = shared,
            });
        return new PeptideSharingResult
        {
            FormatVersion = PeptideSharingStudy.CurrentFormatVersion,
            Method = method, DeNovoHitSource = deNovo, FamilyAttributionSource = family, Series = series,
        };
    }
}
