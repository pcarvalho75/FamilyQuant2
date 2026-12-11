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
