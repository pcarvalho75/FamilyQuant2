using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace FamilyQuant.Tests;

internal static partial class Program
{
    [TestCommandTable]
    private static IEnumerable<TestCommand> FamilySensitivityCommandTable() =>
    [
        new("--family-sensitivity", 10, TestCommandPhase.Raw,
            args => args.Length > 0 && args[0] == "--family-sensitivity", (args, _) => FamilySensitivityCommand(args)),
        new("--test-family-sensitivity-command", 10, TestCommandPhase.Raw,
            args => args.Contains("--test-family-sensitivity-command", StringComparer.Ordinal), (_, _) =>
            {
                FamilySensitivityCommandTests(Path.Combine(Path.GetTempPath(), "FamilyQuant.Tests", "family-sensitivity-command"));
                Console.WriteLine($"===== {passed} passed, {failed} failed, {skipped} skipped =====");
                return failed == 0 ? 0 : 1;
            }),
    ];

    /// <summary>S6 (desk M25): --family-sensitivity project.fqproj fresh-outdir [--compare computed.fqproj]. The Results screen's
    /// own sensitivity table, calculated in the real window off screen (ScreenHarness.FamilySensitivity).</summary>
    private static int FamilySensitivityCommand(string[] args)
    {
        if (args.Length is not (3 or 5) || args.Length == 5 && args[3] != "--compare")
        { Console.WriteLine("Use --family-sensitivity <computed.fqproj> <fresh-outdir> [--compare <computed.fqproj>]."); return 1; }
        try { return ScreenHarness.FamilySensitivity(args[1], args[2], args.Length == 5 ? args[4] : null); }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or InvalidDataException or UnauthorizedAccessException)
        { Console.WriteLine("Refused: " + ex.Message); return 1; }
    }

    /// <summary>S6 known answers: the Results screen's own Calculate stores the sensitivity study in a saved copy, the CSV is
    /// the table's own CSV of that study, a second run repeats it byte for byte, a saved comparison project becomes the
    /// second variant, the inputs stay unchanged, and an output that is not fresh or a project without quantitation is refused.</summary>
    private static void FamilySensitivityCommandTests(string output)
    {
        Section("S6 --family-sensitivity: the Results screen's sensitivity table on a saved project");
        if (Directory.Exists(output)) Directory.Delete(output, recursive: true);
        Directory.CreateDirectory(output);
        var file = new FamilyClusterFile { MyExtendedFastaItems = new()
        {
            new() { SequenceIdentifier = "sp|P00001|ONE", Sequence = "ACDEFGHIKLMNPQRSTV", UserID = 1, UserAnnotation = "Family, one" },
            new() { SequenceIdentifier = "sp|P00002|TWO", Sequence = "LMNPQRSTVWWWWWWW", UserID = 2, UserAnnotation = "Family two" },
        }};
        var rows = new[] { Row("ACDEFGHIK", DeNovo.NativeQuantFractions.SideIdentified, 10), Row("LMNPQRSTV", DeNovo.NativeQuantFractions.SideIdentified, 20),
            Row("WWWWWWW", DeNovo.NativeQuantFractions.SideDeNovo, 5) };
        string project = Path.Combine(output, "computed.fqproj"), comparison = Path.Combine(output, "computed-comparison.fqproj");
        // Projects quantified by the current method, so Results offers its sensitivity action.
        QuantManifest Computed(double cutoff)
        {
            var manifest = Source(cutoff);
            manifest.DerivedMethod = DeNovo.NativeQuantFractions.Method;
            manifest.FormatVersion = ProjectStore.CurrentFormatVersion;
            return manifest;
        }
        ProjectStore.WriteFqproj(project, file, rows, Computed(80));
        ProjectStore.WriteFqproj(comparison, file, rows.Take(2), Computed(90));
        string empty = Path.Combine(output, "not-quantified.fqproj");
        ProjectStore.WriteFqproj(empty, file, Array.Empty<QuantRow>(), new QuantManifest());
        string before = TestFileHash.Upper(project), comparisonBefore = TestFileHash.Upper(comparison);
        int Run(params string[] args) => TestCommandRegistry.TryRun(args, TestCommandPhase.Raw, output, out int exit) ? exit : -1;
        FamilySensitivityResult? Study(string folder) => File.Exists(Path.Combine(folder, "sensitivity.fqproj"))
            ? ProjectStore.ReadFqproj(Path.Combine(folder, "sensitivity.fqproj")).manifest.FamilySensitivity : null;
        string first = Path.Combine(output, "first"), second = Path.Combine(output, "second"), compared = Path.Combine(output, "compared");

        Check("S6 the command stores the Results screen's sensitivity table in a saved copy", Run("--family-sensitivity", project, first) == 0);
        FamilySensitivityResult? stored = Study(first);
        Check("S6 the copy holds the current variant with every shared-peptide policy", stored?.Variants.Count == 1
            && stored.Variants[0].Policies.Select(p => p.Policy).Order().SequenceEqual(Enum.GetValues<SharedPeptidePolicy>().Order()));
        Check("S6 family_sensitivity.csv is the table's own CSV of the stored study", stored != null && File.Exists(Path.Combine(first, "family_sensitivity.csv"))
            && File.ReadAllText(Path.Combine(first, "family_sensitivity.csv")) == FamilySensitivityTable.BuildCsv(stored));
        Check("S6 the table holds both families' shares", stored != null && FamilySensitivityTable.Rows(stored).Select(r => r.FamilyUserId).Distinct().Order().SequenceEqual(new[] { 1, 2 }));
        Check("S6 the input project is unchanged", TestFileHash.Upper(project) == before);
        Check("S6 a second run writes the same table byte for byte", Run("--family-sensitivity", project, second) == 0
            && File.Exists(Path.Combine(second, "family_sensitivity.csv"))
            && File.ReadAllBytes(Path.Combine(second, "family_sensitivity.csv")).SequenceEqual(File.ReadAllBytes(Path.Combine(first, "family_sensitivity.csv"))));
        Check("S6 --compare adds the saved comparison project as the second variant", Run("--family-sensitivity", project, compared, "--compare", comparison) == 0
            && Study(compared)?.Variants.Count == 2 && FamilySensitivityTable.Rows(Study(compared)!).All(r => r.FirstShare.HasValue && r.SecondShare.HasValue));
        Check("S6 the comparison project is unchanged", TestFileHash.Upper(comparison) == comparisonBefore);
        Check("S6 an output directory that is not fresh is refused", Run("--family-sensitivity", project, first) == 1);
        Check("S6 a project without quantitation is refused", Run("--family-sensitivity", empty, Path.Combine(output, "empty")) == 1
            && !File.Exists(Path.Combine(output, "empty", "sensitivity.fqproj")));
        Check("S6 a wrong argument list is refused", Run("--family-sensitivity", project) == 1);
    }
}
