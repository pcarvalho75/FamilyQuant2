using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using FamilyQuant.DeNovo;
using FamilyQuant.Evidence;
using FamilyQuant.Homology;

namespace FamilyQuant.Tests;

internal static partial class Program
{
    [TestCommandTable]
    private static IEnumerable<TestCommand> WorldRulesCommands() =>
    [
        new("--world-rules", 100, TestCommandPhase.Raw, args => args.Length > 0 && args[0] == "--world-rules", (args, _) => WorldRulesCommand(args)),
        new("--test-world-rules", 100, TestCommandPhase.Raw, args => args is ["--test-world-rules"], (_, _) =>
        {
            WorldRulesTests();
            Console.WriteLine($"===== {passed} passed, {failed} failed, {skipped} skipped =====");
            return failed == 0 ? 0 : 1;
        }),
    ];

    /// <summary>--world-rules project.fqproj fresh-outdir [--world WORLD.fcf] [--short-window-evidence-scope AllRoutes|IdentifiedOnly]
    /// [--shared-domain-attribution-scope Off|AllRoutes|IdentifiedOnly]. WORLD-RULES: the family-world analysis (database gap,
    /// B4) under every named rule set of the rule sensitivity, built from the stored mapping as the withholding ladder builds
    /// them; the scope options choose the primary rule set only. The world is the one stored in the project unless a world
    /// file is named. Writes world_rules.csv, world_rules.txt and each rule set's family_world_errors table; the project is
    /// read only.</summary>
    private static int WorldRulesCommand(string[] args)
    {
        const string usage = "Use --world-rules <project.fqproj> <fresh-outdir> [--world <world.fcf>] [--short-window-evidence-scope AllRoutes|IdentifiedOnly] "
            + "[--shared-domain-attribution-scope Off|AllRoutes|IdentifiedOnly].";
        if (args.Length < 3) throw new ArgumentException(usage);
        string? worldPath = null;
        HomologyShortWindowEvidenceScope? evidenceScope = null;
        SharedDomainAttributionScope? domainScope = null;
        for (int i = 3; i < args.Length; i++)
        {
            if (i + 1 >= args.Length) throw new ArgumentException(usage);
            if (args[i] == "--world" && worldPath == null) worldPath = Path.GetFullPath(args[++i]);
            else if (args[i] == "--short-window-evidence-scope" && evidenceScope == null) evidenceScope = HomologyShortWindowEvidenceScopes.Parse(args[++i]);
            else if (args[i] == "--shared-domain-attribution-scope" && domainScope == null) domainScope = SharedDomainAttributionScopes.Parse(args[++i]);
            else throw new ArgumentException(usage);
        }
        string project = Path.GetFullPath(args[1]), output = Path.GetFullPath(args[2]);
        if (Directory.Exists(output) && Directory.EnumerateFileSystemEntries(output).Any()) throw new IOException("Use a fresh, empty output directory.");
        string before = TestFileHash.Upper(project);
        var (curation, rows, manifest) = ProjectStore.ReadFqproj(project);
        FamilyWorldSnapshot snapshot = FamilyWorldFetcher.Stored(worldPath == null ? curation : FamilyClusterFile.Load(worldPath));
        FamilyWorld world = FamilyWorld.FromSnapshot(snapshot);
        WithholdingRuleGrid grid = WithholdingLadder.RuleGrid(manifest, evidenceScope, domainScope);
        Directory.CreateDirectory(output);
        var results = FamilyWorldRuleStudy.Run(rows, curation, manifest.SpectrumComparisonRows, world, snapshot.Release, grid,
            log: message => Console.WriteLine(message + " " + DateTimeOffset.Now.ToString("HH:mm:ss", CultureInfo.InvariantCulture)));
        var utf8 = new UTF8Encoding(false);
        File.WriteAllText(Path.Combine(output, "world_rules.csv"), FamilyWorldRuleStudy.BuildCsv(results.Select(r => r.Row)), utf8);
        for (int i = 0; i < results.Count; i++)
            File.WriteAllText(Path.Combine(output, "family_world_errors_" + (i + 1).ToString("00", CultureInfo.InvariantCulture) + "_"
                + string.Concat(results[i].Row.Rule.Select(c => char.IsLetterOrDigit(c) ? c : '_')) + ".csv"), results[i].Analysis.Summary.BuildCsv(), utf8);
        string N(double? value) => value?.ToString("R", CultureInfo.InvariantCulture) ?? "n/a";
        File.WriteAllText(Path.Combine(output, "world_rules.txt"), string.Join("\r\n", new[]
        {
            "Project " + project, "SHA-256 " + before,
            "World " + (worldPath ?? "stored in the project") + ", UniProt " + snapshot.Release + ", content " + snapshot.ContentSha256,
            "HR1 minimum homology length " + grid.MinimumHomologyLength.ToString(CultureInfo.InvariantCulture) + " (" + grid.MinimumHomologyLengthSource + ")",
            "World minimum tag length " + results[0].Analysis.Pass.MinimumTagLength.ToString(CultureInfo.InvariantCulture),
            "World minimum identity " + results[0].Analysis.Pass.MinIdentity.ToString("R", CultureInfo.InvariantCulture),
            "World search Science " + System.Text.Json.JsonSerializer.Serialize(results[0].Analysis.Pass.Science),
            "Primary rule set " + grid.PrimaryKey, FamilyWorldRuleStudy.Note,
        }) + "\r\n", utf8);
        foreach (var (row, _) in results)
            Console.WriteLine((row.Primary ? "* " : "  ") + row.Rule + ": known pairs " + row.KnownPairs.ToString(CultureInfo.InvariantCulture)
                + ", landed " + row.KnownLanded.ToString(CultureInfo.InvariantCulture) + ", right " + row.KnownRight.ToString(CultureInfo.InvariantCulture)
                + ", right rate " + N(row.RightRate) + "; decoy " + N(row.DecoyEnvelope) + " of credited " + N(row.CreditedEnvelope) + " (" + N(row.DecoyRate) + "; " + row.DecoyRateStatus + ")");
        FamilyWorldRuleRow hr1 = results.Single(r => r.Row.Rule == "HR1").Row, primary = results.Single(r => r.Row.Primary).Row;
        Console.WriteLine("KA_BEFORE (HR1) right rate " + N(hr1.RightRate) + "; KA_AFTER (" + primary.Rule + ") right rate " + N(primary.RightRate));
        Console.WriteLine(FamilyWorldRuleStudy.Note);
        if (TestFileHash.Upper(project) != before) throw new InvalidOperationException("The project changed during the world rules study.");
        Console.WriteLine("Output: " + output);
        return 0;
    }

    /// <summary>WORLD-RULES known answers on a synthetic world: the ladder's ten rule sets with the primary marked; the known
    /// answers (one right, one wrong) the same under every rule; HR1 moving a short homology credit into the residual, Rule B
    /// all-routes moving a short-window de novo credit there, where the world credits it; Rule A without positions changing
    /// nothing; the default rule equal to the plain analysis; the CSV invariant under pt-BR.</summary>
    private static void WorldRulesTests()
    {
        Section("WORLD-RULES family-world analysis under every named rule set");
        const string alpha = "MKTAYIAKQRQISFVKSHFSRQLEERLGLIEVQAPILSRVGDGTQDNLSGAEKAVQVKVKALPDAQFEVVHSLAKWKRQTLGQHDFSAGEGLYTHMKALRPDEDRLSPLHSVYVDQWDWERVMGDGERQFSTLKSTVEAIWAGIKATEAAVSEEFGLAPFLPDQIHFVHSQELLSRYPDLDAKGRERAIAKDLGAVFLVGIGGKLSDGHRHDVRAPDYDDWETPA";
        const string beta = "GSHMNEQLRASTWCYPKGDVLAEFRHNWTCQPSVDGKLMYETRHAFNSQWGCVPLDKTRENYMWAHGSFIQKDLVCRTEPGYWNHQAMSFDVKLRETCGYPANWHQ";
        // A world-only alpha segment: its 9-residue tag differs from the sample protein's copy at one residue (8 of 9).
        const string worldTag = "YWCNHKTMF", sampleCopy = "YWCNHRTMF";
        const string shortPeptide = "PPAPQQ"; // 5 of 6 like the sample's PPPPQQ: homology only
        static ProteinEvidence Family(string family) => new() { Family = family };
        var worldFile = new FamilyClusterFile();
        worldFile.MyExtendedFastaItems.Add(new() { SequenceIdentifier = "sp|P10001|ALPHA_ONE", Description = "Alpha OS=One OX=111", Sequence = alpha, Evidence = Family("alpha family") });
        worldFile.MyExtendedFastaItems.Add(new() { SequenceIdentifier = "sp|P10002|BETA_ONE", Description = "Beta OS=One OX=111", Sequence = beta, Evidence = Family("beta family") });
        worldFile.MyExtendedFastaItems.Add(new() { SequenceIdentifier = "sp|P10003|ALPHA_TWO", Description = "Alpha OS=Two OX=222", Sequence = "WWWW" + alpha.Substring(20, 60) + "WWWW", Evidence = Family("alpha family") });
        worldFile.MyExtendedFastaItems.Add(new() { SequenceIdentifier = "sp|P10005|ALPHA_THREE", Description = "Alpha OS=Two OX=222", Sequence = "GGGGLKDR" + worldTag + "RDKLGGGG", Evidence = Family("alpha family") });
        FamilyWorld world = FamilyWorld.Build(FamilyWorld.Collect(worldFile), new[] { "alpha family" });

        var curation = new FamilyClusterFile();
        curation.MyExtendedFastaItems.Add(new() { SequenceIdentifier = "sp|S00001|SAMP_ONE", Description = "Sample OS=One OX=111",
            Sequence = "MHHHHHHWWWWKRRRRMMMMNNNNKPPPPQQQQSSSSTTTTKEEEE" + sampleCopy + "EEEEK", UserID = 7 });
        curation.MyExtendedFastaItems.Add(new() { SequenceIdentifier = "sp|S00002|ALPHA_SAMPLE", Description = "Alpha OS=One OX=111", Sequence = alpha, Evidence = Family("alpha family"), UserID = 1 });
        curation.MyExtendedFastaItems.Add(new() { SequenceIdentifier = "sp|S00003|BETA_SAMPLE", Description = "Beta OS=One OX=111", Sequence = beta, Evidence = Family("beta family"), UserID = 2 });
        int scan = 0;
        QuantRow Row(string side, string sequence, double m0, double envelope) => new()
        {
            Side = side, Run = "r1", Scan = ++scan, Charge = 2, Sequence = sequence,
            PrecursorMz = Math.Round(500.0 + scan * 1e-3, 5), IsotopeAreas = new[] { m0, 0.0, 0.0, 0.0 }, EnvelopeSum = envelope,
        };
        var rows = new List<QuantRow>
        {
            Row(NativeQuantFractions.SideIdentified, alpha.Substring(30, 12), 10, 30),
            Row(NativeQuantFractions.SideDeNovo, "RRRRMMMMNNNNK", 4, 9), // exact in the sample under every rule
            Row(NativeQuantFractions.SideDeNovo, shortPeptide, 5, 11),
            Row(NativeQuantFractions.SideDeNovo, worldTag, 6, 13),
        };
        SpectrumComparisonRow Spectrum(string identified, string peaks) => new()
            { PatternLabCleanSequence = identified, PeaksDeNovoCleanSequence = peaks, PeaksDeNovoAccepted = true };
        var spectra = new List<SpectrumComparisonRow>
        {
            Spectrum(alpha.Substring(30, 12), alpha.Substring(30, 12)), // alpha through the other species: right
            Spectrum(beta.Substring(20, 12), alpha.Substring(50, 12)),  // credited alpha, truly beta: wrong
        };

        var grid = WithholdingLadder.RuleGrid(new QuantManifest(), HomologyShortWindowEvidenceScope.IdentifiedOnly, SharedDomainAttributionScope.Off);
        string unchanged = System.Text.Json.JsonSerializer.Serialize(new { rows, spectra, Curation = curation.ToJsonText() });
        var results = FamilyWorldRuleStudy.Run(rows, curation, spectra, world, "fixture", grid);
        FamilyWorldRuleRow R(string rule) => results.Single(r => r.Row.Rule == rule).Row;
        string[] keys = { "old", "HR1", "HR1+A", "HR1+A identified-only", "HR1+B identified-only", "HR1+B all-routes", "HR1+A+B identified-only",
            "HR1+A(identified-only)+B all-routes", "HR1+A(all-routes)+B identified-only", "HR1+A+B all-routes" };
        Check("WORLD-RULES runs the ladder's ten rule sets in its order, the primary (Rule A Off, B identified-only) marked and recorded as Off",
            results.Select(r => r.Row.Rule).SequenceEqual(keys) && results.Count(r => r.Row.Primary) == 1 && R("HR1+B identified-only").Primary
            && grid.Rules.Single(r => r.Key == grid.PrimaryKey).Options.SharedDomainAttributionScope == SharedDomainAttributionScope.Off
            && R("HR1+B identified-only").RuleA == "Off" && R("HR1+B identified-only").RuleB == "IdentifiedOnly" && R("HR1+A").RuleA == "AllRoutes"
            && R("old").MinimumHomologyLength == null && R("HR1").MinimumHomologyLength == grid.MinimumHomologyLength,
            string.Join(" | ", results.Select(r => r.Row.Rule + (r.Row.Primary ? "*" : ""))));
        Check("WORLD-RULES known answers: two pairs, both landed, one right, right rate 1/2, the same under every rule set",
            results.All(r => r.Row.KnownPairs == 2 && r.Row.KnownLanded == 2 && r.Row.KnownRight == 1 && r.Row.RightRate == 0.5
                && r.Row.KnownOutcomes == R("old").KnownOutcomes),
            string.Join(" | ", results.Select(r => r.Row.Rule + " " + r.Row.KnownPairs + "/" + r.Row.KnownLanded + "/" + r.Row.KnownRight)));
        Check("WORLD-RULES HR1 moves the short homology-only credit into the residual (too short for the world) and credits nothing more",
            R("HR1").ResidualEnvelope > R("old").ResidualEnvelope && R("HR1").CreditedEnvelope == R("old").CreditedEnvelope,
            R("old").ResidualEnvelope + " -> " + R("HR1").ResidualEnvelope);
        Check("WORLD-RULES Rule B all-routes moves the 8-of-9 de novo credit into the residual, where the world credits it to alpha",
            R("HR1+B all-routes").CreditedEnvelope > R("HR1+B identified-only").CreditedEnvelope
            && R("HR1+B all-routes").ResidualEnvelope > R("HR1+B identified-only").ResidualEnvelope
            && R("HR1+B identified-only").CreditedEnvelope == R("HR1").CreditedEnvelope,
            R("HR1+B identified-only").CreditedEnvelope + " -> " + R("HR1+B all-routes").CreditedEnvelope);
        bool Same(FamilyWorldRuleRow a, FamilyWorldRuleRow b) => a.ResidualEnvelope == b.ResidualEnvelope && a.CreditedEnvelope == b.CreditedEnvelope
            && a.DecoyEnvelope == b.DecoyEnvelope && a.KnownRight == b.KnownRight;
        Check("WORLD-RULES Rule A without stored positions changes nothing beside its rule set without A",
            Same(R("HR1+A"), R("HR1")) && Same(R("HR1+A identified-only"), R("HR1")) && Same(R("HR1+A+B identified-only"), R("HR1+B identified-only"))
            && Same(R("HR1+A+B all-routes"), R("HR1+B all-routes")));
        var plain = FamilyWorldAnalysis.Run(rows, curation, spectra, world, "fixture");
        Check("WORLD-RULES the old rule set equals the plain analysis on the stored (absent) mapping",
            plain.Summary.ResidualEnvelope == R("old").ResidualEnvelope && plain.KnownAnswers.Count(a => a.IsKnown && a.Right) == R("old").KnownRight);
        string csv = FamilyWorldRuleStudy.BuildCsv(results.Select(r => r.Row));
        var culture = CultureInfo.CurrentCulture;
        string brazil;
        try { CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("pt-BR"); brazil = FamilyWorldRuleStudy.BuildCsv(results.Select(r => r.Row)); }
        finally { CultureInfo.CurrentCulture = culture; }
        string[] lines = csv.TrimEnd('\n').Split('\n');
        Check("WORLD-RULES CSV: header, ten rows, the primary marked, right rate 0.5 and byte-identical under pt-BR",
            lines.Length == 11 && lines[0].StartsWith("rule,primary,minimum_homology_length,rule_a,rule_b,known_pairs", StringComparison.Ordinal)
            && lines.Count(l => l.Split(',')[1] == "yes") == 1 && lines.Skip(1).All(l => l.Split(',')[8] == "0.5") && brazil == csv, lines[0]);
        Check("WORLD-RULES refuses an incomplete command line or an unknown option",
            Throws<ArgumentException>(() => WorldRulesCommand(new[] { "--world-rules", "project.fqproj" }))
            && Throws<ArgumentException>(() => WorldRulesCommand(new[] { "--world-rules", "p.fqproj", "out", "--scope" }))
            && Throws<ArgumentException>(() => WorldRulesCommand(new[] { "--world-rules", "p.fqproj", "out", "--shared-domain-attribution-scope", "Sometimes" })));
        var decoyRows = rows.Append(Row(NativeQuantFractions.SideDeNovo, new string(worldTag.Reverse().ToArray()), 1000, 1000)).ToArray();
        var decoyResults = FamilyWorldRuleStudy.Run(decoyRows, curation, spectra, world, "fixture", grid);
        var unsupported = decoyResults.Where(r => r.Row.CreditedEnvelope > 0 && r.Row.DecoyEnvelope > r.Row.CreditedEnvelope).ToArray();
        Check("WORLD-RULES decoy signal above credited signal is unavailable as in the product", unsupported.Length > 0
            && unsupported.All(r => r.Row.DecoyRate == null && r.Row.DecoyRateStatus == FamilyWorldDecoyRates.DecoyExceedsCredited),
            string.Join("; ", unsupported.Select(r => r.Row.Rule + "=" + r.Row.DecoyRate)));
        Check("WORLD-RULES CSV retains raw decoy signal and states why its rate is unavailable", FamilyWorldRuleStudy.BuildCsv(unsupported.Select(r => r.Row))
            .Contains("\"" + FamilyWorldDecoyRates.DecoyExceedsCredited + "\"", StringComparison.Ordinal));
        var science = new HomologyScienceOptions { QueryRole = HomologyQueryRole.DeNovo, ScoreTier = new() { Enabled = true, MaximumPamScoreDrop = 0 } };
        var stored = new QuantManifest { FamilyMapping = FamilyEnvelopeQuant.ProvenanceForScience(curation, .8, science) };
        var scienceGrid = WithholdingLadder.RuleGrid(stored, domainScopeOverride: SharedDomainAttributionScope.Off);
        var scienceResults = FamilyWorldRuleStudy.Run(rows, curation, spectra, world, "fixture", scienceGrid);
        Check("WORLD-RULES world pass retains the project's constant Science options as Compute does", scienceResults.All(r =>
            r.Analysis.Pass.Science?.ScoreTier is { Enabled: true, MaximumPamScoreDrop: 0 }));
        Check("WORLD-RULES all named runs leave source rows, spectra and curation unchanged", unchanged
            == System.Text.Json.JsonSerializer.Serialize(new { rows, spectra, Curation = curation.ToJsonText() }));
    }
}
