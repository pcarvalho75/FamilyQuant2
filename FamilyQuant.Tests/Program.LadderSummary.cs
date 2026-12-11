using FamilyQuant.Report;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace FamilyQuant.Tests;

internal static partial class Program
{
    [TestCommandTable]
    private static IEnumerable<TestCommand> LadderSummaryCommands() =>
    [
        new("--ladder-summary", 100, TestCommandPhase.Raw, a => a.Length > 0 && a[0] == "--ladder-summary", (a, _) => LadderSummaryCommand(a)),
        new("--test-ladder-summary", 100, TestCommandPhase.Raw, a => a is ["--test-ladder-summary"], (_, _) =>
        {
            LadderSummaryTests();
            Console.WriteLine($"===== {passed} passed, {failed} failed, {skipped} skipped =====");
            return failed == 0 ? 0 : 1;
        }),
    ];

    private static int LadderSummaryCommand(string[] args)
    {
        if (args.Length != 3) throw new ArgumentException("Use --ladder-summary <ladder-output-folder or computed.fqproj> <fresh-outdir>.");
        string input = Path.GetFullPath(args[1]), output = Path.GetFullPath(args[2]);
        if (Directory.Exists(output) || File.Exists(output)) throw new IOException("Use a fresh output directory.");
        var hashes = new Dictionary<string, string>(StringComparer.Ordinal);
        string Read(string path) { hashes.Add(path, TestFileHash.Upper(path)); return File.ReadAllText(path); }
        IReadOnlyList<LadderSummaryRow> rows; string mode;
        if (Directory.Exists(input))
        {
            var texts = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (string name in LadderSummary.SourceFiles)
                if (File.Exists(Path.Combine(input, name))) texts.Add(name, Read(Path.Combine(input, name)));
            string? primary = null;
            string metadata = Path.Combine(input, "summary.json");
            if (File.Exists(metadata))
            {
                using var json = JsonDocument.Parse(Read(metadata));
                if (json.RootElement.TryGetProperty("RuleKey", out var key) && key.ValueKind == JsonValueKind.String) primary = key.GetString();
            }
            rows = LadderSummary.FromCsv(texts, primary); mode = "stored native ladder tables";
        }
        else
        {
            if (!ProjectStore.IsProjectPath(input)) throw new ArgumentException("Supply a ladder folder or a computed .fqproj project.");
            hashes.Add(input, TestFileHash.Upper(input));
            using var archive = ZipFile.OpenRead(input);
            var manifest = archive.GetEntry(ProjectStore.ManifestEntryName) ?? throw new InvalidDataException("Project manifest is missing.");
            if (archive.GetEntry(ProjectStore.QuantEntryName) == null || archive.GetEntry(ProjectStore.CurationEntryName) == null
                && archive.GetEntry(ProjectStore.CurationFormat2EntryName) == null) throw new InvalidDataException("The input is not a complete project archive.");
            using var stream = manifest.Open(); using var json = JsonDocument.Parse(stream);
            if (json.RootElement.TryGetProperty("FormatVersion", out var version) && version.GetInt32() > ProjectStore.CurrentFormatVersion)
                throw new InvalidDataException("This project needs a newer FamilyQuant build.");
            rows = LadderSummary.Unavailable("Computed projects do not persist ladder counterfactual results; supply the existing ladder-output folder. No ladder was rerun.");
            mode = "project contains no stored ladder results";
        }
        foreach (var item in hashes)
            if (TestFileHash.Upper(item.Key) != item.Value) throw new IOException("A ladder-summary input changed while it was read.");
        Directory.CreateDirectory(output);
        File.WriteAllText(Path.Combine(output, "ladder_summary.csv"), LadderSummary.Csv(rows), new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(output, "summary.json"), JsonSerializer.Serialize(new { Input = input, Mode = mode, Sources = hashes,
            Rows = rows.Count, Unavailable = rows.Count(r => r.Value == "NA"), Recomputed = false,
            CoreAssemblySha256 = TestFileHash.Upper(typeof(LadderSummary).Assembly.Location),
            CoreVersion = typeof(LadderSummary).Assembly.GetName().Version?.ToString(),
        }, new JsonSerializerOptions { WriteIndented = true }), new UTF8Encoding(false));
        Console.WriteLine("Ladder summary: " + rows.Count.ToString(CultureInfo.InvariantCulture) + " rows; " + output);
        return 0;
    }

    private static IReadOnlyList<WithholdingLadder.ExportTable> LadderSummaryFixture()
    {
        WithholdingLadder.ExportTable Table(string file, string columns, params string[][] rows) => new(file, file, columns.Split(','), rows);
        const string primary = "HR1+B identified-only";
        return new[]
        {
            Table("ladder_steps.csv", "step,step_label,rank", new[] { "0", "Full database", "" }, new[] { "1", "Species", "species" },
                new[] { "2", "Genus", "genus" }, new[] { "3", "Subfamily", "subfamily" }),
            Table("leak_matrix.csv", "step,from_family_user_id,from_family,to_family_user_id,to_family,mean_fraction,runs",
                new[] { "1", "1", "First, family", "2", "Second family", ".1", "2" },
                new[] { "2", "1", "First, family", "1", "First, family", ".99", "2" },
                new[] { "2", "1", "First, family", "2", "Second family", ".2", "2" },
                new[] { "2", "2", "Second family", "1", "First, family", ".1", "2" },
                new[] { "3", "2", "Second family", "1", "First, family", ".15", "2" }),
            Table("leak_matrix_by_run.csv", "step,run,from_family_user_id,to_family_user_id,base_signal,identified_contained,identified_not_contained,identified_homology,de_novo",
                new[] { "2", "a", "1", "1", "100", "20", "10", "30", "10" }, new[] { "2", "a", "1", "2", "100", "0", "0", "0", "20" },
                new[] { "2", "a", "2", "2", "100", "40", "0", "10", "30" }, new[] { "2", "a", "2", "1", "100", "0", "0", "10", "0" },
                new[] { "2", "b", "1", "1", "300", "120", "0", "60", "30" }, new[] { "2", "b", "1", "2", "300", "0", "0", "0", "60" },
                new[] { "2", "b", "2", "2", "100", "10", "10", "20", "40" }, new[] { "2", "b", "2", "1", "100", "0", "0", "0", "10" }),
            Table("rule_sensitivity.csv", "step,rule,family_user_id,family,mean_same_family,mean_other_families,mean_shared,mean_unattributed,runs",
                new[] { "2", "old", "", "all families, pooled", ".55", ".3", ".1", ".05", "2" },
                new[] { "2", "HR1", "", "all families, pooled", ".60", ".25", ".1", ".05", "2" },
                new[] { "2", primary, "", "all families, pooled", ".7375", ".1625", ".1", "0", "2" }),
            Table("rule_full_database_by_rule.csv", "before_rule,after_rule,run,part,family_user_id,before_fraction_measured,after_fraction_measured,change_percentage_points",
                new[] { "HR1", "old", "a", "family 1", "1", ".50", ".54", "4" }, new[] { "HR1", "old", "a", "family 2", "2", ".30", ".26", "-4" },
                new[] { "HR1", primary, "a", "family 1", "1", ".50", ".47", "-3" }, new[] { "HR1", primary, "a", "family 2", "2", ".30", ".33", "3" },
                new[] { "HR1", primary, "b", "family 1", "1", ".60", ".59", "-1" }),
        };
    }

    private static void LadderSummaryTests()
    {
        Section("LADDER-SUM completed table arithmetic, known answers");
        var tables = LadderSummaryFixture(); const string primary = "HR1+B identified-only";
        var rows = LadderSummary.FromTables(tables, primary);
        LadderSummaryRow? Row(string key) => rows.FirstOrDefault(r => r.Statistic == key);
        bool Near(string key, double expected) => Row(key) is { } row && double.TryParse(row.Value, NumberStyles.Float,
            CultureInfo.InvariantCulture, out double actual) && Math.Abs(actual - expected) < 1e-10;
        Check("LADDER-SUM largest off-diagonal mean leak names step and both families", Near("largest_other_family_leak", 20)
            && Row("largest_other_family_leak")?.Step == "2" && Row("largest_other_family_leak")?.Family.Contains("F1", StringComparison.Ordinal) == true
            && Row("largest_other_family_leak")?.Family.Contains("F2", StringComparison.Ordinal) == true);
        Check("LADDER-SUM genus identified homology is pooled per run before averaging", Near("genus_recovery_identified_homology", 20));
        Check("LADDER-SUM genus exact-contained recovery uses the same full-family base", Near("genus_recovery_identified_contained", 31.25));
        Check("LADDER-SUM genus de novo recovery is not an average of family percentages", Near("genus_recovery_de_novo", 18.75));
        Check("LADDER-SUM not-contained identified signal is retained separately", Near("genus_recovery_identified_not_contained", 3.75));
        Check("LADDER-SUM HR1 maximum across ladder destination fractions is distinct from full-database share change", Near("hr1_max_delta", 5)
            && Row("hr1_max_delta")?.Step == "2" && Near("hr1_full_database_max_delta", 4)
            && Row("hr1_full_database_max_delta")?.Family.StartsWith("F1", StringComparison.Ordinal) == true);
        Check("LADDER-SUM wrong-family rate before is the HR1 pooled row at genus", Near("wrong_family_rate_before", 25));
        Check("LADDER-SUM wrong-family rate after is the recorded primary pooled row", Near("wrong_family_rate_after", 16.25));
        Check("LADDER-SUM primary versus HR1 full-database maximum retains magnitude", Near("full_database_max_delta", 3)
            && Row("full_database_max_delta")?.Rule == "HR1 -> " + primary);
        Check("LADDER-SUM header has exactly the requested seven columns", LadderSummary.Csv(rows)
            .StartsWith("statistic,step,rule,family,value,unit,definition\r\n", StringComparison.Ordinal) && rows.Count >= 9);
        string directory = Path.Combine(Path.GetTempPath(), "FamilyQuant.Tests", "ladder-summary-" + Guid.NewGuid().ToString("N"));
        string source = Path.Combine(directory, "native"), output = Path.Combine(directory, "summary"); Directory.CreateDirectory(source);
        foreach (var table in tables) File.WriteAllText(Path.Combine(source, table.FileName), table.Csv());
        File.WriteAllText(Path.Combine(source, "summary.json"), JsonSerializer.Serialize(new { RuleKey = primary }));
        var hashes = Directory.GetFiles(source).ToDictionary(p => p, TestFileHash.Upper);
        Check("LADDER-SUM read-only folder command repeats native table arithmetic byte for byte", LadderSummaryCommand(new[] { "--ladder-summary", source, output }) == 0
            && File.ReadAllText(Path.Combine(output, "ladder_summary.csv")) == LadderSummary.Csv(rows)
            && hashes.All(p => TestFileHash.Upper(p.Key) == p.Value));
        Check("LADDER-SUM refuses output overwrite", Throws<IOException>(() => LadderSummaryCommand(new[] { "--ladder-summary", source, output })));
        string project = Path.Combine(directory, "computed.fqproj"), projectOutput = Path.Combine(directory, "project-summary");
        ProjectStore.WriteFqproj(project, new FamilyClusterFile(), Array.Empty<QuantRow>(), new QuantManifest()); string projectHash = TestFileHash.Upper(project);
        LadderSummaryCommand(new[] { "--ladder-summary", project, projectOutput });
        Check("LADDER-SUM a project without stored ladder results gives NA without a rerun or mutation", TestFileHash.Upper(project) == projectHash
            && File.ReadAllText(Path.Combine(projectOutput, "ladder_summary.csv")).Contains("Computed projects do not persist", StringComparison.Ordinal)
            && JsonDocument.Parse(File.ReadAllText(Path.Combine(projectOutput, "summary.json"))).RootElement.GetProperty("Recomputed").GetBoolean() == false);
        var missing = LadderSummary.FromCsv(new Dictionary<string, string>(), null);
        Check("LADDER-SUM absent files give NA with a reason, never zero", missing.Count >= 9
            && missing.All(r => r.Value == "NA" && r.Definition.Contains("Unavailable:", StringComparison.Ordinal)));
        var noGenus = tables.Select(t => t.FileName == "ladder_steps.csv" ? t with { Rows = t.Rows.Where(r => r[2] != "genus").ToArray() } : t).ToArray();
        Check("LADDER-SUM a missing genus never falls back to a different rank", LadderSummary.FromTables(noGenus, primary)
            .Where(r => r.Statistic.StartsWith("genus_", StringComparison.Ordinal) || r.Statistic.StartsWith("wrong_", StringComparison.Ordinal)).All(r => r.Value == "NA"));
        var noLeak = tables.Select(t => t.FileName == "leak_matrix.csv" ? t with { Rows = t.Rows.Where(r => r[1] == r[3]).ToArray() } : t).ToArray();
        Check("LADDER-SUM a supported native table can establish zero observed leak", LadderSummary.FromTables(noLeak, primary)
            .Single(r => r.Statistic == "largest_other_family_leak").Value == "0");
        var zeroBase = tables.Select(t => t.FileName == "leak_matrix_by_run.csv" ? t with { Rows = t.Rows.Select(r => (IReadOnlyList<string>)r
            .Select((v, i) => i == 4 ? "0" : v).ToArray()).ToArray() } : t).ToArray();
        Check("LADDER-SUM zero recovery denominators are NA", LadderSummary.FromTables(zeroBase, primary).Where(r => r.Statistic.StartsWith("genus_", StringComparison.Ordinal)).All(r => r.Value == "NA"));
        var culture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("pt-BR");
            Check("LADDER-SUM summary bytes remain culture invariant", LadderSummary.Csv(LadderSummary.FromTables(tables, primary)) == LadderSummary.Csv(rows));
        }
        finally { CultureInfo.CurrentCulture = culture; }
        var malformed = tables.ToDictionary(t => t.FileName, t => t.Csv(), StringComparer.Ordinal);
        malformed["leak_matrix.csv"] = "step,step\n1,2\n";
        Check("LADDER-SUM malformed duplicate CSV columns are refused", Throws<InvalidDataException>(() => LadderSummary.FromCsv(malformed, primary)));
        var contradictory = tables.Append(new WithholdingLadder.ExportTable("rule_full_database.csv", "conflicting metadata", new[] { "after_rule" },
            new[] { (IReadOnlyList<string>)new[] { "another primary" } }));
        Check("LADDER-SUM contradictory primary metadata is refused", Throws<InvalidDataException>(() => LadderSummary.FromTables(contradictory, primary)));
        var noRuleComparison = tables.Where(t => t.FileName != "rule_full_database_by_rule.csv").ToArray();
        Check("LADDER-SUM missing rule comparisons remain NA while leak stays available", LadderSummary.FromTables(noRuleComparison, primary)
            .Single(r => r.Statistic == "full_database_max_delta").Value == "NA" && LadderSummary.FromTables(noRuleComparison, primary)
            .Single(r => r.Statistic == "largest_other_family_leak").Value == "20");
        var curation = KoCuration(); var quant = KoRows();
        var lineage = WithholdingLadder.FetchLineagesAsync(WithholdingLadder.RequiredTaxa(curation, KoSample), new KoTaxonomyHandler()).GetAwaiter().GetResult();
        var native = WithholdingLadder.Run(quant, new QuantManifest(), curation, WithholdingLadder.Plan(curation, KoSample, lineage));
        var nativeRows = LadderSummary.Build(native);
        Check("LADDER-SUM actual synthetic ladder results use the same summary path as their tables", nativeRows.Count >= 9
            && LadderSummary.Csv(nativeRows) == LadderSummary.Csv(LadderSummary.FromTables(WithholdingLadder.Tables(native), native.RuleKey))
            && nativeRows.Where(r => r.Statistic is "wrong_family_rate_before" or "wrong_family_rate_after").All(r => r.Value != "NA"));
    }
}
