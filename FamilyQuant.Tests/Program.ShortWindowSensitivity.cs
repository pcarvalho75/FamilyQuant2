using FamilyQuant.Homology;
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Globalization;
using System.Linq;
using System.Text.Json;

namespace FamilyQuant.Tests;

internal static partial class Program
{
    private static string SensitivityReferenceAgreement(ShortWindowCalibrationResult result, string path)
    {
        var reference = JsonSerializer.Deserialize<ShortWindowEvidenceCalibrationRecord>(File.ReadAllText(path), ShortWindowCalibration.JsonOptions)
            ?? throw new InvalidDataException("The reference calibration record is empty.");
        if (!string.Equals(reference.InputSha256, result.InputSha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("The reference record describes a different canonical calibration input.");
        var lines = new List<string> { "population,minimum,peptides,genus_pairs,same_family_weight,other_family_weight,shared_weight,unattributed_weight,exact_reference_agreement" };
        foreach (string population in new[] { "all", "homology_needed" })
            foreach (double cut in new[] { .86, .88, .89 })
            {
                var expected = reference.Curve.Single(p => p.Population == population && p.Form == HomologyShortWindowEvidenceForm.ShortWindowIdentity && p.Minimum == cut);
                var actual = result.Curve.Single(p => p.Series == "stored_gate" && p.Population == population && p.Rule?.Form == HomologyShortWindowEvidenceForm.ShortWindowIdentity && p.Rule.Minimum == cut);
                if ((expected.Peptides, expected.GenusPairs, expected.SameFamily, expected.OtherFamily, expected.Shared, expected.Unattributed)
                    != (actual.Peptides, actual.GenusPairs, actual.SameFamily, actual.OtherFamily, actual.Shared, actual.Unattributed))
                    throw new InvalidDataException("Sensitivity disagrees with the frozen calibration at " + population + "/" + cut.ToString("R", CultureInfo.InvariantCulture));
                lines.Add(string.Join(",", population, cut.ToString("R", CultureInfo.InvariantCulture), actual.Peptides, actual.GenusPairs,
                    actual.SameFamily.ToString("G29", CultureInfo.InvariantCulture), actual.OtherFamily.ToString("G29", CultureInfo.InvariantCulture),
                    actual.Shared.ToString("G29", CultureInfo.InvariantCulture), actual.Unattributed.ToString("G29", CultureInfo.InvariantCulture), "true"));
            }
        return string.Join("\n", lines) + "\n";
    }
    [TestCommandTable]
    private static IEnumerable<TestCommand> ShortWindowSensitivityCommands() =>
    [new("--test-short-window-sensitivity", 100, TestCommandPhase.Normalized,
        args => args is ["--test-short-window-sensitivity"], (_, _) =>
        {
            ShortWindowSensitivityTests();
            Console.WriteLine($"===== {passed} passed, {failed} failed, {skipped} skipped =====");
            return failed == 0 ? 0 : 1;
        })];

    private static ShortWindowCalibrationInput SensitivityInput()
    {
        var input = SwInput();
        input.Proteins[0].Sequence = "ACDEFGHWKPPPPPYHGSDWMKFT";
        input.Proteins.Single(p => p.Id == "wrong").Sequence = "ACDEFGHFK";
        input.Peptides[0].Sequence = "ACDEFGHWK";
        return input;
    }

    private static void ShortWindowSensitivityTests()
    {
        var input = SensitivityInput();
        string before = JsonSerializer.Serialize(input, ShortWindowCalibration.JsonOptions);
        var result = ShortWindowCalibration.RunSensitivity(input);
        double[] references = { .5, .55, .6, .65, .7, .75, .8, .81, .85, .86, .88, .89, .9, .91, .95, 1 };
        Check("SB1 both populations retain every reference floor and OFF/exact-only controls", result.IdentitySensitivity
            && new[] { "all", "homology_needed" }.All(pop => references.All(cut => result.Curve.Any(p => p.Population == pop
                && p.Rule?.Form == HomologyShortWindowEvidenceForm.ShortWindowIdentity && p.Rule.Minimum == cut))
                && result.Curve.Any(p => p.Population == pop && p.Rule == null)
                && result.Curve.Any(p => p.Population == pop && p.Rule?.Form == HomologyShortWindowEvidenceForm.Pam30MsPerResidue && p.Rule.Minimum == 100)));
        Check("SB1 observed eight-of-nine identity supplies a data-derived cut", result.ObservedWindows.Any(p => p.Length == 9 && p.Identities == 8
                && p.Identity == 8d / 9 && p.DistinctPeptides > 0 && p.CandidateWindows > 0)
            && result.Curve.Any(p => p.Rule?.Form == HomologyShortWindowEvidenceForm.ShortWindowIdentity && p.Rule.Minimum == 8d / 9));
        var loose = result.Curve.FirstOrDefault(p => p.Population == "homology_needed" && p.Rule?.Form == HomologyShortWindowEvidenceForm.ShortWindowIdentity && p.Rule.Minimum == .88);
        var frozen = result.Curve.FirstOrDefault(p => p.Population == "homology_needed" && p.Rule?.Form == HomologyShortWindowEvidenceForm.ShortWindowIdentity && p.Rule.Minimum == .89);
        Check("SB1 an eight-of-nine wrong window passes0.88 and fails0.89", loose?.OtherFamily == 1 && frozen?.OtherFamily == 0
            && loose.Peptides == 2 && frozen.Peptides == 2 && result.Curve.All(p => p.SameFamily + p.OtherFamily + p.Shared + p.Unattributed == p.Peptides));
        Check("SB1 sensitivity leaves the input grid and frozen global rule unchanged", before == JsonSerializer.Serialize(input, ShortWindowCalibration.JsonOptions)
            && HomologyShortWindowEvidenceDefaults.Minimum == .89);
        Check("SB1 expanded study distinguishes the fixed gate from the lowered-gate parameter", references.All(cut => new[] { "stored_gate", "lowered_gate" }.All(series =>
            result.Curve.Any(p => p.Series == series && p.Rule?.Form == HomologyShortWindowEvidenceForm.ShortWindowIdentity && p.Rule.Minimum == cut
                && p.GeneralIdentityGate == (series == "stored_gate" ? input.MinIdentity : Math.Min(input.MinIdentity, cut))))));
        var permissive = SensitivityInput(); permissive.Proteins.Single(p => p.Id == "wrong").Sequence = "ACDTFAAWK";
        var permissiveCurve = ShortWindowCalibration.RunSensitivity(permissive).Curve;
        var fixedLow = permissiveCurve.FirstOrDefault(p => p.Population == "homology_needed" && p.Series == "stored_gate" && p.Rule?.Minimum == .6);
        var loweredLow = permissiveCurve.FirstOrDefault(p => p.Population == "homology_needed" && p.Series == "lowered_gate" && p.Rule?.Minimum == .6);
        Check("SB1 only lowering the general gate admits an otherwise excluded weak target", fixedLow?.OtherFamily == 0 && loweredLow?.OtherFamily == 1);
        string folder = Path.Combine(Path.GetTempPath(), "FamilyQuant.Tests", "short-window-sensitivity-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        string source = Path.Combine(folder, "input.json.gz"), output = Path.Combine(folder, "curve");
        using (var zip = new GZipStream(File.Create(source), CompressionMode.Compress)) JsonSerializer.Serialize(zip, input, ShortWindowCalibration.JsonOptions);
        string hash = FileFingerprint.Sha256(source);
        int exit = ShortWindowCalibrationCommand(source, output, true);
        Check("SB1 offline gzip command exports the complete sensitivity curve and observed windows", exit == 0
            && File.Exists(Path.Combine(output, "identity_windows.csv")) && FileFingerprint.Sha256(source) == hash
            && File.ReadAllLines(Path.Combine(output, "curve.csv")).Length == result.Curve.Count + 1);
        Check("SB1 output explains the discrete eight-of-nine boundary", File.ReadAllText(Path.Combine(output, "method.txt")).Contains("8/9", StringComparison.Ordinal)
            && File.ReadAllText(Path.Combine(output, "method.txt")).Contains("0.88", StringComparison.Ordinal)
            && File.ReadAllText(Path.Combine(output, "method.txt")).Contains("0.89", StringComparison.Ordinal));
        var reference = new ShortWindowEvidenceCalibrationRecord { InputSha256 = result.InputSha256,
            Form = HomologyShortWindowEvidenceForm.ShortWindowIdentity, Minimum = HomologyShortWindowEvidenceDefaults.Minimum,
            Curve = result.Curve.Where(p => p.Series == "stored_gate").Select(p => new ShortWindowEvidenceCurveRecord(p.Rule?.Form, p.Rule?.Minimum,
                p.Peptides, p.SameFamily, p.OtherFamily, p.Shared, p.Unattributed, p.Population, p.GenusPairs)).ToList() };
        string referencePath = Path.Combine(folder, "reference.json");
        File.WriteAllText(referencePath, JsonSerializer.Serialize(reference, ShortWindowCalibration.JsonOptions));
        Check("SB1 reference agreement verifies every population at0.86/0.88/0.89 exactly", SensitivityReferenceAgreement(result, referencePath)
            .Split('\n', StringSplitOptions.RemoveEmptyEntries).Length == 7);
        reference.InputSha256 = new string('0', 64);
        File.WriteAllText(referencePath, JsonSerializer.Serialize(reference, ShortWindowCalibration.JsonOptions));
        Check("SB1 reference parity refuses a different source input", Throws<InvalidDataException>(() => SensitivityReferenceAgreement(result, referencePath)));
        Check("SB1 sensitivity command refuses overwriting a completed packet", Throws<IOException>(() => ShortWindowCalibrationCommand(source, output, true)));
    }
}
