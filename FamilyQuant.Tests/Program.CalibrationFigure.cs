using FamilyQuant.Homology;
using FamilyQuant.Report;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;

namespace FamilyQuant.Tests;

internal static partial class Program
{
    [TestCommandTable]
    private static IEnumerable<TestCommand> CalibrationFigureCommands() =>
    [
        new("--calibration-figure", 100, TestCommandPhase.Raw, a => a.Length > 0 && a[0] == "--calibration-figure", (a, _) => RunCalibrationFigure(a)),
        new("--test-calibration-figure", 100, TestCommandPhase.Normalized, a => a is ["--test-calibration-figure"], (_, folder) =>
        {
            CalibrationFigureTests(Path.Combine(folder, "calibration-figure"));
            Console.WriteLine($"===== {passed} passed, {failed} failed, {skipped} skipped =====");
            return failed == 0 ? 0 : 1;
        }),
    ];

    private static int RunCalibrationFigure(string[] args)
    {
        if (args.Length != 3) throw new ArgumentException("--calibration-figure <calibration-directory-or-provenance.json> <new-output-directory>");
        string input = Path.GetFullPath(args[1]), output = Path.GetFullPath(args[2]);
        if (Directory.Exists(input)) input = Path.Combine(input, "provenance.json");
        if (Directory.Exists(output) || File.Exists(output)) throw new IOException("Choose a fresh calibration-figure output directory.");
        string hash = FileFingerprint.Sha256(input);
        var record = JsonSerializer.Deserialize<ShortWindowEvidenceCalibrationRecord>(File.ReadAllText(input),
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? throw new InvalidDataException("No calibration record.");
        ShortWindowCalibrationFigure.Validate(record);
        Directory.CreateDirectory(output);
        var files = new List<PublicationFigureFiles>();
        foreach (var (size, label) in new[] { (PublicationSize.DoubleColumn, "175mm"), (PublicationSize.SingleColumn, "85mm") })
            files.Add(PublicationFigureWriter.Write(ShortWindowCalibrationFigure.Build(record, size), Path.Combine(output, "calibration_" + label)));
        File.WriteAllText(Path.Combine(output, "source_data.csv"), ShortWindowCalibrationFigure.SourceDataCsv(record), new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(output, "caption.txt"), ShortWindowCalibrationFigure.Caption(record), new UTF8Encoding(false));
        File.Copy(input, Path.Combine(output, "calibration_record.json"));
        if (FileFingerprint.Sha256(input) != hash) throw new InvalidDataException("The source calibration record changed.");
        File.WriteAllText(Path.Combine(output, "provenance.json"), JsonSerializer.Serialize(new
        {
            Command = "--calibration-figure", Source = input, SourceSha256 = hash, SourceUnchanged = true,
            CoreAssemblySha256 = FileFingerprint.Sha256(typeof(ShortWindowCalibrationFigure).Assembly.Location),
            record.InputSha256, record.Form, record.Minimum, MeasuredScope = record.Scope,
            ProductionDefaultScope = HomologyShortWindowEvidenceDefaults.DefaultScope, Rows = record.Curve.Count,
            Figures = files.Select(f => new { f.Svg, f.Png, f.Pdf }).ToArray(),
        }, new JsonSerializerOptions { WriteIndented = true }), new UTF8Encoding(false));
        Console.WriteLine("Calibration figure: " + output);
        Console.WriteLine("Full curve rows: " + record.Curve.Count.ToString(CultureInfo.InvariantCulture) + "; recorded selection " + record.Form + " " + record.Minimum.ToString("R", CultureInfo.InvariantCulture));
        return 0;
    }

    private static ShortWindowEvidenceCalibrationRecord CalibrationFigureFixture()
    {
        var result = new ShortWindowEvidenceCalibrationRecord { Source = "Synthetic known answers", Release = "fixture",
            InputSha256 = new string('A', 64), Form = HomologyShortWindowEvidenceForm.ShortWindowIdentity, Minimum = .9,
            PeptideUnit = "one peptide per known-answer case" };
        foreach (string population in new[] { "all", "homology_needed" })
        {
            int extra = population == "all" ? 2 : 0, count = 8 + extra;
            void Add(HomologyShortWindowEvidenceForm? form, double? minimum, decimal same, decimal wrong) =>
                result.Curve.Add(new(form, minimum, count, same + extra, wrong, 0, 8 - same - wrong, population, count));
            Add(null, null, 6, 2);
            foreach (var (minimum, same, wrong) in new[] { (0d, 6m, 2m), (1d, 4m, 2m), (2d, 2m, 1m), (3d, 1m, 0m), (100d, 0m, 0m) })
                Add(HomologyShortWindowEvidenceForm.Pam30MsPerResidue, minimum, same, wrong);
            foreach (var (minimum, same, wrong) in new[] { (.8, 6m, 2m), (.9, 4m, 0m), (1d, 2m, 0m) })
                Add(HomologyShortWindowEvidenceForm.ShortWindowIdentity, minimum, same, wrong);
        }
        return result;
    }

    private static void CalibrationFigureTests(string folder)
    {
        Directory.CreateDirectory(folder); var source = CalibrationFigureFixture();
        string before = JsonSerializer.Serialize(source);
        foreach (var size in new[] { PublicationSize.SingleColumn, PublicationSize.DoubleColumn })
        {
            var figure = ShortWindowCalibrationFigure.Build(source, size);
            var xml = XDocument.Parse(figure.BuildSvg());
            Check("S3 both populations and both forms have separate recovery and error plots " + size,
                xml.Descendants().Count(e => e.Name.LocalName == "text" && e.Value == "Same-family recovery (%)") == 4
                && xml.Descendants().Count(e => e.Name.LocalName == "text" && e.Value == "Wrong among accepted (%)") == 4);
            Check("S3 the recorded identity point is marked for both metrics in both populations " + size,
                xml.Descendants().Count(e => (string?)e.Attribute("data-profile") == "selected") == 4
                && xml.Descendants().Where(e => (string?)e.Attribute("data-profile") == "selected").All(e => (string?)e.Attribute("data-minimum") == "0.9"));
            var geometry = PublicationFigureGeometry.Check(figure);
            Check("S3 both widths pass the shared geometry and measured text-contrast gate " + size,
                geometry.IsValid && geometry.TextContrasts.Count > 0 && geometry.TextContrasts.All(p => p.Ratio >= 4.5), string.Join("\n", geometry.Lines));
        }
        string csv = ShortWindowCalibrationFigure.SourceDataCsv(source);
        Check("S3 full data retains both OFF baselines and extreme sentinels", csv.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length == source.Curve.Count + 1
            && csv.Split('\n').Count(line => line.Contains(",Off,", StringComparison.Ordinal)) == 2
            && csv.Contains(",Pam30MsPerResidue,100,", StringComparison.Ordinal));
        string noAccepted = csv.Split('\n').Single(line => line.StartsWith("homology_needed,Pam30MsPerResidue,100,", StringComparison.Ordinal));
        Check("S3 no accepted denominator is unavailable while zero recovery remains zero", noAccepted.Split(',')[9] == "0" && noAccepted.Split(',')[10] == "");
        string[] selectedAll = csv.Split('\n').Single(line => line.StartsWith("all,ShortWindowIdentity,0.9,", StringComparison.Ordinal)).Split(',');
        string[] selectedNeeded = csv.Split('\n').Single(line => line.StartsWith("homology_needed,ShortWindowIdentity,0.9,", StringComparison.Ordinal)).Split(',');
        Check("S3 rates use the population denominator and accepted-credit denominator separately",
            selectedAll[9] == "60" && selectedNeeded[9] == "50" && selectedAll[10] == "0" && selectedNeeded[10] == "0");
        Check("S3 building and exporting the curve does not alter its frozen evidence", before == JsonSerializer.Serialize(source));
        string input = Path.Combine(folder, "fixture-" + Guid.NewGuid().ToString("N") + ".json");
        File.WriteAllText(input, before); string hash = FileFingerprint.Sha256(input);
        string output = Path.Combine(folder, "native-" + Guid.NewGuid().ToString("N"));
        Check("S3 native command writes both print widths, complete source data and matching provenance", RunCalibrationFigure(new[] { "--calibration-figure", input, output }) == 0
            && new[] { "calibration_85mm.svg", "calibration_85mm.png", "calibration_85mm.pdf", "calibration_175mm.svg", "calibration_175mm.png", "calibration_175mm.pdf", "caption.txt", "source_data.csv", "provenance.json" }
                .All(name => File.Exists(Path.Combine(output, name))) && FileFingerprint.Sha256(input) == hash);
        var invalid = CalibrationFigureFixture(); invalid.Curve.RemoveAll(p => p.Population == "homology_needed");
        Check("S3 refuses a missing population instead of drawing a partial calibration", Throws<ArgumentException>(() => ShortWindowCalibrationFigure.Validate(invalid)));
        var infeasible = CalibrationFigureFixture(); infeasible.Minimum = .8;
        Check("S3 refuses a selected point that violates its recorded error criterion", Throws<ArgumentException>(() => ShortWindowCalibrationFigure.Validate(infeasible)));
        Check("S3 refuses overwrite of a completed figure packet", Throws<IOException>(() => RunCalibrationFigure(new[] { "--calibration-figure", input, output })));
        Console.WriteLine("S3 fixture figures: " + output);
    }
}
