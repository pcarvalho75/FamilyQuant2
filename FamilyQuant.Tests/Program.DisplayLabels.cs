using FamilyQuant.Evidence;
using FamilyQuant.Panels;
using FamilyQuant.Panels.Import;
using FamilyQuant.Report;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace FamilyQuant.Tests;

internal static partial class Program
{
    [TestCommandTable]
    private static IEnumerable<TestCommand> DisplayLabelCommands() =>
    [
        new("--set-display-labels", 10, TestCommandPhase.Raw,
            args => args.Length > 0 && args[0] == "--set-display-labels", (args, _) => SetDisplayLabelsCommand(args)),
        new("--test-display-labels", 10, TestCommandPhase.Raw,
            args => args.Contains("--test-display-labels", StringComparer.Ordinal), (_, _) =>
            {
                DisplayLabelTests(Path.Combine(Path.GetTempPath(), "FamilyQuant.Tests", "display-labels"));
                Console.WriteLine($"===== {passed} passed, {failed} failed, {skipped} skipped =====");
                return failed == 0 ? 0 : 1;
            }),
    ];

    /// <summary>ENL: on a copy, writes approved labels into the list rows' other-language text and selects that text for
    /// reports (D125). Writes labelled.fqproj (the input's bytes when nothing changes), display_labels.csv and a summary.
    /// The inputs are only read.</summary>
    private static int SetDisplayLabelsCommand(string[] args)
    {
        if (args.Length != 4) { Console.WriteLine("Use --set-display-labels <project.fqproj> <labels.csv> <fresh-outdir>."); return 1; }
        string input = Path.GetFullPath(args[1]), labels = Path.GetFullPath(args[2]), output = Path.GetFullPath(args[3]);
        if (File.Exists(output) || Directory.Exists(output) && Directory.EnumerateFileSystemEntries(output).Any())
        { Console.WriteLine("Use a fresh, empty output directory."); return 1; }
        string inputHash = FileFingerprint.Sha256(input), labelsHash = FileFingerprint.Sha256(labels);
        var (file, rows, manifest) = ProjectStore.ReadFqproj(input);
        var before = PanelAssignmentEvidenceStore.GetCurrentFamilyMap(file);
        string membership = FamilyStudyMembership.Fingerprint(file);
        PanelDisplayLabels.Result result;
        try { result = PanelDisplayLabels.Apply(file, PanelDisplayLabels.Read(File.ReadAllText(labels, Encoding.UTF8))); }
        catch (Exception ex) when (ex is InvalidDataException or InvalidOperationException) { Console.WriteLine("Refused: " + ex.Message); return 1; }
        Directory.CreateDirectory(output);
        string labelled = Path.Combine(output, "labelled.fqproj");
        if (result.Changed) ProjectStore.WriteFqproj(labelled, file, rows, manifest);
        else File.Copy(input, labelled);
        var reopened = ProjectStore.ReadFqproj(labelled).fcf;
        var after = PanelAssignmentEvidenceStore.GetCurrentFamilyMap(reopened);
        var panel = reopened.FamilyPanel!;
        if (reopened.ReportFamilyNames != ReportFamilyNameChoice.OtherLanguageName
            || result.Rows.Any(c => PanelImportFields.OtherNameText(panel, panel.Families.Single(f => f.Key == c.Row)) != c.OtherAfter)
            || after.IsCurrent != before.IsCurrent || after.ConflictingUserIds.Count != before.ConflictingUserIds.Count
            || FamilyStudyMembership.Fingerprint(reopened) != membership)
            throw new InvalidDataException("The labelled project does not reopen with the labels, or its facts or membership changed.");
        File.WriteAllText(Path.Combine(output, "display_labels.csv"), PanelDisplayLabels.Csv(result), new UTF8Encoding(false));
        static string N(int value) => value.ToString(CultureInfo.InvariantCulture);
        var text = new StringBuilder("Display labels (ENL), display text only\r\n");
        text.Append("Project: ").Append(input).Append("\r\nProject SHA-256: ").Append(inputHash).Append("\r\n");
        text.Append("Labels: ").Append(labels).Append("\r\nLabels SHA-256: ").Append(labelsHash).Append("\r\n");
        text.Append("Other-language column: ").Append(result.Rows[0].Header).Append("\r\n");
        text.Append("Family names in reports: ").Append(result.ChoiceBefore).Append(" -> ").Append(ReportFamilyNameChoice.OtherLanguageName).Append("\r\n");
        text.Append("Rows labelled: ").Append(N(result.Rows.Count)).Append(" (text changed: ").Append(N(result.Rows.Count(c => c.OtherBefore != c.OtherAfter)))
            .Append("); rows not in the table keep their text: ").Append(result.Unlabelled.Count == 0 ? "none" : string.Join(", ", result.Unlabelled)).Append("\r\n");
        text.Append("Reopened labelled project: facts current ").Append(after.IsCurrent ? "yes" : "no: " + after.Message).Append("; conflicts ")
            .Append(N(after.ConflictingUserIds.Count)).Append("; membership unchanged\r\nLabelled project: labelled.fqproj")
            .Append(result.Changed ? "" : " (an unchanged copy of the input)").Append("\r\n");
        File.WriteAllText(Path.Combine(output, "summary.txt"), text.ToString(), new UTF8Encoding(false));
        if (FileFingerprint.Sha256(input) != inputHash || FileFingerprint.Sha256(labels) != labelsHash)
            throw new InvalidDataException("An input changed during labelling.");
        Console.Write(text);
        return 0;
    }

    /// <summary>ENL known answers: labels replace or add the other-language text, the report choice follows, the verbatim
    /// TextFields, rules, facts, membership and stored quantitation do not change, refusals leave the project untouched,
    /// and a second run copies the labelled project byte for byte.</summary>
    private static void DisplayLabelTests(string output)
    {
        Section("ENL display labels: other-language text and the report choice, display only");
        if (Directory.Exists(output)) Directory.Delete(output, recursive: true);
        Directory.CreateDirectory(output);
        var fixture = EffectivePanelFixture();
        var file = fixture.File; var panel = file.FamilyPanel!;
        panel.Import = new() { FamilySheet = "Families", ColumnHeaders = new() { [PanelImportFields.OtherName] = "Other label" } };
        var main = panel.Families.Single(f => f.Key == "main"); var other = panel.Families.Single(f => f.Key == "other");
        main.Names.Add(new() { Name = "Other label", Text = "Alternate main" });
        main.TextFields.Add(new() { Name = "Other label", Text = "Alternate main" });
        string Rules() => PanelDerivedDataCurrentness.Fingerprint(panel);
        string rules = Rules(), textFields = JsonSerializer.Serialize(panel.Families.Select(f => f.TextFields));
        Check("ENL fixture facts are current before labelling", PanelAssignmentEvidenceStore.GetCurrentFamilyMap(file).IsCurrent);

        const string table = "﻿row_code,portuguese_name,english_label,note\r\nmain,Grupo principal,\"Main label, long (M)\",\r\nother,Outro,Other label (O),x\r\n";
        var labels = PanelDisplayLabels.Read(table);
        Check("ENL reads row_code and english_label, quoted commas kept, other columns ignored",
            labels.Select(l => l.Row + "=" + l.Text).SequenceEqual(new[] { "main=Main label, long (M)", "other=Other label (O)" }));
        void Refused(string name, Action act)
        {
            try { act(); Check("ENL refuses " + name, false); }
            catch (Exception ex) when (ex is InvalidDataException or InvalidOperationException) { Check("ENL refuses " + name, true); }
        }
        Refused("a missing english_label column", () => PanelDisplayLabels.Read("row_code,label\r\nmain,x\r\n"));
        Refused("an empty label", () => PanelDisplayLabels.Read("row_code,english_label\r\nmain, \r\n"));
        Refused("a row listed twice", () => PanelDisplayLabels.Read("row_code,english_label\r\nmain,A\r\nmain,B\r\n"));
        Refused("one label for two rows", () => PanelDisplayLabels.Read("row_code,english_label\r\nmain,Same\r\nother,same\r\n"));
        Refused("a table with no rows", () => PanelDisplayLabels.Read("row_code,english_label\r\n"));
        string untouched = JsonSerializer.Serialize(file);
        Refused("a row the list does not have", () => PanelDisplayLabels.Apply(file, new[] { new PanelDisplayLabels.Label("main", "A"), new PanelDisplayLabels.Label("missing", "B") }));
        Check("ENL a refused table leaves the project unchanged", JsonSerializer.Serialize(file) == untouched);
        var unmapped = new FamilyClusterFile { FamilyPanel = new() { Families = new() { new() { Key = "main", DisplayName = "Main" } } } };
        Refused("a list with no other-language column mapped", () => PanelDisplayLabels.Apply(unmapped, labels));

        string input = Path.Combine(output, "input.fqproj"), csv = Path.Combine(output, "labels.csv");
        ProjectStore.WriteFqproj(input, file, fixture.Rows, fixture.Manifest);
        File.WriteAllText(csv, table, new UTF8Encoding(false));
        string inputHash = FileFingerprint.Sha256(input), storedStudies = JsonSerializer.Serialize(ProjectStore.ReadFqproj(input).manifest);
        int Run(params string[] args) => TestCommandRegistry.TryRun(args, TestCommandPhase.Raw, output, out int exit) ? exit : -1;
        string first = Path.Combine(output, "first"), second = Path.Combine(output, "second");
        Check("ENL command labels a copy", Run("--set-display-labels", input, csv, first) == 0);
        Check("ENL command leaves its input unchanged", FileFingerprint.Sha256(input) == inputHash);
        var (labelled, _, labelledManifest) = ProjectStore.ReadFqproj(Path.Combine(first, "labelled.fqproj"));
        var lp = labelled.FamilyPanel!;
        Check("ENL replaces the row's other-language text", PanelImportFields.OtherNameText(lp, lp.Families.Single(f => f.Key == "main")) == "Main label, long (M)");
        Check("ENL adds the text for a row that had none", PanelImportFields.OtherNameText(lp, lp.Families.Single(f => f.Key == "other")) == "Other label (O)");
        Check("ENL selects the other-language names for reports", labelled.ReportFamilyNames == ReportFamilyNameChoice.OtherLanguageName);
        var shown = ReportFamilyNames.SourceLabels(labelled);
        Check("ENL report labels show the labels", shown.GetValueOrDefault(11) == "Main label, long (M)" && shown.GetValueOrDefault(33) == "Other label (O)");
        Check("ENL keeps the verbatim TextFields", JsonSerializer.Serialize(lp.Families.Select(f => f.TextFields)) == textFields);
        Check("ENL keeps the list's rules", PanelDerivedDataCurrentness.Fingerprint(lp) == rules);
        Check("ENL keeps the evidence facts current", PanelAssignmentEvidenceStore.GetCurrentFamilyMap(labelled).IsCurrent);
        Check("ENL keeps membership and stored quantitation", FamilyStudyMembership.Fingerprint(labelled) == FamilyStudyMembership.Fingerprint(file)
            && JsonSerializer.Serialize(labelledManifest) == storedStudies);
        var report = File.ReadAllLines(Path.Combine(first, "display_labels.csv"));
        Check("ENL label table lists before and after", report.Length == 3 && report[1] == "main,Other label,Alternate main,\"Main label, long (M)\",Main group,\"Main label, long (M)\""
            && report[2].StartsWith("other,Other label,,Other label (O),", StringComparison.Ordinal));
        Check("ENL summary names the unlabelled rows and current facts", File.ReadAllText(Path.Combine(first, "summary.txt")).Contains("keep their text: alias", StringComparison.Ordinal)
            && File.ReadAllText(Path.Combine(first, "summary.txt")).Contains("facts current yes", StringComparison.Ordinal));
        Check("ENL second run copies the labelled project byte for byte", Run("--set-display-labels", Path.Combine(first, "labelled.fqproj"), csv, second) == 0
            && File.ReadAllBytes(Path.Combine(second, "labelled.fqproj")).SequenceEqual(File.ReadAllBytes(Path.Combine(first, "labelled.fqproj")))
            && File.ReadAllText(Path.Combine(second, "summary.txt")).Contains("(an unchanged copy of the input)", StringComparison.Ordinal));
        string bad = Path.Combine(output, "bad.csv"), refused = Path.Combine(output, "refused");
        File.WriteAllText(bad, "row_code,english_label\r\nmain,A\r\nmissing,B\r\n", new UTF8Encoding(false));
        Check("ENL command refuses an unknown row and writes no project", Run("--set-display-labels", input, bad, refused) == 1
            && !File.Exists(Path.Combine(refused, "labelled.fqproj")));
        Check("ENL command needs a fresh output directory", Run("--set-display-labels", input, csv, first) == 1);
        Check("ENL test leaves the fixture's rules unchanged", Rules() == rules);
    }
}
