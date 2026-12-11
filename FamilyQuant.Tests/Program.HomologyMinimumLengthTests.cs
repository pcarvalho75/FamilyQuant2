using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using FamilyQuant.DeNovo;

namespace FamilyQuant.Tests;

internal static partial class Program
{
    [TestCommandTable]
    private static IEnumerable<TestCommand> HomologyMinimumLengthTestCommands() =>
    [
        new("--test-homology-minimum-length", 100, TestCommandPhase.Normalized, args => args is ["--test-homology-minimum-length"], (_, workDir) =>
        {
            HomologyMinimumLengthTests(Path.Combine(workDir, "homology-minimum-length"));
            Console.WriteLine($"===== {passed} passed, {failed} failed, {skipped} skipped =====");
            return failed == 0 ? 0 : 1;
        }),
    ];

    // HR1 known answers. Every window is the peptide's own length; the identity gate is 0.80 by integer count.
    private const string HrL6 = "WHMYCD", HrL6h = "WHMYCE";          // contained in P1 only; P2's window is 5 of 6
    private const string HrL10 = "YHGSDWMKFT", HrL10h = "YHGSDWMKYT"; // contained in P1 only; P2's window is 9 of 10
    private const string HrB6 = "FRWNHY", HrB7 = "GFRWNHY";          // no protein contains them; P3 holds GFRWNHM: 5 of 6, 6 of 7
    private const string HrC6 = "DYWMEH";                            // six residues, contained in P4
    private const string HrD6 = "HWCYGM";                            // de novo, six residues; P5 holds HWCYGE: 5 of 6

    private static FamilyClusterFile HrCuration()
    {
        static FastaItemExtended Protein(string id, string os, int ox, int family, params string[] windows) => new()
        {
            SequenceIdentifier = id,
            Description = "Toxin OS=" + os + " OX=" + ox.ToString(System.Globalization.CultureInfo.InvariantCulture),
            Sequence = "MA" + string.Concat(windows.Select(w => w + "PPPPP")),
            UserID = family,
        };
        var targets = new List<FastaItemExtended>
        {
            Protein("sp|HR0001|P1", "Genusa speciesa", 1001, 1, HrL6, HrL10),
            Protein("sp|HR0002|P2", "Genusb speciesb", 3001, 1, HrL6h, HrL10h),
            Protein("sp|HR0003|P3", "Genusb speciesb", 3001, 2, "GFRWNHM"),
            Protein("sp|HR0004|P4", "Genusb speciesb", 3001, 3, HrC6),
            Protein("sp|HR0005|P5", "Genusb speciesb", 3001, 4, "HWCYGE"),
        };
        return new FamilyClusterFile
        {
            MyExtendedFastaItems = targets.Concat(targets.Select(t => new FastaItemExtended
            {
                SequenceIdentifier = SequenceLabels.DecoyPrefix + t.SequenceIdentifier, Description = t.Description,
                Sequence = new string(t.Sequence.Reverse().ToArray()), UserID = t.UserID,
            })).ToList(),
        };
    }

    private static List<QuantRow> HrRows()
    {
        var rows = new List<QuantRow>();
        int scan = 0;
        void Add(string side, string sequence, double signal)
        {
            foreach (string run in new[] { "hr_run_01.raw", "hr_run_02.raw" })
                rows.Add(new QuantRow
                {
                    Side = side, Run = run, Scan = ++scan, Charge = 2, PrecursorMz = 500 + scan, Sequence = sequence,
                    IsotopeAreas = new[] { signal * .6, signal * .4 }, EnvelopeSum = signal,
                });
        }
        string id = NativeQuantFractions.SideIdentified;
        Add(id, HrL6, 30); Add(id, HrL10, 70); Add(id, HrB6, 11); Add(id, HrB7, 13); Add(id, HrC6, 17);
        Add(NativeQuantFractions.SideDeNovo, HrD6, 19);
        return rows;
    }

    /// <summary>HR1 (D150): a credit by homology needs at least the minimum homology length, the de novo minimum
    /// length; exact containment always credits. Known answers on the main attribution, the ladder's withheld-target
    /// search, the hits cache and the stored mapping provenance.</summary>
    private static void HomologyMinimumLengthTests(string folder)
    {
        Section("HR1 one minimum length for every homology route (D150)");
        if (Directory.Exists(folder)) Directory.Delete(folder, true);
        Directory.CreateDirectory(folder);
        FamilyClusterFile curation = HrCuration();
        List<QuantRow> rows = HrRows();
        PeptideFamilyAttribution Attribution(int? minimum, string? cache = null)
        {
            var options = new Homology.HomologyOptions { MinimumHomologyLength = minimum };
            CurationHomologyHits hits = cache == null ? FamilyEnvelopeQuant.SearchCuration(rows, curation, options)
                : CurationHomologyCache.GetOrSearch(rows, curation, cache, options);
            return FamilyEnvelopeQuant.AttributeHits(hits, curation);
        }
        string Families(IReadOnlyDictionary<string, IReadOnlyList<int>> map, string peptide) =>
            map.TryGetValue(DeNovoReconciler.NormalizeSequence(peptide), out IReadOnlyList<int>? f) ? string.Join("+", f) : "missing";
        PeptideFamilyAttribution before = Attribution(null), after = Attribution(7);
        string Report(PeptideFamilyAttribution a) => string.Join("; ", new[] { HrB6, HrB7, HrC6, HrL6 }.Select(p => p + " " + Families(a.IdentifiedBySequence, p)))
            + "; de novo " + HrD6 + " " + Families(a.DeNovoBySequence, HrD6);
        Check("HR1 without a minimum, an identified peptide no protein contains is credited through its best homologous window",
            Families(before.IdentifiedBySequence, HrB6) == "2" && Families(before.IdentifiedBySequence, HrB7) == "2", Report(before));
        Check("HR1 at a minimum of 7, a six-residue identified peptide whose only homolog window is 5 of 6 is not rescued",
            Families(after.IdentifiedBySequence, HrB6) == "", Report(after));
        Check("HR1 at a minimum of 7, a seven-residue identified peptide with a 6 of 7 homolog window is still rescued",
            Families(after.IdentifiedBySequence, HrB7) == "2", Report(after));
        Check("HR1 exact containment credits whatever the length: six-residue peptides contained in a protein keep their family",
            Families(after.IdentifiedBySequence, HrC6) == "3" && Families(after.IdentifiedBySequence, HrL6) == "1"
            && Families(before.IdentifiedBySequence, HrC6) == "3", Report(after));
        Check("HR1 the same rule on the de novo side: a six-residue de novo peptide credits by homology only without the minimum",
            Families(before.DeNovoBySequence, HrD6) == "4" && Families(after.DeNovoBySequence, HrD6) == "", Report(before) + " | " + Report(after));

        // The hits cache keys the minimum: the same rows and proteins with and without it are two searches.
        string cache = Path.Combine(folder, "cache");
        PeptideFamilyAttribution cachedBefore = Attribution(null, cache), cachedAfter = Attribution(7, cache);
        PeptideFamilyAttribution cachedAgain = Attribution(7, cache);
        Check("HR1 the hits cache keeps the two rules apart",
            Families(cachedBefore.IdentifiedBySequence, HrB6) == "2" && Families(cachedAfter.IdentifiedBySequence, HrB6) == ""
            && Families(cachedAgain.IdentifiedBySequence, HrB6) == "" && Directory.GetFiles(cache, "*.fqhits").Length == 2,
            Directory.Exists(cache) ? Directory.GetFiles(cache).Length + " cache files" : "no cache");

        // Quantify records the minimum with the mapping; replays read it back; a project without it keeps the old rule.
        FamilyMappingProvenance? recorded = FamilyEnvelopeQuant.ProvenanceForScience(curation, .8, null, 7);
        FamilyMappingProvenance? legacy = FamilyEnvelopeQuant.ProvenanceForScience(curation, .8, null);
        Check("HR1 the stored mapping records the minimum and its method says so; replays read it; a mapping without it is unchanged",
            recorded?.MinimumHomologyLength == 7 && recorded.Method.Contains("shorter than 7 residues", StringComparison.Ordinal)
            && Homology.HomologyDefaults.ForStoredMapping(recorded).MinimumHomologyLength == 7
            && legacy?.MinimumHomologyLength == null && legacy?.Method == FamilyEnvelopeQuant.AttributionMethod
            && Homology.HomologyDefaults.ForStoredMapping(legacy).MinimumHomologyLength == null
            && Homology.HomologyDefaults.ForStoredMapping(null).MinimumHomologyLength == null,
            recorded?.Method ?? "no provenance");
        // HR1-fix: a sensitivity variant records the minimum its numbers used (FQRevK), and its numbers use it.
        var sensitivitySource = new QuantManifest
        {
            IsotopeCount = 6, MinPointsForQuant = 3, Ppm = 10, Ms1Tolerance = 2,
            PerRunTic = new() { ["hr_run_01.raw"] = 1000, ["hr_run_02.raw"] = 1000 },
            ScientificInputFingerprints = new() { ["raw"] = new string('B', 64) },
            FamilyMapping = recorded,
        };
        FamilySensitivityResult sensitivityStudy = FamilySensitivityStudy.Build(rows, sensitivitySource, curation);
        FamilySensitivityVariant variant = sensitivityStudy.Variants.Single();
        double? familyTwo = variant.Policies.Single(p => p.Policy == SharedPeptidePolicy.FamilyUnique).Families.SingleOrDefault(f => f.FamilyUserId == 2)?.Signal;
        Check("HR1 a sensitivity variant records the minimum homology length its numbers used, and the numbers use it",
            variant.Mapping?.MinimumHomologyLength == 7 && variant.Mapping.Method == recorded!.Method && familyTwo == 26,
            (variant.Mapping?.MinimumHomologyLength?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "none") + "; family 2 signal " + familyTwo);
        // HR1-fix: the spectrum table's re-join, when no current attribution can be reused, follows the recorded mapping:
        // with the stored score tier a de novo peptide contained in A and 9 of 10 like B is A's alone; without it, shared.
        var pair = new FamilyClusterFile { MyExtendedFastaItems = new List<FastaItemExtended>
        {
            new() { SequenceIdentifier = "sp|Q0RJ01|A", Sequence = "MAACDEFGHMNPPPPPP", UserID = 1 },
            new() { SequenceIdentifier = "sp|Q0RJ02|B", Sequence = "MAACDEFGHMNWPPPPP", UserID = 2 },
        } };
        var pairQuant = new List<QuantRow> { new() { Side = NativeQuantFractions.SideDeNovo, Run = "hr_run_01.raw", Scan = 1, Charge = 2, PrecursorMz = 600,
            Sequence = "ACDEFGHMNP", IsotopeAreas = new[] { 1.0 }, EnvelopeSum = 1 } };
        var tier = new Homology.HomologyScienceOptions { QueryRole = Homology.HomologyQueryRole.DeNovo,
            ScoreTier = new Homology.HomologyScoreTierOptions { Enabled = true, MaximumPamScoreDrop = 0 } };
        string Rejoined(FamilyMappingProvenance? mapping)
        {
            var spectra = new List<SpectrumComparisonRow> { new() { QuantSide = NativeQuantFractions.SideDeNovo, QuantSequence = "ACDEFGHMNP" } };
            string? note = ShellProjectOperations.RefreshSpectrumFamilies(spectra, new QuantManifest { FamilyMapping = mapping }, pair, pairQuant, () => null, null);
            return (note ?? "") + spectra[0].FamilyUserIds;
        }
        string tiered = Rejoined(FamilyEnvelopeQuant.ProvenanceForScience(pair, .8, tier, 7)), untiered = Rejoined(FamilyEnvelopeQuant.ProvenanceForScience(pair, .8, null, 7));
        Check("HR1 the spectrum re-join reads the recorded mapping: its score tier and minimum length, not the identity alone",
            tiered == "1" && untiered != "1" && untiered.Contains('2'), "tiered " + tiered + "; without the tier " + untiered);
        var manifestWithDeNovo = new QuantManifest { DeNovoScoreDistribution = new DeNovoScoreDistribution { MinLength = 9 } };
        Check("HR1 a project's stored de novo minimum length is the one the ladder reads when its mapping recorded none",
            Homology.HomologyDefaults.StoredDeNovoMinimumLength(manifestWithDeNovo) == 9
            && Homology.HomologyDefaults.StoredDeNovoMinimumLength(new QuantManifest()) == null);

        // The ladder's withheld-target route: P1 (species 1001) is withheld, so L6 and L10 are searched again with the
        // de novo options. L10 comes back through P2 (9 of 10) under both rules; L6 (5 of 6) only without the minimum.
        WithholdingLadderPlan plan = WithholdingLadder.Plan(curation, 1001, null, "offline");
        WithholdingLadderResult ladder = WithholdingLadder.Run(rows, new QuantManifest(), curation, plan);
        WithholdingLadderResult hr1Control = WithholdingLadder.RuleResults(ladder).Single(r => r.RuleKey == "HR1");
        WithholdingLeakCell? Cell(WithholdingLadderResult r, string to, int run) =>
            r.Leak.SingleOrDefault(c => c.Step == 1 && c.FromFamily == 1 && c.To == to && c.Run == r.Runs[run]);
        WithholdingLadderResult? old = ladder.WithoutMinimumLength;
        Check("HR1 ladder: at the species step the withheld six-residue peptide is unattributed with the minimum and rescued without it",
            hr1Control.MinimumHomologyLength == 7 && old != null
            && Cell(hr1Control, WithholdingDestination.Family(1), 0)?.IdentifiedHomology == 70 && Cell(hr1Control, WithholdingDestination.Unattributed, 0)?.Signal == 30
            && Cell(old, WithholdingDestination.Family(1), 0)?.IdentifiedHomology == 100 && Cell(old, WithholdingDestination.Unattributed, 0) == null,
            "with: " + Cell(hr1Control, WithholdingDestination.Family(1), 0)?.IdentifiedHomology + "/" + Cell(hr1Control, WithholdingDestination.Unattributed, 0)?.Signal
            + "; without: " + Cell(old!, WithholdingDestination.Family(1), 0)?.IdentifiedHomology);
        Check("HR1 ladder: the program default stands in when the project recorded no de novo minimum length, and says so",
            ladder.MinimumHomologyLengthSource.Contains("default", StringComparison.Ordinal) && ladder.Method.Contains("D150", StringComparison.Ordinal));
        var tables = WithholdingLadder.Tables(ladder);
        var sensitivity = tables.Single(t => t.FileName == "rule_sensitivity.csv");
        var full = WithholdingLadder.RuleFullDatabase(ladder);
        Check("HR1 ladder: the rule sensitivity table has both rules at every step, and the full-database check lists every part",
            plan.Steps.All(step => new[] { "old", "HR1", "HR1+A" }.All(rule => sensitivity.Rows.Count(r =>
                r[0] == step.Index.ToString(System.Globalization.CultureInfo.InvariantCulture) && r[2] == rule && r[4] == "") == 1))
            && sensitivity.Rows.Any(r => r[0] == "1" && r[2] == "HR1" && r[4] == "1")
            && full.Count > 0 && full.All(s => double.IsFinite(s.ChangePoints))
            && tables.Any(t => t.FileName == "rule_full_database.csv"),
            string.Join(" | ", sensitivity.Rows.Take(4).Select(r => string.Join(",", r))));
        // B6 is unattributed in the full database with the minimum and family 2 without it: the full-database shares move.
        WithholdingLadder.WithholdingRuleShare? b6 = full.FirstOrDefault(s => s.Family == 2 && s.Run == ladder.Runs[0]);
        Check("HR1 ladder: the full-database check measures the change the rule makes (family 2 loses the six-residue rescue)",
            b6 != null && b6.ChangePoints < 0 && Math.Abs(full[0].ChangePoints) >= Math.Abs(b6.ChangePoints),
            b6 == null ? "no family 2 row" : b6.Without + " -> " + b6.With);
    }
}
