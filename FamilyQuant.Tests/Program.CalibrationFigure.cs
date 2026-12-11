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
            MinimumDisplayedAcceptedWeight = ShortWindowCalibrationFigure.MinimumDisplayedAcceptedWeight, ErrorAxesShared = true,
            MaximumDisplayedWrongPercent = ShortWindowCalibrationFigure.MaximumDisplayedWrongPercent,
            Figures = files.Select(f => new { f.Svg, f.Png, f.Pdf, f.Caption, f.SourceStudy }).ToArray(),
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
                result.Curve.Add(new(form, minimum, count * 10, (same + extra) * 10, wrong * 10, 0, (8 - same - wrong) * 10, population, count * 10));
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
            Check("PF2-S3 both widths use a compact two-by-two layout " + size, figure.HeightMm <= 180);
            var errorAxes = xml.Descendants().Where(e => (string?)e.Attribute("data-rate-kind") == "accepted wrong").ToArray();
            Check("PF2-S3 all four error plots state the same y range " + size, errorAxes.Length == 4
                && errorAxes.Select(e => (string?)e.Attribute("data-y-ceiling")).Distinct().Count() == 1);
            Check("PF3-S3 wrong axes focus on0to10 and accepted display weight is20 " + size, errorAxes.Length == 4
                && errorAxes.All(e => (string?)e.Attribute("data-y-ceiling") == "10") && ShortWindowCalibrationFigure.MinimumDisplayedAcceptedWeight == 20);
            Check("PF3-S3 curves use ink and the dedicated leak token " + size,
                xml.Descendants().Any(e => (string?)e.Attribute("data-label") == "recovery" && (string?)e.Attribute("stroke") == FamilyColours.PublicationInk)
                && xml.Descendants().Any(e => (string?)e.Attribute("data-label") == "accepted wrong" && (string?)e.Attribute("stroke") == FamilyColours.PublicationLeakAccent));
            Check("PF3-S3 C and D identify the selection basis " + size,
                xml.Descendants().Count(e => e.Name.LocalName == "text" && e.Value == "Homology needed: selection basis") == 2);
            Check("PF3-S3 PAM100 is labelled as exact-only rather than Off " + size, xml.Descendants().Any(e => e.Name.LocalName == "text"
                && e.Value == "exact-only" && (string?)e.Attribute("data-value") == "100"));
            var wrongMarks = xml.Descendants().Where(e => (string?)e.Attribute("data-label") == "accepted wrong").ToArray();
            Check("PF3-S3 above-range rates retain true values and all wrong segments stay inside their axes " + size,
                wrongMarks.Any(e => (string?)e.Attribute("data-profile") == "above-range"
                    && double.Parse((string)e.Attribute("data-value")!, CultureInfo.InvariantCulture) > 10)
                && wrongMarks.Where(e => e.Name.LocalName == "line").All(e =>
                {
                    double plotTop = (string?)e.Attribute("data-family") == "calibration:all" ? 110 : size == PublicationSize.SingleColumn ? 306 : 300;
                    return new[] { "y1", "y2" }.All(attribute => double.Parse((string)e.Attribute(attribute)!, CultureInfo.InvariantCulture) >= plotTop - 1e-9
                        && double.Parse((string)e.Attribute(attribute)!, CultureInfo.InvariantCulture) <= plotTop + 44 + 1e-9);
                }));
            Check("PF2-S3 x axes name both quantities " + size, xml.Descendants().Any(e => e.Value == "Identity fraction")
                && xml.Descendants().Any(e => e.Value.Contains("PAM30MS score per", StringComparison.Ordinal)));
            Check("PF2-S3 x ticks use explicit round numeric values " + size,
                xml.Descendants().Count(e => (string?)e.Attribute("data-axis") == "x") >= 12
                && xml.Descendants().Where(e => (string?)e.Attribute("data-axis") == "x").All(e =>
                {
                    double value = double.Parse((string)e.Attribute("data-value")!, CultureInfo.InvariantCulture);
                    double multiple = (string?)e.Attribute("data-axis-form") == "Pam30MsPerResidue" ? value : 20 * value;
                    return Math.Abs(multiple - Math.Round(multiple)) < 1e-9;
                }));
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
        var sparse = CalibrationFigureFixture();
        sparse.Curve.Add(new(HomologyShortWindowEvidenceForm.Pam30MsPerResidue, 2.5, 80, .1m, .9m, 0, 79, "homology_needed", 80));
        sparse.Curve.Add(new(HomologyShortWindowEvidenceForm.Pam30MsPerResidue, 2.75, 80, 20, 0, 0, 60, "homology_needed", 80));
        string sparseBefore = JsonSerializer.Serialize(sparse);
        var sparseSvg = XDocument.Parse(ShortWindowCalibrationFigure.Build(sparse, PublicationSize.SingleColumn).BuildSvg());
        Check("PF2-S3 low accepted weight hides only the error point and retains recovery/source counts",
            !sparseSvg.Descendants().Any(e => (string?)e.Attribute("data-label") == "accepted wrong" && (string?)e.Attribute("data-minimum") == "2.5")
            && sparseSvg.Descendants().Any(e => (string?)e.Attribute("data-label") == "recovery" && (string?)e.Attribute("data-minimum") == "2.5")
            && ShortWindowCalibrationFigure.SourceDataCsv(sparse).Split('\n').Single(line => line.StartsWith("homology_needed,Pam30MsPerResidue,2.5,", StringComparison.Ordinal))
                .TrimEnd('\r').EndsWith(",1.0,false", StringComparison.Ordinal)
            && ShortWindowCalibrationFigure.SourceDataCsv(sparse).Split('\n').Single(line => line.StartsWith("homology_needed,Pam30MsPerResidue,2.5,", StringComparison.Ordinal)).Split(',')[10] == "90"
            && sparseBefore == JsonSerializer.Serialize(sparse));
        Check("PF2-S3 the accepted-weight display floor is inclusive", sparseSvg.Descendants().Any(e => (string?)e.Attribute("data-label") == "accepted wrong"
            && (string?)e.Attribute("data-minimum") == "2.75" && (string?)e.Attribute("data-accepted-weight") == "20"));
        string input = Path.Combine(folder, "fixture-" + Guid.NewGuid().ToString("N") + ".json");
        File.WriteAllText(input, before); string hash = FileFingerprint.Sha256(input);
        string output = Path.Combine(folder, "native-" + Guid.NewGuid().ToString("N"));
        Check("S3 native command writes both print widths, complete source data and matching provenance", RunCalibrationFigure(new[] { "--calibration-figure", input, output }) == 0
            && new[] { "calibration_85mm.svg", "calibration_85mm.png", "calibration_85mm.pdf", "calibration_175mm.svg", "calibration_175mm.png", "calibration_175mm.pdf", "caption.txt", "source_data.csv", "provenance.json" }
                .All(name => File.Exists(Path.Combine(output, name))) && FileFingerprint.Sha256(input) == hash);
        Check("PF2-S3 every width has a complete caption no longer than 1200 characters", new[] { "85mm", "175mm" }.All(width =>
            File.Exists(Path.Combine(output, "calibration_" + width + ".caption.txt"))
            && File.ReadAllText(Path.Combine(output, "calibration_" + width + ".caption.txt")) is { Length: >= 200 and <= 1200 } caption
            && caption.Contains("Recovery is", StringComparison.Ordinal) && caption.Contains(width[..^2] + " mm", StringComparison.Ordinal)));
        Check("PF3-S3b both exported captions distinguish measured calibration from frozen rule application", new[] { "85mm", "175mm" }.All(width =>
            File.ReadAllText(Path.Combine(output, "calibration_" + width + ".caption.txt")).Contains(
                "Calibration measured on all routes; the frozen rule is applied to identified peptides only.", StringComparison.Ordinal)));
        var identifiedCalibration = source.Clone(); identifiedCalibration.Scope = HomologyShortWindowEvidenceScope.IdentifiedOnly;
        string identifiedBefore = JsonSerializer.Serialize(identifiedCalibration);
        Check("PF3-S3b measured scope wording follows the record without changing its evidence", ShortWindowCalibrationFigure.Caption(identifiedCalibration).Contains(
                "Calibration measured on identified peptides only; the frozen rule is applied to identified peptides only.", StringComparison.Ordinal)
            && identifiedBefore == JsonSerializer.Serialize(identifiedCalibration));
        var invalid = CalibrationFigureFixture(); invalid.Curve.RemoveAll(p => p.Population == "homology_needed");
        Check("S3 refuses a missing population instead of drawing a partial calibration", Throws<ArgumentException>(() => ShortWindowCalibrationFigure.Validate(invalid)));
        var infeasible = CalibrationFigureFixture(); infeasible.Minimum = .8;
        Check("S3 refuses a selected point that violates its recorded error criterion", Throws<ArgumentException>(() => ShortWindowCalibrationFigure.Validate(infeasible)));
        Check("S3 refuses overwrite of a completed figure packet", Throws<IOException>(() => RunCalibrationFigure(new[] { "--calibration-figure", input, output })));
        Console.WriteLine("S3 fixture figures: " + output);
    }
}
