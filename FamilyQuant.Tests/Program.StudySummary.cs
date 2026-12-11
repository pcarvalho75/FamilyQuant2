using FamilyQuant.Evidence;
using FamilyQuant.DeNovo;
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
    private static IEnumerable<TestCommand> StudySummaryCommands() =>
    [
        new("--study-summary", 100, TestCommandPhase.Raw, a => a.Length > 0 && a[0] == "--study-summary", (a, _) => StudySummaryCommand(a)),
        new("--test-study-summary", 100, TestCommandPhase.Raw, a => a is ["--test-study-summary"], (_, _) =>
        {
            StudySummaryTests();
            Console.WriteLine($"===== {passed} passed, {failed} failed, {skipped} skipped =====");
            return failed == 0 ? 0 : 1;
        }),
    ];

    private static int StudySummaryCommand(string[] args)
    {
        int top = StudySummary.DefaultTopN;
        if (args.Length is not (3 or 5) || args.Length == 5 && (args[3] != "--top-n"
            || !int.TryParse(args[4], NumberStyles.None, CultureInfo.InvariantCulture, out top) || top <= 0))
            throw new ArgumentException("Use --study-summary <computed.fqproj> <fresh-outdir> [--top-n <positive integer>].");
        string input = Path.GetFullPath(args[1]), output = Path.GetFullPath(args[2]);
        if (File.Exists(output) || Directory.Exists(output)) throw new IOException("Use a fresh output directory.");
        string before = TestFileHash.Upper(input);
        var saved = ProjectStore.ReadFqproj(input);
        var rows = StudySummary.Build(saved.fcf, saved.quant, saved.manifest, top);
        Directory.CreateDirectory(output);
        File.WriteAllText(Path.Combine(output, "study_summary.csv"), StudySummary.BuildCsv(rows), new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(output, "summary.json"), JsonSerializer.Serialize(new
        {
            Input = input, InputSha256 = before, TopN = top, Rows = rows.Count, Unavailable = rows.Count(r => r.Value == "NA"),
            Method = "Arithmetic over stored studies and recorded family membership; no study, search or attribution was recomputed.",
            saved.manifest.FamilyMapping,
        }, new JsonSerializerOptions { WriteIndented = true }), new UTF8Encoding(false));
        if (before != TestFileHash.Upper(input)) throw new IOException("The input project changed during export.");
        Console.WriteLine("Study summary: " + rows.Count.ToString(CultureInfo.InvariantCulture) + " statistics; output " + output);
        return 0;
    }

    private static (FamilyClusterFile File, List<QuantRow> Quant, QuantManifest Manifest) StudySummaryFixture()
    {
        var file = new FamilyClusterFile { MyExtendedFastaItems = Enumerable.Range(1, 5).Select(id => new FastaItemExtended
            { SequenceIdentifier = "TARGET_" + id, Sequence = "ACDEFGHIK", Description = "Fixture, family " + id, UserID = id }).ToList(),
            EvidenceSource = new() { ReferencePanel = new() { Provider = "fixture", Release = "test", Entries = new()
            {
                new() { Accession = "P00001", Evidence = new() { Reviewed = true } },
                new() { Accession = "P00002", Evidence = new() { Reviewed = true } },
                new() { Accession = "P00003", Evidence = new() { Reviewed = false } },
            } } } };
        string membership = FamilyStudyMembership.Fingerprint(file);
        var shares = new FamilyRunSharesResult { MembershipSha256 = membership, Policy = SharedPeptidePolicy.FamilyUnique,
            Method = FamilyCompositionStudy.RunSharesMethod, Runs = new()
            {
                new() { Run = "a", AssignedSignal = 100, MeasuredSignal = 125, TotalIonCurrent = 1000 },
                new() { Run = "b", AssignedSignal = 200, MeasuredSignal = 300, TotalIonCurrent = 2000 },
            } };
        var reps = new List<PeptideSharingRepresentative>();
        var quant = new List<QuantRow>();
        for (int family = 1; family <= 4; family++)
        {
            double[] signal = family == 1 ? new[] { 55d, 130d } : family == 2 ? new[] { 35d, 50d } : family == 3 ? new[] { 10d, 20d } : new[] { 0d, 0d };
            double identifiedPart = family == 1 ? .4 : family == 2 ? .9 : 0;
            double mean = family == 1 ? .6 : family == 2 ? .3 : family == 3 ? .1 : 0;
            double sd = family == 1 || family == 2 ? Math.Sqrt(.005) : 0;
            var summary = new FamilyRunShareSummary { FamilyUserId = family, AvailableRunCount = 2, MeanShare = mean,
                StandardDeviation = sd, CoefficientOfVariation = mean > 0 ? sd / mean : null, PooledSignal = signal.Sum(), PooledShare = signal.Sum() / 300 };
            for (int run = 0; run < 2; run++)
            {
                string name = run == 0 ? "a" : "b";
                summary.Runs.Add(new() { Run = name, Signal = signal[run], IdentifiedSignal = signal[run] * identifiedPart });
                if (signal[run] == 0) continue;
                foreach (string side in new[] { NativeQuantFractions.SideIdentified, NativeQuantFractions.SideDeNovo })
                {
                    double amount = signal[run] * (side == NativeQuantFractions.SideIdentified ? identifiedPart : 1 - identifiedPart);
                    if (amount > 0) reps.Add(new() { Run = name, Side = side, Sequence = "PEPTIDE" + new string('A', reps.Count + 1),
                        Envelope = amount, Families = new() { family }, Charge = 2 });
                }
            }
            shares.Families.Add(summary);
        }
        reps.Add(new() { Run = "a", Side = NativeQuantFractions.SideIdentified, Sequence = "ACDEFGHK", Envelope = 25, Families = new() { 3, 4 }, Charge = 2 });
        reps.Add(new() { Run = "b", Side = NativeQuantFractions.SideDeNovo, Sequence = "ACDEYGHL", Envelope = 100, Families = new() { 3, 4 }, Charge = 2 });
        quant.AddRange(reps.Select((p, i) => new QuantRow { Run = p.Run, Side = p.Side, Sequence = p.Sequence, Charge = p.Charge,
            Scan = i + 1, EnvelopeSum = p.Envelope, IsotopeAreas = new[] { p.Envelope } }));
        var manifest = new QuantManifest { FamilyRunShares = shares, FamilyMapping = FamilyEnvelopeQuant.ProvenanceFor(file, .8),
            PeptideSharing = new() { FormatVersion = PeptideSharingStudy.CurrentFormatVersion, MembershipSha256 = membership,
                ProteinSetSha256 = FamilyEnvelopeQuant.ProteinSetFingerprint(file), QuantSha256 = PeptideSharingStudy.QuantFingerprint(quant), Representatives = reps },
            FamilyWorldResult = new() { ResidualEnvelope = 100, MeasuredIdentifiedEnvelope = 175.5, MeasuredDeNovoEnvelope = 249.5,
                MinimumTagLength = 7, KnownRight = 3, KnownLanded = 4, KnownPairs = 7, Outcomes = new() { new() { Outcome = "Credited", Envelope = 40 } },
                Composition = new() { new() { Family = "Curated fixture", Kind = FamilyWorldCompositionRow.CuratedKind, CuratedUserIds = new() { 1, 2, 3, 4 },
                    IdentifiedEnvelope = 175.5, DatabaseDeNovoEnvelope = 149.5 }, new() { Family = "Additional fixture", WorldDeNovoEnvelope = 40 } }, UnexplainedEnvelope = 60 },
            FamilySensitivity = new() { CurationFingerprint = FamilySensitivityStudy.CurationFingerprint(file) } };
        var variant = new FamilySensitivityVariant { Key = "native", Label = "Fixture", SourceSha256 = new string('A', 64) };
        foreach (var policy in Enum.GetValues<SharedPeptidePolicy>())
        {
            double extra = policy == SharedPeptidePolicy.FamilyUnique ? 0 : policy == SharedPeptidePolicy.SplitEqually ? 62.5 : 125;
            variant.Policies.Add(new() { Policy = policy, MeasuredSignal = 425, Families = new[] { 185d, 85, 30 + extra, extra }
                .Select((signal, i) => new FamilySensitivityShare { FamilyUserId = i + 1, Signal = signal, ShareOfMeasuredSignal = signal / 425 }).ToList() });
        }
        manifest.FamilySensitivity.Variants.Add(variant);
        return (file, quant, manifest);
    }

    private static void StudySummaryTests()
    {
        Section("STAT1 arithmetic from stored studies only");
        var fixture = StudySummaryFixture();
        var rows = StudySummary.Build(fixture.File, fixture.Quant, fixture.Manifest, 2);
        StudySummaryRow? Row(string key, string scope = "all") => rows.FirstOrDefault(r => r.Statistic == key && r.Scope == scope);
        bool Number(string key, double expected, string scope = "all") => Row(key, scope) is { } row
            && double.TryParse(row.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double actual) && Math.Abs(actual - expected) < 1e-9;
        Check("STAT1 reached families are listed and counted", Number("families_reached_total", 4) && Row("families_reached")?.Value.Contains("F4", StringComparison.Ordinal) == true);
        Check("STAT1 shared-only families are listed and counted", Number("families_shared_only_total", 1) && Row("families_shared_only")?.Value.StartsWith("F4", StringComparison.Ordinal) == true);
        Check("STAT1 identified and de novo representative counts retain their units", Number("identified_representatives", 5) && Number("de_novo_representatives", 7));
        Check("STAT1 top N names, shares and sum state the selected N", Number("top_n_requested", 2) && Number("top_n_included", 2)
            && Number("top_n_share_sum", 90) && Number("top_family_share", 60, "rank=1; F1"));
        Check("STAT1 top N CV extrema are percentages of their means", Number("top_n_cv_min", 100 * Math.Sqrt(.005) / .6)
            && Number("top_n_cv_max", 100 * Math.Sqrt(.005) / .3));
        Check("STAT1 per-family de novo fraction and its top family are explicit", Number("family_de_novo_share", 60, "F1")
            && Number("family_de_novo_share", 100, "F3") && Row("de_novo_top_family")?.Value.StartsWith("F3", StringComparison.Ordinal) == true);
        Check("STAT1 measured TIC shares distinguish run mean and pooled ratios", Number("measured_signal_tic_percent", 12.5, "run=a")
            && Number("measured_signal_tic_percent_mean", 13.75) && Number("measured_signal_tic_percent_pooled", 100d * 425 / 3000));
        Check("STAT1 split-policy maximum is a stored measured-signal percentage-point change", Number("split_policy_max_change", 100d * 62.5 / 425, "variant=native"));
        Check("STAT1 FamilyWorld credited share names its residual denominator", Number("family_world_credited_percent", 40));
        Check("STAT1 FamilyWorld measured-base, new-family and known-answer statistics have known values", Number("family_world_credited_measured_percent", 100d * 40 / 425)
            && Number("family_world_max_new_family_measured_percent", 100d * 40 / 425) && Number("family_world_known_right", 3)
            && Number("family_world_known_landed", 4) && Number("family_world_known_total", 7));
        Check("STAT1 pooled ranking and all-variant sensitivity summaries retain their own bases", Number("top_family_share_pooled", 100d * 185 / 300, "rank=1; F1")
            && Number("split_policy_max_change", 100d * 62.5 / 425) && Row("top_families")?.Value.Contains("F2", StringComparison.Ordinal) == true);
        Check("STAT1 clustering count uses recorded non-decoy target UserIDs", Number("clustered_family_total", 5));
        Check("STAT1 reviewed panel count uses explicit reviewed evidence", Number("reviewed_panel_proteins", 2));
        string directory = Path.Combine(Path.GetTempPath(), "FamilyQuant.Tests", "stat1-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(directory);
        string input = Path.Combine(directory, "input.fqproj"), output = Path.Combine(directory, "output");
        ProjectStore.WriteFqproj(input, fixture.File, fixture.Quant, fixture.Manifest); string hash = TestFileHash.Upper(input);
        StudySummaryCommand(new[] { "--study-summary", input, output, "--top-n", "2" });
        Check("STAT1 native export leaves the input unchanged and emits the seven-column CSV", TestFileHash.Upper(input) == hash
            && File.ReadAllText(Path.Combine(output, "study_summary.csv")).StartsWith("statistic,basis,scope,value,unit,source_study,definition\n", StringComparison.Ordinal)
            && File.ReadAllText(Path.Combine(output, "study_summary.csv")) == StudySummary.BuildCsv(rows) && rows.Count > 20);
        Check("STAT1 refuses overwrite and invalid N", Throws<IOException>(() => StudySummaryCommand(new[] { "--study-summary", input, output }))
            && Throws<ArgumentException>(() => StudySummaryCommand(new[] { "--study-summary", input, Path.Combine(directory, "invalid"), "--top-n", "0" })));
        var culture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
            Check("STAT1 CSV bytes are culture invariant", StudySummary.BuildCsv(StudySummary.Build(fixture.File, fixture.Quant, fixture.Manifest, 2)) == StudySummary.BuildCsv(rows));
        }
        finally { CultureInfo.CurrentCulture = culture; }
        using (var csv = new Microsoft.VisualBasic.FileIO.TextFieldParser(new StringReader(StudySummary.BuildCsv(rows))) { HasFieldsEnclosedInQuotes = true })
        {
            csv.SetDelimiters(","); bool widths = true;
            while (!csv.EndOfData) widths &= csv.ReadFields()!.Length == 7;
            Check("STAT1 family labels with commas remain seven CSV cells", widths);
        }
        var missing = StudySummary.Build(fixture.File, fixture.Quant, new QuantManifest(), 2);
        Check("STAT1 absent studies are NA with reasons rather than zero", new[] { "families_reached_total", "identified_representatives", "top_n_share_sum",
            "family_de_novo_share", "measured_signal_tic_percent_mean", "split_policy_max_change", "family_world_credited_percent", "outside_list_measured_percent_mean" }
            .All(key => missing.Any(r => r.Statistic == key && r.Value == "NA" && r.Definition.Contains("Unavailable:", StringComparison.Ordinal))));
        fixture.Manifest.FamilyRunShares!.MembershipSha256 = "stale";
        Check("STAT1 stale family shares do not poison unrelated representative counts", StudySummary.Build(fixture.File, fixture.Quant, fixture.Manifest, 2)
            .Any(r => r.Statistic == "top_n_share_sum" && r.Value == "NA")
            && StudySummary.Build(fixture.File, fixture.Quant, fixture.Manifest, 2).Any(r => r.Statistic == "identified_representatives" && r.Value == "5"));
        fixture.Manifest.FamilyRunShares.MembershipSha256 = FamilyStudyMembership.Fingerprint(fixture.File);
        var onlyOwnership = new QuantManifest { PeptideSharing = fixture.Manifest.PeptideSharing };
        Check("STAT1 stored ownership still gives reached/shared-only counts without a run-shares study", StudySummary.Build(fixture.File, fixture.Quant, onlyOwnership, 2)
            .Any(r => r.Statistic == "families_reached_total" && r.Value == "4") && StudySummary.Build(fixture.File, fixture.Quant, onlyOwnership, 2)
            .Any(r => r.Statistic == "families_shared_only_total" && r.Value == "1"));
        Check("STAT1 strongest de novo signal and largest de novo fraction remain distinct", Number("family_de_novo_measured_percent", 100d * 111 / 425, "F1")
            && Row("de_novo_top_signal_family")?.Value.StartsWith("F1", StringComparison.Ordinal) == true
            && Number("de_novo_top_signal_measured_percent", 100d * 111 / 425) && Number("de_novo_top_family_share", 100)
            && Number("family_de_novo_share", 10, "F2") && Row("family_de_novo_share", "F4")?.Value == "NA");
        fixture.File.EvidenceSource!.ReferencePanel!.Entries.Add(new() { Accession = "UNKNOWN" });
        Check("STAT1 unknown reviewed status makes an exact panel total unavailable", StudySummary.Build(fixture.File, fixture.Quant, fixture.Manifest, 2)
            .Any(r => r.Statistic == "reviewed_panel_proteins" && r.Value == "NA"));
        fixture.File.EvidenceSource.ReferencePanel.Entries.RemoveAt(3);
        fixture.Manifest.FamilyRunShares.Families[0].CoefficientOfVariation = null;
        Check("STAT1 undefined top-family CV gives NA instead of an available-only extremum", StudySummary.Build(fixture.File, fixture.Quant, fixture.Manifest, 2)
            .Where(r => r.Statistic is "top_n_cv_min" or "top_n_cv_max").All(r => r.Value == "NA"));
        fixture.Manifest.FamilyRunShares.Runs[1].TotalIonCurrent = null;
        Check("STAT1 missing one TIC makes the complete-run mean unavailable", StudySummary.Build(fixture.File, fixture.Quant, fixture.Manifest, 2)
            .Any(r => r.Statistic == "measured_signal_tic_percent_mean" && r.Value == "NA"));
        fixture.Manifest.FamilyRunShares.Runs[1].TotalIonCurrent = 2000;
        fixture.File.FamilyPanel = new() { Families = new() { new() { Key = "first", DisplayName = "First list row" }, new() { Key = "second", DisplayName = "Second list row" } } };
        fixture.File.PanelProteinAssignments = fixture.File.MyExtendedFastaItems.Select((p, i) => new FamilyQuant.Panels.PanelProteinAssignment
            { ProteinIndex = i, Identifier = p.SequenceIdentifier, FamilyUserId = p.UserID, IsApplied = p.UserID is 1 or 2 or 4,
                PanelFamilyKey = p.UserID is 1 or 4 ? "first" : p.UserID == 2 ? "second" : null }).ToList();
        MakePanelAssignmentsCurrent(fixture.File, new EvidenceClassificationOptions { ScopeTerms = new[] { "fixture" } });
        var outside = StudySummary.Build(fixture.File, fixture.Quant, fixture.Manifest, 2);
        double Outside(string key, string scope) => double.Parse(outside.Single(r => r.Statistic == key && r.Scope == scope).Value, CultureInfo.InvariantCulture);
        double outsideMean = (8 + 100d * 20 / 300) / 2;
        Check("STAT1 outside-every-list-row signal is measured per run with mean and sample SD",
            Math.Abs(Outside("outside_list_measured_percent", "run=a") - 8) < 1e-9
            && Math.Abs(Outside("outside_list_measured_percent", "run=b") - 100d * 20 / 300) < 1e-9
            && Math.Abs(Outside("outside_list_measured_percent_mean", "all") - outsideMean) < 1e-9
            && Math.Abs(Outside("outside_list_measured_percent_sd", "all") - Math.Sqrt(2) * (8 - outsideMean)) < 1e-9);
        fixture.File.PanelProteinAssignments[0].PanelFamilyKey = "second";
        Check("STAT1 stale list assignments yield NA outside shares", StudySummary.Build(fixture.File, fixture.Quant, fixture.Manifest, 2)
            .Any(r => r.Statistic == "outside_list_measured_percent_mean" && r.Value == "NA"));
        string worldOutput = Path.Combine(directory, "world"); Directory.CreateDirectory(worldOutput);
        FamilyWorldReport.WriteCsv(fixture.Manifest.FamilyWorldResult!, worldOutput);
        string known = File.ReadAllText(Path.Combine(worldOutput, "family_world_known_answers.csv"));
        Check("STAT1 native FamilyWorld export writes right, landed and total counts", known.Contains("\"7\",\"3\",\"4\",\"7\",\"75\"", StringComparison.Ordinal));
        var zero = new FamilyWorldSummary { MinimumTagLength = 8, KnownPairs = 7, KnownLanded = 0, KnownRight = 0 };
        Check("STAT1 no landed answer leaves the rate NA while retaining known counts", FamilyWorldKnownAnswersCsv.Build(zero)
            .Contains("\"8\",\"0\",\"0\",\"7\",\"NA\"", StringComparison.Ordinal));
        fixture.Manifest.FamilyWorldResult!.Lengths = new() { fixture.Manifest.FamilyWorldResult, zero };
        Check("STAT1 known-answer CSV retains every stored length", FamilyWorldKnownAnswersCsv.Build(fixture.Manifest.FamilyWorldResult).Split('\n', StringSplitOptions.RemoveEmptyEntries).Length == 3);
        var effective = EffectivePanelFixture();
        effective.Manifest.EffectivePanelFamilies = EffectivePanelFamilyStudy.Build(effective.Assigned, effective.Hits, effective.File,
            effective.Manifest.PerRunTic.Keys, effective.Manifest.PerRunTic);
        var effectiveRows = StudySummary.Build(effective.File, effective.Rows, effective.Manifest, 2);
        Check("STAT1 effective-family IDs stay separate from source UserIDs", effectiveRows.Any(r => r.Statistic == "families_reached_total"
            && r.Basis.StartsWith("Source UserID", StringComparison.Ordinal) && r.Value == "3")
            && effectiveRows.Any(r => r.Statistic == "families_reached_total" && r.Basis.StartsWith("Effective panel", StringComparison.Ordinal) && r.Value == "2")
            && effectiveRows.Any(r => r.Statistic == "top_family_share" && r.Basis.StartsWith("Effective panel", StringComparison.Ordinal)
                && r.Scope == "rank=1; F1" && r.Value == "50"));
        effective.Manifest.EffectivePanelFamilies = null;
        effective.Manifest.PeptideSharing = PeptideSharingStudy.Build(effective.Rows, effective.Manifest, effective.File,
            FamilyEnvelopeQuant.AttributeHits(effective.Hits, effective.File));
        Check("STAT1 collapsed stored ownership supplies effective counts without inventing run shares", StudySummary.Build(effective.File, effective.Rows, effective.Manifest, 2)
            .Any(r => r.Statistic == "families_reached_total" && r.Basis.StartsWith("Effective panel", StringComparison.Ordinal) && r.Value == "2")
            && StudySummary.Build(effective.File, effective.Rows, effective.Manifest, 2).Any(r => r.Statistic == "top_n_share_sum"
                && r.Basis.StartsWith("Effective panel", StringComparison.Ordinal) && r.Value == "NA"));
        StudySummaryStat2Tests();
    }
}
