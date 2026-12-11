using FamilyQuant.Homology;
using FamilyQuant.Report;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

namespace FamilyQuant.Tests;

internal static partial class Program
{
    [TestCommandTable]
    private static IEnumerable<TestCommand> ShortWindowProjectSensitivityCommands() =>
    [
        new("--short-window-project-sensitivity", 100, TestCommandPhase.Raw, args => args.Length > 0 && args[0] == "--short-window-project-sensitivity",
            (args, _) => ShortWindowProjectSensitivityCommand(args)),
        new("--test-short-window-project-sensitivity", 100, TestCommandPhase.Normalized, args => args is ["--test-short-window-project-sensitivity"], (_, folder) =>
        {
            ShortWindowProjectSensitivityTests(Path.Combine(folder, "short-window-project-sensitivity"));
            Console.WriteLine($"===== {passed} passed, {failed} failed, {skipped} skipped =====");
            return failed == 0 ? 0 : 1;
        }),
    ];

    private static ShortWindowCalibrationResult ReadSensitivityPanel(string path)
    {
        if (Directory.Exists(path)) path = Path.Combine(path, "calibration.json");
        var result = JsonSerializer.Deserialize<ShortWindowCalibrationResult>(File.ReadAllText(path), ShortWindowCalibration.JsonOptions)
            ?? throw new InvalidDataException("The public sensitivity study is empty.");
        if (!result.IdentitySensitivity) throw new InvalidDataException("Supply an identity sensitivity packet, not a sparse calibration figure record.");
        if (result.MinimumHomologyLength == null)
        {
            string inputPath = Path.Combine(Path.GetDirectoryName(path)!, "input.json");
            var input = JsonSerializer.Deserialize<ShortWindowCalibrationInput>(File.ReadAllText(inputPath), ShortWindowCalibration.JsonOptions)
                ?? throw new InvalidDataException("The recorded public input is empty.");
            string hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(input, ShortWindowCalibration.JsonOptions)));
            if (hash != result.InputSha256) throw new InvalidDataException("The recorded public input disagrees with the sensitivity study.");
            result.MinimumHomologyLength = input.MinimumHomologyLength;
        }
        return result;
    }

    private static int ShortWindowProjectSensitivityCommand(string[] args)
    {
        if (args.Length < 5
            || !int.TryParse(args[2], NumberStyles.None, CultureInfo.InvariantCulture, out int taxon) || taxon <= 0)
            throw new ArgumentException("--short-window-project-sensitivity <computed.fqproj> <sample-taxon-id> <public-sensitivity-directory> <fresh-outdir> [--no-fetch] [--series both|stored_gate|lowered_gate]");
        bool noFetch = false; string series = "both"; bool selected = false;
        for (int i = 5; i < args.Length; i++)
        {
            if (args[i] == "--no-fetch" && !noFetch) noFetch = true;
            else if (args[i] == "--series" && !selected && ++i < args.Length) { series = args[i]; selected = true; }
            else throw new ArgumentException("Supply one optional --no-fetch and one --series selection.");
        }
        if (series is not ("both" or "stored_gate" or "lowered_gate")) throw new ArgumentException("Series must be both, stored_gate or lowered_gate.");
        string projectPath = Path.GetFullPath(args[1]), panelPath = Path.GetFullPath(args[3]), output = Path.GetFullPath(args[4]);
        if (Directory.Exists(output) || File.Exists(output)) throw new IOException("Choose a fresh project-sensitivity output directory.");
        if (Directory.Exists(panelPath)) panelPath = Path.Combine(panelPath, "calibration.json");
        string sourceHash = FileFingerprint.Sha256(projectPath), panelHash = FileFingerprint.Sha256(panelPath);
        var panel = ReadSensitivityPanel(panelPath);
        Directory.CreateDirectory(output);
        string copy = Path.Combine(output, "input_copy.fqproj");
        File.Copy(projectPath, copy);
        var (project, rows, manifest) = ProjectStore.ReadFqproj(copy);
        var needed = WithholdingLadder.RequiredTaxa(project, taxon);
        TaxonLineageCache? lineages = manifest.TaxonLineages is { } saved && saved.Covers(needed) ? saved : null;
        string? unavailable = null;
        if (lineages == null && noFetch) unavailable = "Fetching was not requested (--no-fetch); no complete stored lineage cache is available.";
        else if (lineages == null)
        {
            try { lineages = WithholdingLadder.FetchLineagesAsync(needed, withholdingLadderHandler).GetAwaiter().GetResult(); }
            catch (Exception error) when (error is HttpRequestException or IOException or TaskCanceledException or JsonException)
            { unavailable = error.Message; }
        }
        if (lineages != null) File.WriteAllText(Path.Combine(output, "study_lineages.json"), JsonSerializer.Serialize(lineages, ShortWindowCalibration.JsonOptions));
        var plan = WithholdingLadder.Plan(project, taxon, lineages, unavailable);
        var result = ShortWindowProjectSensitivity.Run(project, rows, manifest, plan, panel, Console.WriteLine, (cut, ladder) =>
        {
            string folder = Path.Combine(output, "cuts", cut.DirectoryKey); Directory.CreateDirectory(folder);
            foreach (var table in WithholdingLadder.Tables(ladder).Where(t => LadderSummary.SourceFiles.Contains(t.FileName, StringComparer.Ordinal)))
                File.WriteAllText(Path.Combine(folder, table.FileName), table.Csv(), new UTF8Encoding(false));
            File.WriteAllText(Path.Combine(folder, "ladder_summary.csv"), LadderSummary.Csv(LadderSummary.Build(ladder)), new UTF8Encoding(false));
            File.WriteAllText(Path.Combine(folder, "options.json"), JsonSerializer.Serialize(ladder.AppliedOptions, ShortWindowCalibration.JsonOptions));
        }, seriesSelection: series);
        result.SourceProjectSha256 = sourceHash;
        if (FileFingerprint.Sha256(projectPath) != sourceHash || FileFingerprint.Sha256(copy) != sourceHash || FileFingerprint.Sha256(panelPath) != panelHash)
            throw new IOException("Sensitivity changed a source file or its byte-identical project copy.");
        File.WriteAllText(Path.Combine(output, "project_sensitivity.json"), JsonSerializer.Serialize(result, ShortWindowCalibration.JsonOptions));
        WriteProjectSensitivityTables(result, output);
        File.WriteAllText(Path.Combine(output, "method.txt"), result.Method + "\n" + string.Join("\n", result.Notices));
        File.WriteAllText(Path.Combine(output, "provenance.json"), JsonSerializer.Serialize(new
        {
            Command = "--short-window-project-sensitivity", Source = projectPath, SourceSha256 = sourceHash, InputCopySha256 = FileFingerprint.Sha256(copy), SourceUnchanged = true,
            PublicStudy = panelPath, PublicStudySha256 = panelHash, PublicInputSha256 = panel.InputSha256,
            CoreAssemblySha256 = FileFingerprint.Sha256(typeof(ShortWindowProjectSensitivity).Assembly.Location),
            FrozenMinimum = HomologyShortWindowEvidenceDefaults.Minimum, result.AppliedScope, result.FrozenRowReproducesStored, result.SeriesSelection,
        }, ShortWindowCalibration.JsonOptions));
        Console.WriteLine("Project sensitivity: " + output + "; " + result.Points.Count + " parameter sets. Input and copy byte-identical.");
        foreach (string notice in result.Notices) Console.WriteLine(notice);
        return 0;
    }

    private static void WriteProjectSensitivityTables(ShortWindowProjectSensitivityResult result, string output)
    {
        string N(double? value) => value?.ToString("R", CultureInfo.InvariantCulture) ?? "NA";
        string[] Cut(ShortWindowProjectPoint point) => new[] { point.Cut.Series, point.Cut.Control, point.Cut.Minimum?.ToString("R", CultureInfo.InvariantCulture) ?? "", N(point.Cut.GeneralIdentityGate) };
        void Write(string name, string[] header, IEnumerable<IReadOnlyList<string>> rows) => File.WriteAllText(Path.Combine(output, name),
            new WithholdingLadder.ExportTable(name, "Identity sensitivity", header, rows.ToArray()).Csv(), new UTF8Encoding(false));
        Write("project_curve.csv", new[] { "series", "control", "cut", "general_identity_gate", "genus_recovery_percent", "genus_wrong_family_percent", "genus_runs",
            "largest_family_change_pp", "largest_family_key", "largest_measured_family_change_pp", "genus_status" },
            result.Points.Select(p => (IReadOnlyList<string>)Cut(p).Concat(new[] { N(p.GenusRecoveryPercent), N(p.GenusWrongPercent), p.GenusRuns.ToString(CultureInfo.InvariantCulture),
                N(p.LargestFamilyChangePoints), p.LargestFamilyKey, N(p.LargestMeasuredFamilyChangePoints), p.GenusStatus }).ToArray()));
        Write("family_mean_sensitivity.csv", new[] { "series", "control", "cut", "general_identity_gate", "family_key", "label", "study_family_id", "source_user_ids", "kind",
            "stored_assigned_mean_percent", "assigned_mean_percent", "assigned_sample_sd_percent", "change_pp", "stored_measured_mean_percent", "measured_mean_percent", "measured_change_pp", "available_runs" },
            result.Points.SelectMany(p => p.Families.Select(f => (IReadOnlyList<string>)Cut(p).Concat(new[] { f.Key, f.Label, f.FamilyId.ToString(CultureInfo.InvariantCulture), string.Join(";", f.SourceUserIds), f.Kind,
                N(100 * f.StoredMean), N(100 * f.Mean), N(100 * f.SampleSd), N(f.ChangePoints), N(100 * f.StoredMeasuredMean), N(100 * f.MeasuredMean), N(f.MeasuredChangePoints), f.AvailableRuns.ToString(CultureInfo.InvariantCulture) }).ToArray())));
        Write("family_run_sensitivity.csv", new[] { "series", "control", "cut", "general_identity_gate", "family_key", "run", "signal", "assigned_percent", "stored_assigned_percent", "measured_percent", "stored_measured_percent" },
            result.Points.SelectMany(p => p.Families.SelectMany(f => f.Runs.Select(r => (IReadOnlyList<string>)Cut(p).Concat(new[] { f.Key, r.Run, N(r.Signal),
                N(100 * r.AssignedFraction), N(100 * r.StoredAssignedFraction), N(100 * r.MeasuredFraction), N(100 * r.StoredMeasuredFraction) }).ToArray()))));
    }
}
