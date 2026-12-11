using FamilyQuant.Report;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace FamilyQuant.Tests;

internal static partial class Program
{
    [TestCommandTable]
    private static IEnumerable<TestCommand> ReportTableStreamingCommands() =>
    [new("--test-report-table-streaming", 10496, TestCommandPhase.Raw,
        args => args is ["--test-report-table-streaming"] or ["--test-report-table-streaming", "--scale"], (args, _) =>
        {
            ReportTableStreamingTests(args.Length == 2);
            Console.WriteLine($"===== {passed} passed, {failed} failed, {skipped} skipped =====");
            return failed == 0 ? 0 : 1;
        })];

    private static void ReportTableStreamingTests(bool scale)
    {
        Section("OOM2 native report tables stream without a table-sized string");
        string root = Path.Combine(Path.GetTempPath(), "report-table-streaming-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        var clock = Stopwatch.StartNew();
        using (var builder = new ReportCsvBuilder())
        {
            builder.Append("label,value\r\n\"a,\"\"b\r\n").Append("c\",1\r\n");
            builder.Append("\uD83D").Append("\uDE00,2\r\n");
            using var csv = builder.Complete();
            const string expected = "label,value\r\n\"a,\"\"b\r\nc\",1\r\n\uD83D\uDE00,2\r\n";
            using var memory = new MemoryStream(); csv.CopyTo(memory);
            Check("OOM2 quoted newlines, escapes and split surrogate pairs keep the former UTF-8 bytes", memory.ToArray().SequenceEqual(Encoding.UTF8.GetBytes(expected)));
            var table = ReportCsvTable.Build("quoted", "Quoted", csv, "", "value", "label");
            using var rows = (ReportDiskRows)table.Rows;
            Check("OOM2 parsed disk rows preserve exact cells and selected column order", table.Rows.Count == 2
                && table.Rows[0].SequenceEqual(new[] { "1", "a,\"b\r\nc" }) && table.Rows[1][1] == "\uD83D\uDE00");
            Check("OOM2 repeated and sequential reads agree", table.Rows.Select(r => r.ToArray()).SelectMany(r => r)
                .SequenceEqual(Enumerable.Range(0, table.Rows.Count).SelectMany(i => table.Rows[i])));
            string preserved = Path.Combine(root, "preserved.csv"); File.WriteAllText(preserved, "previous complete CSV");
            using var cancel = new CancellationTokenSource(); cancel.Cancel();
            Check("OOM2 cancelled CSV publish keeps the previous file and removes staging files", Throws<OperationCanceledException>(() => csv.WriteTo(preserved, cancel.Token))
                && File.ReadAllText(preserved) == "previous complete CSV" && Directory.GetFiles(root, ".fq-csv-*.tmp").Length == 0);
            string bom = Path.Combine(root, "bom.csv"); csv.WriteTo(bom, includeByteOrderMark: true);
            Check("OOM2 legacy BOM exports retain their exact encoding", File.ReadAllBytes(bom).SequenceEqual(new byte[] { 239, 187, 191 }.Concat(Encoding.UTF8.GetBytes(expected))));
        }
        Check("OOM2 duplicate columns and malformed quoting remain refused", Throws<InvalidDataException>(() => ReportCsvTable.Build("x", "x", "a,a\n1,2\n", ""))
            && Throws<InvalidDataException>(() => ReportCsvTable.Build("x", "x", "a\n\"unclosed", "")));

        // A native producer, not a generic stream of padding: every repeated row has all 17
        // former analytics cells. The independent row lexeme below is the old emitter's answer.
        int count = scale ? 300_000 : 256;
        string sequence = new('A', scale ? 8192 : 128);
        var peptide = new AnalyticsPeptide { Run = "synthetic", Side = "identified", Sequence = sequence, Charge = 2, Mass = 123,
            Areas = new double[] { 1, 2, 3, 4, 5, 6 }, Envelope = 21, ReferenceCalibratedEnvelope = 42, FamilyUserId = 7 };
        const string header = "run,side,sequence,charge,mass,area_m0,area_m1,area_m2,area_m3,area_m4,area_m5,envelope_unadjusted,envelope_reference_calibrated,isotopes_credited,under_sampled,under_sampled_estimate,family_userid\n";
        string row = "synthetic,identified," + sequence + ",2,123,1,2,3,4,5,6,21,42,6,0,0,7\n";
        using var expectedHash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        expectedHash.AppendData(Encoding.UTF8.GetBytes(header)); byte[] rowBytes = Encoding.UTF8.GetBytes(row);
        for (int i = 0; i < count; i++) expectedHash.AppendData(rowBytes);
        string expectedDigest = Convert.ToHexString(expectedHash.GetHashAndReset());
        using var native = AnalyticsCsv.BuildPeptideCsv(Enumerable.Repeat(peptide, count));
        string nativePath = Path.Combine(root, "peptide_representatives.csv"); native.WriteTo(nativePath);
        using (var input = File.OpenRead(nativePath))
            Check("OOM2 native CSV is byte-identical to the independent former row emitter", Convert.ToHexString(SHA256.HashData(input)) == expectedDigest);
        Check("OOM2 native CSV retains every row and exact byte length", native.ByteLength == Encoding.UTF8.GetByteCount(header) + (long)rowBytes.Length * count
            && new FileInfo(nativePath).Length == native.ByteLength);
        Console.WriteLine($"OOM2 native CSV: {native.ByteLength} bytes; {count} rows; {clock.Elapsed.TotalSeconds:F1} s; SHA256 {expectedDigest}");
        if (scale)
        {
            Check("OOM2 scale exceeds both a billion UTF-16 characters and Int32.MaxValue ASCII characters", native.ByteLength > 2_400_000_000L);
            Check("OOM2 large CSV cannot silently re-enter a string API", Throws<InvalidOperationException>(() => native.SmallText()));
        }
        var nativeTable = ReportCsvTable.Build("native", "Native peptide representatives", native, "Exact native cells");
        using var nativeRows = (ReportDiskRows)nativeTable.Rows;
        Check("OOM2 disk table retains the first, middle and last complete native rows", nativeTable.Rows.Count == count
            && new[] { 0, count / 2, count - 1 }.All(i => nativeTable.Rows[i][2] == sequence && nativeTable.Rows[i][4] == "123" && nativeTable.Rows[i][16] == "7"));
        Console.WriteLine($"OOM2 parsed rows: {nativeRows.DiskBytes} disk bytes; {clock.Elapsed.TotalSeconds:F1} s");
        var document = new ReportDocument { Sections = new[] { new ReportSection(ReportSectionIds.Results, "Results", Array.Empty<ReportBlock>()) } };
        var sheets = new[] { new ReportSupplementSheet("native", ReportSectionIds.Results, "Native cells", nativeTable) };
        string workbook = Path.Combine(root, "native.xlsx"); ReportSupplementWorkbook.Write(workbook, document, sheets);
        if (!scale)
        {
            Check("OOM2 workbook file and compatibility byte API are identical", File.ReadAllBytes(workbook).SequenceEqual(ReportSupplementWorkbook.BuildBytes(document, sheets)));
            var operation = new FamilyQuant.Operations.OperationContext();
            string staged = Path.Combine(root, "staged.xlsx"); ReportSupplementWorkbook.WriteStaged(staged, document, sheets, operation: operation);
            Check("OOM2 writing a private workbook does not commit the report operation", !operation.HasCommitted && File.ReadAllBytes(staged).SequenceEqual(File.ReadAllBytes(workbook)));
        }
        using (var zip = System.IO.Compression.ZipFile.OpenRead(workbook))
        using (var xml = System.Xml.XmlReader.Create(zip.GetEntry("xl/worksheets/sheet2.xml")!.Open()))
        {
            int rows = 0, exactSequences = 0;
            while (xml.Read())
                if (xml.NodeType == System.Xml.XmlNodeType.Element && xml.LocalName == "row") rows++;
                else if (xml.NodeType == System.Xml.XmlNodeType.Text && xml.Value == sequence) exactSequences++;
            Check("OOM2 streamed workbook retains every full native row", rows == count + 1 && exactSequences == count);
        }
        ReportTableStreamingHtmlTests(root);
        ReportTableStreamingPublicationTests(root);
        File.WriteAllText(Path.Combine(root, "receipt.txt"), $"rows={count}\nbytes={native.ByteLength}\nsha256={expectedDigest}\nscale={scale}\nwall_seconds={clock.Elapsed.TotalSeconds.ToString("F3", CultureInfo.InvariantCulture)}\npeak_working_set={Process.GetCurrentProcess().PeakWorkingSet64}\n");
        Console.WriteLine("OOM2 evidence: " + root);
    }

    private static void ReportTableStreamingHtmlTests(string root)
    {
        using var csv = new ReportCsvBuilder(string.Join(',', PeptideSharingReport.Columns) + "\n");
        for (int row = 0; row < 2001; row++) csv.AppendJoin(',', new[] { "PSM only", "Overall ion current", "Family-unique",
            row is 0 or 1000 ? "Run mean" : "Per run", "synthetic", "1", "2", "50", "%", "", "1", "0.5", "" }).Append('\n');
        using var native = csv.Complete();
        var table = ReportCsvTable.Build("export:" + PeptideSharingReport.CsvFile, "Sharing", native, "");
        using var rows = (ReportDiskRows)table.Rows;
        var provenance = ReportCsvTable.Build("export:" + PeptideSharingReport.ProvenanceFile, "Provenance",
            "field,value\ndefinition,Stored synthetic definition\nhomology_source,Stored synthetic hits\nattribution_source,Stored synthetic attribution\n", "");
        using var provenanceRows = (ReportDiskRows)provenance.Rows;
        var document = new ReportDocument { Sections = new[] { new ReportSection(ReportSectionIds.Results, "Results",
            new ReportBlock[] { new ReportParagraph(PeptideSharingReport.Id, "Stored summary") }) } };
        var sheets = new[] { new ReportSupplementSheet(table.Id, ReportSectionIds.Results, "Sharing", table),
            new ReportSupplementSheet(provenance.Id, ReportSectionIds.Results, "Provenance", provenance) };
        var html = HtmlReportPayloadBuilder.Build(document, sheets, wordFileName: "A & report.docx");
        Check("OOM2 large HTML table binds summary cells only and links the complete CSV", html.PeptideSharing is { SummaryOnly: true, Rows.Length: 2, DetailCsv: "A%20%26%20report_data/peptide_sharing.csv" }
            && html.Fields.Count < 30 && table.Rows.Count == 2001);
        Check("OOM2 summary preview numbers keep their original workbook row bindings", html.PeptideSharing!.Rows
            .Select(row => html.Fields[row[7]]).Select(field => field.Source.Row).SequenceEqual(new int?[] { 2, 1002 }));
        Check("OOM2 standalone CSV links remain alongside the HTML file", HtmlReportPayloadBuilder.Build(document, sheets,
            context: new() { CsvDirectoryName = "" }).PeptideSharing!.DetailCsv == PeptideSharingReport.CsvFile);
        Check("OOM2 excluded studies publish no detail link or hidden fields", HtmlReportPayloadBuilder.Build(document, sheets,
            new() { ExcludedIds = new[] { PeptideSharingReport.Id } }).PeptideSharing == null);
        string path = Path.Combine(root, "summary.html"); HtmlReportWriter.Write(path, html);
        Check("OOM2 HTML stays bounded while full native detail is preserved", new FileInfo(path).Length < 2_000_000);
    }

    private static void ReportTableStreamingPublicationTests(string root)
    {
        using var csv = ReportCsvContent.From("family,value\nSynthetic,50\n");
        var document = new ReportDocument { Sections = new[] { new ReportSection(ReportSectionIds.Results, "Results", Array.Empty<ReportBlock>()) } };
        var export = new ReportProjectExport(document, new Dictionary<string, ReportCsvContent> { ["native.csv"] = csv }, Array.Empty<ReportPlacedFigure>());
        string target = Path.Combine(root, "bundle.docx"); ReportProjectExporter.Write(export, target);
        Check("OOM2 complete report publication delivers native CSVs beside HTML links", File.ReadAllText(Path.Combine(root, "bundle_data", "native.csv")) == csv.SmallText()
            && File.Exists(target) && File.Exists(ReportSupplementWorkbook.PathForReport(target)) && File.Exists(HtmlReportWriter.PathForReport(target)));

        string stage = Path.Combine(root, "rollback-stage"); Directory.CreateDirectory(stage);
        string word = Path.Combine(stage, "rollback.docx"), book = ReportSupplementWorkbook.PathForReport(word), html = HtmlReportWriter.PathForReport(word);
        string destination = Path.Combine(root, "rollback.docx"), destinationBook = ReportSupplementWorkbook.PathForReport(destination), destinationHtml = HtmlReportWriter.PathForReport(destination);
        foreach (string path in new[] { word, book, html }) File.WriteAllText(path, "new report");
        foreach (string path in new[] { destination, destinationBook, destinationHtml }) File.WriteAllText(path, "previous report");
        var prepared = new ReportProjectExport(document, new Dictionary<string, string> { ["a.csv"] = "new a", ["b.csv"] = "new b" }, Array.Empty<ReportPlacedFigure>());
        var companions = ReportProjectExporter.StageCsv(prepared, word, destination);
        string data = Path.Combine(root, "rollback_data"); Directory.CreateDirectory(data); string first = Path.Combine(data, "a.csv"); File.WriteAllText(first, "previous a");
        Exception? refusal = null;
        try { ReportArtifactPublication.Publish(word, book, destination, new(),
            step => { if (step == 3) Directory.CreateDirectory(Path.Combine(data, "b.csv")); }, companions); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { refusal = error; }
        Check("OOM2 a failed companion rename restores native CSV and all three report files", refusal != null && File.ReadAllText(first) == "previous a"
            && new[] { destination, destinationBook, destinationHtml }.All(path => File.ReadAllText(path) == "previous report"));
        foreach (var content in prepared.CsvExports.Values) content.Dispose();
    }
}
