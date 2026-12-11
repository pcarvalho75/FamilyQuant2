using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Validation;
using FamilyQuant.Report;
using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using FamilyQuant.DeNovo;

namespace FamilyQuant.Tests;

internal static partial class Program
{
    private static void PeptideSharingReportTests(FamilyClusterFile project, System.Collections.Generic.List<QuantRow> rows,
        QuantManifest manifest, PeptideSharingResult study)
    {
        string beforeRows = JsonSerializer.Serialize(rows), beforeProject = JsonSerializer.Serialize(project);
        manifest.PeptideSharing = study;
        var stored = PeptideSharingStudy.Build(rows, manifest, project);
        Check("PU1 reuses stored best-score de novo hits", stored.DeNovoHitSource.StartsWith("Stored PU1", StringComparison.Ordinal)
            && JsonSerializer.Serialize(stored.DeNovoBestProteinIds) == JsonSerializer.Serialize(study.DeNovoBestProteinIds));
        Check("PU1 source quantitation and curation unchanged", JsonSerializer.Serialize(rows) == beforeRows && JsonSerializer.Serialize(project) == beforeProject);
        var attribution = FamilyEnvelopeQuant.BuildAttributionFromCuration(rows, project);
        var native = FamilyEnvelopeQuant.AttributePeptides(FamilyEnvelopeQuant.PreparePeptides(rows), attribution);
        foreach (string basis in new[] { "PSM only", "PSM and de novo" })
        {
            var selected = FamilyEnvelopeQuant.AttributePeptides(native.Peptides.Where(p => basis != "PSM only" || p.Peptide.Side == "identified").Select(p => p.Peptide).ToList(), attribution);
            var table = FamilyEnvelopeQuant.BuildFromAttributedPeptides(selected);
            double Signal(string name) => study.Series.Single(s => s.Basis == basis && s.Metric == name && s.Population == "Ion current" && !s.FamilyUserId.HasValue).Runs.Single().Numerator;
            string Printed(double value) => value.ToString("G6", CultureInfo.InvariantCulture);
            var contaminants = FamilyContaminants.OnlyIds(project);
            double familyUnique = table.Families.Where(f => !contaminants.Contains(f.FamilyUserId)).Sum(f => f.Signal(SharedPeptidePolicy.FamilyUnique));
            double contaminant = table.Families.Where(f => contaminants.Contains(f.FamilyUserId)).Sum(f => f.Signal(SharedPeptidePolicy.FamilyUnique));
            Check("PU1 family table closure to printed digit " + basis,
                Printed(Signal("Family-unique")) == Printed(familyUnique) && Printed(Signal("Contaminants")) == Printed(contaminant)
                && Printed(Signal("Shared between families")) == Printed(table.SharedTotalEnvelopeReferenceCalibrated)
                && Printed(Signal("Unattributed")) == Printed(table.UnattributedTotalEnvelopeReferenceCalibrated)
                && Printed(Signal("Family-unique") + Signal("Shared between families") + Signal("Unattributed") + Signal("Contaminants")) == Printed(table.MeasuredTotalEnvelopeReferenceCalibrated));
        }
        double[] signals = { 40, 10, 20, 10, 20 };
        var twoRows = rows.Concat(rows.Take(5).Select((row, i) => Qr("identified", "r2", i + 20, 2, row.Sequence, signals[i], signals[i]))).ToList();
        var two = PeptideSharingStudy.Build(twoRows, manifest, project);
        var pu = two.Series.Single(s => s.Basis == "PSM only" && s.Metric == "Protein-unique" && !s.FamilyUserId.HasValue);
        Check("PU1 arithmetic per-run mean and sample SD", pu.Mean == .25 && Math.Abs(pu.SampleSd!.Value - Math.Sqrt(.045)) < 1e-14);
        Check("PU1 distinct sequences differ from representatives across runs", two.Series.Single(s => s.Population == "Distinct sequences" && s.Metric == "Multiple proteins" && s.AcrossRuns).Runs.Single().Base == 5
            && two.Representatives.Count(p => p.Side == "identified") == 10);
        foreach (var series in two.Series.Where(s => s.Metric == "Protein-unique"))
        {
            var family = two.Series.Single(s => s.Basis == series.Basis && s.Metric == "Family-unique" && s.FamilyUserId == series.FamilyUserId);
            Check("PU1 protein-unique <= family-unique " + series.Basis + " family " + series.FamilyUserId,
                series.Runs.Zip(family.Runs).All(pair => pair.First.Numerator <= pair.Second.Numerator));
        }
        Check("PU1 ratio denominator and zero-family unavailable", two.Series.Single(s => s.Basis == "PSM only" && s.Metric == "Protein-unique / family-unique" && s.FamilyUserId == 1).Runs[0].Fraction == 1.0 / 3
            && two.Series.Single(s => s.Basis == "PSM only" && s.Metric == "Protein-unique / family-unique" && s.FamilyUserId == 2).Runs.All(r => r.Fraction == null));
        var empty = PeptideSharingStudy.Build(Array.Empty<QuantRow>(), manifest, project);
        Check("PU1 zero base is unavailable", empty.Series.All(s => s.Mean == null && s.SampleSd == null && s.Runs.All(r => r.Fraction == null)));
        string directory = Path.Combine(Path.GetTempPath(), "peptide-sharing-fixture");
        Directory.CreateDirectory(directory);
        string input = Path.Combine(directory, "source.fqproj");
        ProjectStore.WriteFqproj(input, project, rows, manifest);
        string inputHash = FileFingerprint.Sha256(input);
        string output = Path.Combine(directory, "export");
        PeptideSharingExport(input, output);
        Check("PU1 copy command preserves the input file", FileFingerprint.Sha256(input) == inputHash);
        var opened = ProjectStore.ReadFqproj(Path.Combine(output, "peptide_sharing.fqproj"));
        Check("PU1 saved project retains representatives and exact study values", JsonSerializer.Serialize(opened.manifest.PeptideSharing!.Series) == JsonSerializer.Serialize(study.Series)
            && opened.manifest.PeptideSharing.Representatives.Count == 7);
        PeptideSharingPublicationTests(opened.fcf, opened.manifest.PeptideSharing!, output);
        PeptideSharingStudy.RequireCurrent(opened.manifest.PeptideSharing!, opened.quant, opened.fcf);
        string word = Path.Combine(output, "peptide_sharing.docx"), book = ReportSupplementWorkbook.PathForReport(word);
        using (var package = WordprocessingDocument.Open(word, false))
        {
            Check("PU1 Word contains a native table and the verbatim definition", package.MainDocumentPart!.Document!.Body!.Descendants<DocumentFormat.OpenXml.Wordprocessing.Table>().Any()
                && package.MainDocumentPart.Document.InnerText.Contains(PeptideSharingStudy.DeNovoDefinition, StringComparison.Ordinal));
            Check("PU1 Word table satisfies OpenXML schema", !new OpenXmlValidator().Validate(package).Any());
        }
        using (var package = SpreadsheetDocument.Open(book, false))
            Check("PU1 workbook satisfies OpenXML schema", !new OpenXmlValidator().Validate(package).Any());
        var csv = File.ReadAllText(Path.Combine(output, PeptideSharingReport.CsvFile));
        var expected = PeptideSharingReport.Csv(opened.manifest.PeptideSharing!, PeptideSharingReport.Labels(study, project));
        Check("PU1 CSV is the exact stored table projection", csv == expected);
        string provenance = File.ReadAllText(Path.Combine(output, PeptideSharingReport.ProvenanceFile));
        var storedSharing = opened.manifest.PeptideSharing!;
        var provenanceTable = ReportCsvTable.Build("peptide-sharing-provenance", "provenance", provenance, "", "field", "value");
        string ProvenanceField(string name) => provenanceTable.Rows.Single(r => r[0] == name)[1];
        Check("PU1 companion file carries the three texts once", provenance == PeptideSharingReport.ProvenanceCsv(storedSharing)
            && ProvenanceField("definition") == storedSharing.Method
            && ProvenanceField("homology_source") == storedSharing.DeNovoHitSource
            && ProvenanceField("attribution_source") == storedSharing.FamilyAttributionSource);
        Check("PU1 data rows no longer carry the provenance texts",
            (storedSharing.Method.Length == 0 || !csv.Contains(storedSharing.Method, StringComparison.Ordinal))
            && (storedSharing.DeNovoHitSource.Length == 0 || !csv.Contains(storedSharing.DeNovoHitSource, StringComparison.Ordinal))
            && (storedSharing.FamilyAttributionSource.Length == 0 || !csv.Contains(storedSharing.FamilyAttributionSource, StringComparison.Ordinal))
            && !csv.Contains("\"definition\"", StringComparison.Ordinal)
            && !csv.Contains("\"homology_source\"", StringComparison.Ordinal)
            && !csv.Contains("\"attribution_source\"", StringComparison.Ordinal));
        var payload = PeptideSharingReport.Write(study, project, Path.Combine(directory, "trace"));
        string traceWord = Path.Combine(directory, "trace", "peptide_sharing.docx");
        Check("PU1 HTML contains the native Families table", payload.PeptideSharing?.Rows.Length > 0
            && File.ReadAllText(Path.ChangeExtension(traceWord, ".html")).Contains("peptide-sharing-section", StringComparison.Ordinal));
        Check("PU1 every HTML cell traces to its exact native workbook cell", ReportNumberTrace.RunHtmlBindings(payload, traceWord,
            ReportSupplementWorkbook.PathForReport(traceWord), project, manifest, Path.Combine(directory, "number-trace.tsv")) == 0);
        CaptureHtmlReportScreens(Path.Combine(directory, "screens"), payload, "families",
            "if(document.getElementById('peptide-sharing-section').hidden||!document.querySelector('#peptide-sharing-table td')||!document.getElementById('report-normalization').hidden)throw new Error('PU1 standalone table did not render cleanly');if([...document.querySelectorAll('#peptide-sharing-section select,#peptide-sharing-section summary,#peptide-sharing-table th')].some(e=>!e.title.trim()))throw new Error('PU1 hover help missing');document.querySelector('#peptide-sharing-section details').open=true;",
            "peptide-sharing-section");
        var summary = PeptideSharingReport.Summary(csv);
        Check("PU1 Word summary uses the same CSV display lexemes", summary.Rows.All(r => csv.Contains("\"" + r[3] + "\"", StringComparison.Ordinal)));
        var priorCulture = CultureInfo.CurrentCulture;
        string invariant = PeptideSharingReport.Csv(study, PeptideSharingReport.Labels(study, project));
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("pt-BR");
            Check("PU1 culture-independent report cells", PeptideSharingReport.Csv(study, PeptideSharingReport.Labels(study, project)) == invariant);
        }
        finally { CultureInfo.CurrentCulture = priorCulture; }
        Check("PU1 stale quantitation refuses report", Throws<InvalidDataException>(() => PeptideSharingStudy.RequireCurrent(study, twoRows, project)));
        Check("PU1 Help uses the verbatim de novo definition", HelpContent.Build(null, NormalizationMode.IdentifiedSignal, SharedPeptidePolicy.FamilyUnique)
            .Contains(PeptideSharingStudy.DeNovoDefinition, StringComparison.Ordinal));
        PeptideSharingBoundaryTests(project, rows, manifest, native, attribution);
    }
}
