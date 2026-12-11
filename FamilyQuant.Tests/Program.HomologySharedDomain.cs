using FamilyQuant.DeNovo;
using FamilyQuant.Evidence;
using FamilyQuant.Evidence.Positions;
using FamilyQuant.Homology;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace FamilyQuant.Tests;

internal static partial class Program
{
    [TestCommandTable]
    private static IEnumerable<TestCommand> HomologySharedDomainCommands() =>
    [
        new("--test-homology-shared-domain", 100, TestCommandPhase.Normalized, a => a is ["--test-homology-shared-domain"], (_, dir) =>
        {
            HomologySharedDomainTests(Path.Combine(dir, "homology-shared-domain"));
            Console.WriteLine($"===== {passed} passed, {failed} failed, {skipped} skipped =====");
            return failed == 0 ? 0 : 1;
        }),
    ];

    private const string LxQuery = "ACDEFGHLKM", LxWindow = "ACDEYGHLKM";
    private static FamilyClusterFile LxDomainFixture(int overlap = 5, bool shared = true, bool positions = true, bool exact = false)
    {
        string letters = "TTT" + (exact ? LxQuery : LxWindow) + "TTT";
        var target = new FastaItemExtended
        {
            SequenceIdentifier = "sp|P00101|WINDOW", Sequence = letters, UserID = 1,
            Evidence = new() { Accession = "P00101", Pfam = new() { new() { Accession = "PF-FIXTURE" } },
                Positions = positions ? new() { Accession = "P00101", SequenceLength = letters.Length,
                    SequenceSha256 = ProteinPositionFetcher.SequenceHash(letters),
                    Pfam = new() { new() { Accession = "PF-FIXTURE", Start = 4, End = 3 + overlap } },
                    DomainSource = new() { Provider = "InterPro/Pfam", Release = "fixture-release", RetrievedAtUtc = DateTimeOffset.UnixEpoch,
                        Responses = new() { new() { Url = "https://fixture.invalid/positions", Sha256 = "fixture" } } },
                } : null },
        };
        return new() { MyExtendedFastaItems = new()
        {
            target,
            new() { SequenceIdentifier = "sp|P00102|CARRIER", Sequence = "WWWWWWWWWWWWWWWW", UserID = 2,
                Evidence = new() { Accession = "P00102", Pfam = new() { new() { Accession = shared ? "PF-FIXTURE" : "PF-OTHER" } } } },
        } };
    }

    private static void HomologySharedDomainTests(string workDir)
    {
        Directory.CreateDirectory(workDir);
        var rows = new[] { new QuantRow { Side = NativeQuantFractions.SideIdentified, Sequence = LxQuery, Charge = 2,
            Run = "fixture", EnvelopeSum = 100, IsotopeAreas = new[] { 100.0 } },
            new QuantRow { Side = NativeQuantFractions.SideDeNovo, Sequence = LxQuery, Charge = 3,
                Run = "fixture", EnvelopeSum = 50, IsotopeAreas = new[] { 50.0 } } };
        var enabled = new HomologyOptions { MinimumHomologyLength = 7, SharedDomainAttribution = new() };
        PeptideFamilyAttribution Map(FamilyClusterFile file, HomologyOptions? options = null) =>
            FamilyEnvelopeQuant.BuildAttributionFromCuration(rows, file, options ?? enabled);
        var file = LxDomainFixture();
        string before = file.ToJsonText();
        var shared = Map(file);
        Check("LX1 A half-window overlap in a shared Pfam domain makes identified and de novo shared",
            shared.IdentifiedBySequence[LxQuery].SequenceEqual(new[] { 1, 2 }) && shared.DeNovoBySequence[LxQuery].SequenceEqual(new[] { 1, 2 }));
        Check("LX1 A single-family domain keeps the original family", Map(LxDomainFixture(shared: false)).IdentifiedBySequence[LxQuery].SequenceEqual(new[] { 1 }));
        Check("LX1 A below-half overlap keeps the original family", Map(LxDomainFixture(overlap: 4)).IdentifiedBySequence[LxQuery].SequenceEqual(new[] { 1 }));
        var absent = Map(LxDomainFixture(positions: false));
        Check("LX1 A no positions keeps the credit and counts the missing hits per family",
            absent.IdentifiedBySequence[LxQuery].SequenceEqual(new[] { 1 }) && absent.SharedDomainAudit is { NoPositionsTargetHits: 2 } audit
            && audit.NoPositionsByFamily.GetValueOrDefault(1) == 2);
        var stale = LxDomainFixture(); stale.MyExtendedFastaItems[0].Evidence!.Positions!.SequenceSha256 = "wrong-source";
        Check("LX1 A never uses positions from another source sequence", Map(stale).SharedDomainAudit?.NoPositionsTargetHits == 2);
        var exact = Map(LxDomainFixture(exact: true));
        Check("LX1 A exact containment is untouched", exact.IdentifiedBySequence[LxQuery].SequenceEqual(new[] { 1 })
            && exact.DeNovoBySequence[LxQuery].SequenceEqual(new[] { 1 }));
        var mixedExact = LxDomainFixture();
        mixedExact.MyExtendedFastaItems.Add(new() { SequenceIdentifier = "sp|P00103|EXACT", Sequence = "TTT" + LxQuery + "TTT", UserID = 1 });
        Check("LX1 A a retained exact relative protects its family's credit when another retained relative is homology-only",
            Map(mixedExact).DeNovoBySequence[LxQuery].SequenceEqual(new[] { 1 }));
        var legacy = Map(file, new HomologyOptions { MinimumHomologyLength = 7 });
        Check("LX1 A absent legacy option retains the old family reading", legacy.SharedDomainAudit == null
            && legacy.IdentifiedBySequence[LxQuery].SequenceEqual(new[] { 1 }));
        var table = FamilyEnvelopeQuant.BuildFromAttributedPeptides(FamilyEnvelopeQuant.AttributePeptides(FamilyEnvelopeQuant.PreparePeptides(rows), shared));
        Check("LX1 A shared domain keeps the measured base and removes singleton family credit", table.MeasuredTotalEnvelope == 150
            && table.SharedTotalEnvelopeReferenceCalibrated == 150 && table.Families.All(f => f.UniqueTotalEnvelopeReferenceCalibrated == 0));
        Check("LX1 A attribution changes no curation or stored position evidence", before == file.ToJsonText());
        var repeated = LxDomainFixture();
        repeated.MyExtendedFastaItems[0].Evidence!.Positions!.Pfam = new()
        {
            new() { Accession = "PF-FIXTURE", Start = 4, End = 6 },
            new() { Accession = "PF-FIXTURE", Start = 9, End = 11 },
        };
        Check("LX1 A separate repeated domain instances are not pooled to reach half a window", Map(repeated).IdentifiedBySequence[LxQuery].SequenceEqual(new[] { 1 }));
        var fragmented = LxDomainFixture();
        fragmented.MyExtendedFastaItems[0].Evidence!.Positions!.Pfam[0].Fragments = new()
        {
            new() { Start = 4, End = 6 }, new() { Start = 6, End = 7 },
        };
        Check("LX1 A overlapping fragments count covered residues once", Map(fragmented).IdentifiedBySequence[LxQuery].SequenceEqual(new[] { 1 }));
        fragmented.MyExtendedFastaItems[0].Evidence!.Positions!.Pfam[0].Fragments = new()
        {
            new() { Start = 4, End = 5 }, new() { Start = 8, End = 10 },
        };
        Check("LX1 A fragments of one instance can cover half without filling their gaps", Map(fragmented).IdentifiedBySequence[LxQuery].Count == 2);
        string cache = Path.Combine(workDir, "cache-" + Guid.NewGuid().ToString("N"));
        var seen = new List<bool>();
        CurationHomologyCache.GetOrSearch(rows, file, cache, new HomologyOptions { MinimumHomologyLength = 7 }, progress: seen.Add);
        CurationHomologyCache.GetOrSearch(rows, file, cache, enabled, progress: seen.Add);
        var warm = CurationHomologyCache.GetOrSearch(rows, file, cache, enabled, progress: seen.Add);
        Check("LX1 A cache separates legacy and enabled rules and reuses complete kept offsets", seen.SequenceEqual(new[] { false, false, true })
            && FamilyEnvelopeQuant.AttributeHits(warm, file).IdentifiedBySequence[LxQuery].Count == 2);
        var regrouped = FamilyClusterFile.FromJsonText(before); regrouped.MyExtendedFastaItems[1].UserID = 1;
        Check("LX1 A a cached protein hit is rejoined against current domain-family ownership", FamilyEnvelopeQuant.AttributeHits(warm, regrouped).IdentifiedBySequence[LxQuery].SequenceEqual(new[] { 1 }));
        var provenance = FamilyEnvelopeQuant.ProvenanceForScience(file, .8, null, 7,
            sharedDomainAttribution: enabled.SharedDomainAttribution, sharedDomainCoverage: shared.SharedDomainAudit)!;
        var manifest = new QuantManifest { FamilyMapping = provenance };
        FamilyCompositionStudy.StoreRunShares(manifest, FamilyEnvelopeQuant.AttributePeptides(FamilyEnvelopeQuant.PreparePeptides(rows), shared));
        string project = Path.Combine(workDir, "provenance-" + Guid.NewGuid().ToString("N") + ".fqproj");
        ProjectStore.WriteFqproj(project, file, rows, manifest);
        var read = ProjectStore.ReadFqproj(project);
        var restored = HomologyDefaults.ForStoredMapping(read.manifest.FamilyMapping);
        Check("LX1 A project reopens with version, half-overlap gate and position-source coverage", restored.SharedDomainAttribution is
            { MinimumOverlapFraction: .5, Version: SharedDomainAttributionOptions.CurrentVersion }
            && read.manifest.FamilyMapping!.SharedDomainCoverage is { HomologyTargetHits: 2, NoPositionsTargetHits: 0, DistinctHomologyTargets: 1 } coverage
            && coverage.PositionSources.Single().Source?.Release == "fixture-release" && read.manifest.FamilyMapping.Method.Contains("50%", StringComparison.Ordinal));
        Check("LX1 A a legacy mapping omits the rule and remains disabled on reopen", HomologyDefaults.ForStoredMapping(new FamilyMappingProvenance()).SharedDomainAttribution == null
            && !JsonSerializer.Serialize(new FamilyMappingProvenance()).Contains("SharedDomainAttribution", StringComparison.Ordinal));
        Check("LX1 A current stored assignments accept their original domain context", FamilyStudyMembership.Problem(read.fcf, read.manifest) == null);
        read.fcf.MyExtendedFastaItems[0].Evidence!.Positions!.Pfam[0].End--;
        Check("LX1 A changed positions cannot silently reuse old family studies", FamilyStudyMembership.Problem(read.fcf, read.manifest)?.Contains("domain positions", StringComparison.Ordinal) == true);
        string studyOutput = Path.Combine(workDir, "study-" + Guid.NewGuid().ToString("N"));
        string projectHash = FileFingerprint.Sha256(project);
        RunHomologyRuleStudy(new[] { "--homology-rule-study", project, studyOutput });
        using var studyJson = JsonDocument.Parse(File.ReadAllText(Path.Combine(studyOutput, "summary.json")));
        Check("LX1 A native study reports controlled family-share and shared-credit changes", studyJson.RootElement.GetProperty("LargestAbsoluteChangePoints").GetDouble() == 100
            && studyJson.RootElement.GetProperty("Runs")[1].GetProperty("MovedToSharedRepresentatives").GetInt32() == 2
            && File.Exists(Path.Combine(studyOutput, "homology_rule_position_sources.csv")) && File.Exists(Path.Combine(studyOutput, "homology_rule_study.xlsx")));
        Check("LX1 A native comparison preserves the source and its project copy", FileFingerprint.Sha256(project) == projectHash
            && FileFingerprint.Sha256(Path.Combine(studyOutput, "source-copy.fqproj")) == projectHash);
        var withheld = LxDomainFixture(exact: true);
        withheld.MyExtendedFastaItems[0].Description = "OS=Alphus first OX=1001";
        var rescue = withheld.MyExtendedFastaItems[1];
        rescue.Description = "OS=Betus second OX=2001"; rescue.Sequence = "TTT" + LxWindow + "TTT";
        rescue.Evidence = FamilyClusterFile.FromJsonText(LxDomainFixture().ToJsonText()).MyExtendedFastaItems[0].Evidence;
        rescue.Evidence!.Accession = "P00102"; rescue.Evidence.Positions!.Accession = "P00102";
        var plan = WithholdingLadder.Plan(withheld, 1001, null, "synthetic");
        var ladder = WithholdingLadder.Run(rows.Take(1).ToArray(), new(), withheld, plan);
        var hr1 = WithholdingLadder.RuleResults(ladder).Single(r => r.RuleKey == "HR1");
        var aOnly = WithholdingLadder.RuleResults(ladder).Single(r => r.RuleKey == "HR1+A");
        Check("LX1 A withheld-target homology rescue uses the same full-curation shared-domain rule",
            hr1.Leak.Single(c => c.Step == 1 && c.FromFamily == 1 && c.ToFamily == 2).Signal == 100
            && aOnly.Leak.Single(c => c.Step == 1 && c.FromFamily == 1 && c.To == WithholdingDestination.Shared).Signal == 100);
        Check("LX1 A ladder exports named rules, position coverage and source receipts", WithholdingLadder.Tables(ladder)
            .Any(t => t.FileName == "rule_position_coverage.csv") && new[] { "HR1", "HR1+A", "old" }
                .All(rule => WithholdingLadder.RuleSensitivityRows(ladder).Any(r => r.Rule == rule)));
        Check("LX1 imported leak detail names every compared rule without relabeling A as HR1", new[] { "HR1", "HR1+A", "old" }
            .All(rule => WithholdingLadder.Tables(ladder).Single(t => t.FileName == "leak_detail.csv").Rows.Any(r => r[3] == rule)));
        var configuredB = new HomologyShortWindowEvidenceOptions { Form = HomologyShortWindowEvidenceForm.ShortWindowIdentity, Minimum = .95 };
        var transitionStudy = HomologyRuleStudy.Run(file, rows,
            new QuantManifest { FamilyMapping = FamilyEnvelopeQuant.ProvenanceForScience(file, .8, null, 7, configuredB) },
            Path.Combine(workDir, "transitions-" + Guid.NewGuid().ToString("N")));
        HomologyRuleStudyTransition Transition(string beforeRule, string afterRule) =>
            transitionStudy.Transitions.Single(t => t.BeforeRule == beforeRule && t.AfterRule == afterRule);
        Check("LX1 native incremental counts distinguish both independent scope effects",
            transitionStudy.Transitions.Count == 12
            && Transition("HR1", "HR1+A") is { MovedToSharedRepresentatives: 2, MovedToSharedSignal: 150 }
            && Transition("HR1", "HR1+A identified-only") is { MovedToSharedRepresentatives: 1, MovedToSharedSignal: 100 }
            && Transition("HR1+A identified-only", "HR1+A+B identified-only") is { BecameUnattributedRepresentatives: 1, BecameUnattributedSignal: 100 }
            && Transition("HR1+B identified-only", "HR1+A+B identified-only").RepresentativesChanged == 0
            && Transition("HR1+B identified-only", "HR1+A(all-routes)+B identified-only") is { MovedToSharedRepresentatives: 1, MovedToSharedSignal: 50 }
            && Transition("HR1+B all-routes", "HR1+A+B all-routes").RepresentativesChanged == 0
            && HomologyRuleStudy.Tables(transitionStudy).Any(t => t.FileName == "homology_rule_step_changes.csv"));
        var combinedManifest = new QuantManifest { FamilyMapping = FamilyEnvelopeQuant.ProvenanceForScience(withheld, .8, null, 7, configuredB) };
        var combinedLadder = WithholdingLadder.Run(rows.Take(1).ToArray(), combinedManifest, withheld, plan);
        string[] scopeRules = { "old", "HR1", "HR1+A", "HR1+A identified-only", "HR1+B identified-only", "HR1+B all-routes",
            "HR1+A+B identified-only", "HR1+A(identified-only)+B all-routes", "HR1+A(all-routes)+B identified-only", "HR1+A+B all-routes" };
        Check("LX1 combined study runs all independent rule and scope controls", scopeRules
            .All(rule => WithholdingLadder.RuleResults(combinedLadder).Any(r => r.RuleKey == rule))
            && combinedLadder.Leak.Single(c => c.Step == 1 && c.FromFamily == 1 && c.To == WithholdingDestination.Unattributed).Signal == 100);
        var both = FamilyEnvelopeQuant.ProvenanceForScience(file, .8, null, 7, configuredB, enabled.SharedDomainAttribution, shared.SharedDomainAudit)!;
        Check("LX1 both recorded rules survive replay and method validation", HomologyDefaults.ForStoredMapping(both) is
            { SharedDomainAttribution: not null, ShortWindowEvidence.Minimum: .95 }
            && both.Method == FamilyEnvelopeQuant.AttributionMethodForMapping(both));
        string combinedCaption = WithholdingLadder.LeakCaption(combinedLadder,
            new WithholdingFigureUnits(Array.Empty<WithholdingFigureUnit>(), new HashSet<int> { 1, 2 }, "fixture"),
            _ => new[] { 0, 1, 2, 3 }, f => "F" + f);
        var fullByRule = WithholdingLadder.Tables(combinedLadder).Single(t => t.FileName == "rule_full_database_by_rule.csv");
        var sensitivity = WithholdingLadder.Tables(combinedLadder).Single(t => t.FileName == "rule_sensitivity.csv");
        Check("LX1 and RA-DEF captions name the Off primary rule and B's actual minimum while S7 retains every named rule",
            combinedCaption.Contains(combinedLadder.RuleKey, StringComparison.Ordinal) && combinedLadder.RuleKey.StartsWith("HR1+B ", StringComparison.Ordinal)
            && combinedCaption.Contains("Rule B", StringComparison.Ordinal) && combinedCaption.Contains("0.95", StringComparison.Ordinal)
            && !combinedLadder.RuleKey.Contains("+A", StringComparison.Ordinal) && !combinedCaption.Contains("Rule set: HR1+A", StringComparison.Ordinal)
            && scopeRules.All(rule => fullByRule.Rows.Any(r => r[0] == "HR1" && r[1] == rule) && sensitivity.Rows.Any(r => r[2] == rule)), combinedCaption);
        var strongBManifest = new QuantManifest { FamilyMapping = FamilyEnvelopeQuant.ProvenanceForScience(withheld, .8, null, 7,
            new HomologyShortWindowEvidenceOptions { Form = HomologyShortWindowEvidenceForm.ShortWindowIdentity, Minimum = .89 }) };
        var isolatedRules = WithholdingLadder.RuleResults(WithholdingLadder.Run(rows.Take(1).ToArray(), strongBManifest, withheld, plan));
        var bOnly = isolatedRules.Single(r => r.RuleKey == "HR1+B all-routes");
        Check("LX1 the B-only control keeps strong homology without silently applying A's shared-domain attribution",
            bOnly.AppliedOptions?.SharedDomainAttribution == null
            && bOnly.Leak.Single(c => c.Step == 1 && c.FromFamily == 1 && c.ToFamily == 2).Signal == 100
            && isolatedRules.Single(r => r.RuleKey == "HR1+A+B all-routes").Leak
                .Single(c => c.Step == 1 && c.FromFamily == 1 && c.To == WithholdingDestination.Shared).Signal == 100);
        var identifiedRescue = WithholdingLadder.RuleResults(combinedLadder).Single(r => r.RuleKey == "HR1+B identified-only");
        Check("LX1 identified-only B still gates the identified rescue that uses de novo experimental search settings",
            identifiedRescue.Leak.Single(c => c.Step == 1 && c.FromFamily == 1 && c.To == WithholdingDestination.Unattributed).Signal == 100);
        var selectedScope = WithholdingLadder.Run(rows.Take(1).ToArray(), combinedManifest, withheld, plan,
            shortWindowEvidenceScope: HomologyShortWindowEvidenceScope.IdentifiedOnly);
        Check("LX1 a ladder scope override selects its named primary while preserving all scope controls",
            selectedScope.RuleKey == "HR1+B identified-only" && WithholdingLadder.RuleResults(selectedScope).Count == 10);
        var frozenTables = WithholdingLadder.Tables(ladder);
        Check("LX1 frozen calibration exports complete curve rows and provenance without overflowing workbook cells",
            frozenTables.Single(t => t.FileName == "rule_calibration_curve.csv").Rows.Count == 6 * HomologyShortWindowEvidenceDefaults.Create()!.Calibration!.Curve.Count
            && frozenTables.All(t => t.Rows.All(row => row.All(cell => cell.Length <= 32767)))
            && WithholdingLadder.Workbook(ladder).Length > 0);
        var kqDatabase = HomologyDatabase.Build(new[] { ("target", "TTTACDEQGHLMNTTT") });
        var kq = new HomologyOptions { KQEquivalent = true, ShortWindowEvidence = new()
            { Form = HomologyShortWindowEvidenceForm.ShortWindowIdentity, Minimum = 1 } };
        var kqHit = HomologySearch.Search(new[] { "ACDEKGHLMN" }, kqDatabase, kq).Single();
        Check("LX1 B identity floor reads the actual reported window rather than the broader gate identity", kqHit.Hits.Count == 0);
        var units = new WithholdingFigureUnits(new[] { new WithholdingFigureUnit("user:1", "F1", "Fixture family", FamilyColours.Palette[0], new HashSet<int> { 1 }) },
            new HashSet<int>(), "synthetic");
        foreach (var size in new[] { Report.PublicationSize.SingleColumn, Report.PublicationSize.DoubleColumn })
        {
            var figure = Report.WithholdingLadderFigures.RuleComparison(hr1, aOnly, units, 1, size);
            var svg = System.Xml.Linq.XDocument.Parse(figure.BuildSvg());
            var text = svg.Descendants().Where(e => e.Name.LocalName == "text").ToArray();
            Check("PF2 before-after figure keeps cells and colour, adds D and uses plain rule titles " + size,
                text.Count(e => (string?)e.Attribute("data-profile") == "HR1") == 5
                && text.Count(e => (string?)e.Attribute("data-profile") == "HR1+A") == 5
                && text.Any(e => (string?)e.Attribute("fill") == FamilyColours.Palette[0])
                && text.Any(e => e.Value == "D") && text.Any(e => e.Value == "Before: minimum length 7")
                && text.Any(e => e.Value == "no short-window rule") && text.Any(e => e.Value == "After: minimum length 7")
                && text.Any(e => e.Value == "Rule A on all credits")
                && text.All(e => double.Parse((string)e.Attribute("font-size")!, System.Globalization.CultureInfo.InvariantCulture) >= figure.MinimumTextPoints));
            var fullLeak = text.Single(e => (string?)e.Attribute("data-profile") == "HR1" && (string?)e.Attribute("data-value") == "1");
            var zeroCell = text.First(e => (string?)e.Attribute("data-profile") == "HR1" && (string?)e.Attribute("data-value") == "0");
            Check("LX1 before-after fill scales encode zero as paper and full leak as warm colour " + size,
                (string?)fullLeak.ElementsBeforeSelf().Last(e => e.Name.LocalName == "path").Attribute("fill") == FamilyColours.PublicationLeakAccent
                && (string?)zeroCell.ElementsBeforeSelf().Last(e => e.Name.LocalName == "path").Attribute("fill") == FamilyColours.PublicationPaper);
            if (size == Report.PublicationSize.DoubleColumn)
                Report.PublicationFigureWriter.Write(figure, Path.Combine(workDir, "rule-before-after-175-" + Guid.NewGuid().ToString("N")));
        }
        // fix/LX1 (FQKnock review): the before/after map uses panel B's scales and numbers. One family leaks 25%, 0.7% and
        // 0.4% of its signal to other families in three runs' worth of rules: full warm accent at 25%, "1" and "< 1".
        WithholdingLadderResult Leaking(string key, double leak) => new()
        {
            RuleKey = key, Runs = new List<string> { "r1" },
            Plan = new WithholdingLadderPlan { Steps = { new WithholdingStep { Index = 0, Label = "Full database" }, new WithholdingStep { Index = 1, Label = "Species" } } },
            Families = new List<WithholdingFamily> { new() { FamilyUserId = 1, FullSignal = 1000 } },
            Leak = new List<WithholdingLeakCell>
            {
                new() { Step = 1, Run = "r1", FromFamily = 1, To = WithholdingDestination.Family(1), ToFamily = 1, BaseSignal = 1000, IdentifiedContained = 1000 * (1 - leak) },
                new() { Step = 1, Run = "r1", FromFamily = 1, To = WithholdingDestination.Family(2), ToFamily = 2, BaseSignal = 1000, IdentifiedHomology = 1000 * leak },
            },
        };
        foreach (var (leak, expected) in new[] { (.25, "25"), (.007, "1"), (.004, "< 1") })
        {
            var map = System.Xml.Linq.XDocument.Parse(Report.WithholdingLadderFigures.RuleComparison(Leaking("before", leak), Leaking("after", leak), units, 1,
                Report.PublicationSize.DoubleColumn).BuildSvg());
            // The "after" row's cells in column order: same, other, shared, unattributed, contaminants.
            var cell = map.Descendants().Where(e => e.Name.LocalName == "text" && (string?)e.Attribute("data-profile") == "after").ElementAt(1);
            string fill = (string)cell.ElementsBeforeSelf().Last(e => e.Name.LocalName == "path").Attribute("fill")!;
            Check("LX1 before-after leak cells use panel B's warm scale (full at 25%) and numbers: " + expected,
                cell.Value == expected && (leak < .25 || fill == FamilyColours.PublicationLeakAccent) && (leak >= .25 || fill != FamilyColours.PublicationLeakAccent),
                cell.Value + " " + fill);
        }
        var brightUnits = units with { Units = new[] { units.Units[0] with { Colour = FamilyColours.Palette[3] } } };
        foreach (var size in new[] { Report.PublicationSize.SingleColumn, Report.PublicationSize.DoubleColumn })
        {
            var comparison = Report.WithholdingLadderFigures.RuleComparison(Leaking("before", .25), Leaking("after", .25), brightUnits, 1, size);
            var contrast = Report.PublicationFigureGeometry.Check(comparison);
            Check("LX1 merged before-after labels and warm cells pass measured contrast and geometry " + size,
                contrast.IsValid && contrast.TextContrasts.Count > 0 && contrast.TextContrasts.All(pair => pair.Ratio >= 4.5),
                string.Join("\n", contrast.Lines));
        }
        var pooledUnits = units with { Others = new HashSet<int> { 2 } };
        foreach (var size in new[] { Report.PublicationSize.SingleColumn, Report.PublicationSize.DoubleColumn })
        {
            var figure = Report.WithholdingLadderFigures.RuleComparison(Leaking("before", .25), Leaking("after", .25), pooledUnits, 1, size);
            var pooledText = System.Xml.Linq.XDocument.Parse(figure.BuildSvg()).Descendants().First(e => e.Name.LocalName == "text" && e.Value == "other families (n = 1), pooled");
            Check("PF2 pooled comparison label has room and is not clipped " + size,
                double.Parse((string)pooledText.Attribute("x")!, System.Globalization.CultureInfo.InvariantCulture) >= 95
                && Report.PublicationFigureGeometry.Check(figure).IsValid);
        }
        string comparisonCaption = WithholdingLadder.RuleComparisonCaption(hr1, aOnly, 1);
        Check("PF2 comparison caption uses plain titles, stays within 1200 characters and points to S7",
            comparisonCaption.Length <= 1200 && comparisonCaption.Contains("Before: minimum length 7, no short-window rule", StringComparison.Ordinal)
            && comparisonCaption.Contains("After: minimum length 7, Rule A on all credits", StringComparison.Ordinal)
            && comparisonCaption.Contains("rule_position_sources.csv", StringComparison.Ordinal)
            && comparisonCaption.Contains("rule_definitions.csv", StringComparison.Ordinal)
            && !comparisonCaption.Contains("fixture-release", StringComparison.Ordinal), comparisonCaption);
        var oldResult = Leaking("old", 0);
        var featured = Leaking("HR1+B identified-only", 0);
        featured.MinimumHomologyLength = 7;
        featured.AppliedOptions = new HomologyOptions { MinimumHomologyLength = 7,
            ShortWindowEvidence = new HomologyShortWindowEvidenceOptions { Scope = HomologyShortWindowEvidenceScope.IdentifiedOnly } };
        string featuredSvg = Report.WithholdingLadderFigures.RuleComparison(oldResult, featured, units, 1, Report.PublicationSize.DoubleColumn).BuildSvg();
        Check("PF2 featured old and HR1 plus B identified-only titles explain the rules without keys",
            featuredSvg.Contains("Before: no minimum length", StringComparison.Ordinal)
            && featuredSvg.Contains("no short-window rule", StringComparison.Ordinal)
            && featuredSvg.Contains("After: minimum length 7", StringComparison.Ordinal)
            && featuredSvg.Contains("Rule B on identified credits", StringComparison.Ordinal)
            && !featuredSvg.Contains("Before: old", StringComparison.Ordinal) && !featuredSvg.Contains("After: HR1", StringComparison.Ordinal));
        string featuredLeakCaption = WithholdingLadder.LeakCaption(featured, units, step => Report.WithholdingLadderFigures.LeakColumns(featured, units, step), f => "F" + f);
        Check("PF2 leak caption names its rule set in the plain title words, with the key only as the rule-table row name (no supplement number), and no double spaces",
            featuredLeakCaption.Contains("Rule set: minimum length 7, Rule B on identified credits (window identity at least ", StringComparison.Ordinal)
            && featuredLeakCaption.Contains("; rule key \"HR1+B identified-only\"). ", StringComparison.Ordinal)
            && !featuredLeakCaption.Contains("S7", StringComparison.Ordinal)
            && !featuredLeakCaption.Contains("Rule set: HR1", StringComparison.Ordinal) && !featuredLeakCaption.Contains("  ", StringComparison.Ordinal)
            && featuredLeakCaption.Length <= 1200, featuredLeakCaption);
        HomologyStoredFallbackTests(workDir, rows.ToList());
        HomologyEvidenceScopeTests(workDir, file, rows);
        HomologyDomainScopeTests(workDir, file, rows);
    }

    private static void HomologyDomainScopeTests(string folder, FamilyClusterFile file, QuantRow[] rows)
    {
        var options = new HomologyOptions { MinimumHomologyLength = 7, SharedDomainAttribution = new() { Scope = HomologyShortWindowEvidenceScope.IdentifiedOnly } };
        var identified = FamilyEnvelopeQuant.BuildAttributionFromCuration(rows, file, options);
        var allOptions = options.Clone(); allOptions.SharedDomainAttribution = options.SharedDomainAttribution.WithScope(HomologyShortWindowEvidenceScope.AllRoutes);
        var all = FamilyEnvelopeQuant.BuildAttributionFromCuration(rows, file, allOptions);
        Check("RA-DEF D170 new Compute records Rule A Off with no active rule", SharedDomainAttributionDefaults.DefaultScope.ToString() == "Off"
            && SharedDomainAttributionDefaults.Create() == null && HomologyDefaults.ForNewCompute().SharedDomainAttribution == null
            && HomologyDefaults.ForNewCompute().SharedDomainAttributionScope == SharedDomainAttributionScope.Off);
        Check("LX1 Rule A scope switches exactly the de novo shared-domain credit", identified.IdentifiedBySequence[LxQuery].Count == 2
            && identified.DeNovoBySequence[LxQuery].SequenceEqual(new[] { 1 }) && all.IdentifiedBySequence[LxQuery].Count == 2 && all.DeNovoBySequence[LxQuery].Count == 2);
        var current = FamilyEnvelopeQuant.BuildAttributionFromCuration(rows, file, HomologyDefaults.ForNewCompute());
        Check("RA-DEF D170 actual default leaves both routes outside Rule A", current.IdentifiedBySequence[LxQuery].SequenceEqual(new[] { 1 })
            && current.DeNovoBySequence[LxQuery].SequenceEqual(new[] { 1 }) && current.SharedDomainAudit == null);
        var missing = FamilyEnvelopeQuant.BuildAttributionFromCuration(rows, LxDomainFixture(positions: false), options);
        Check("LX1 A position coverage counts only routes where its scope is active", missing.SharedDomainAudit is { HomologyTargetHits: 1, NoPositionsTargetHits: 1 }
            && identified.SharedDomainAudit?.HomologyTargetHits == 1 && all.SharedDomainAudit?.HomologyTargetHits == 2);
        string cache = Path.Combine(folder, "domain-scope-cache-" + Guid.NewGuid().ToString("N")); var states = new List<bool>();
        CurationHomologyCache.GetOrSearch(rows, file, cache, options, progress: states.Add);
        CurationHomologyCache.GetOrSearch(rows, file, cache, allOptions, progress: states.Add);
        CurationHomologyCache.GetOrSearch(rows, file, cache, options, progress: states.Add);
        Check("LX1 A scope separates hit-cache entries", states.SequenceEqual(new[] { false, false, true }) && Directory.GetFiles(cache, "*.fqhits").Length == 2);
        var mapping = FamilyEnvelopeQuant.ProvenanceForScience(file, .8, null, 7, sharedDomainAttribution: options.SharedDomainAttribution,
            sharedDomainCoverage: identified.SharedDomainAudit)!;
        string path = Path.Combine(folder, "domain-scope-" + Guid.NewGuid().ToString("N") + ".fqproj");
        ProjectStore.WriteFqproj(path, file, rows, new QuantManifest { FamilyMapping = mapping });
        var restored = ProjectStore.ReadFqproj(path).manifest.FamilyMapping;
        Check("LX1 A scope and eligible coverage survive project provenance", HomologyDefaults.ForStoredMapping(restored).SharedDomainAttribution?.Scope == HomologyShortWindowEvidenceScope.IdentifiedOnly
            && restored?.SharedDomainCoverage?.HomologyTargetHits == 1 && restored.Method.Contains("scope identified-only", StringComparison.Ordinal));
        var historical = JsonSerializer.Deserialize<SharedDomainAttributionOptions>("{}")!;
        Check("LX1 historical unscoped A retains all-routes while absent A remains off", historical.Scope == HomologyShortWindowEvidenceScope.AllRoutes
            && HomologyDefaults.ForStoredMapping(new FamilyMappingProvenance()).SharedDomainAttribution == null);
        var defaultGrid = WithholdingLadder.RuleGrid(new QuantManifest());
        Check("RA-DEF D170 default grid selects Off while keeping all recorded alternatives", defaultGrid.PrimaryKey == "HR1+B identified-only"
            && defaultGrid.Rules.Single(r => r.Key == defaultGrid.PrimaryKey).Options.SharedDomainAttribution == null
            && defaultGrid.Rules.Single(r => r.Key == defaultGrid.PrimaryKey).Options.SharedDomainAttributionScope == SharedDomainAttributionScope.Off
            && defaultGrid.Rules.Count == 10);
        var offOptions = options.Clone(); SharedDomainAttributionScopes.Apply(offOptions, SharedDomainAttributionScope.Off);
        var unconfigured = options.Clone(); unconfigured.SharedDomainAttribution = null;
        var off = FamilyEnvelopeQuant.BuildAttributionFromCuration(rows, file, offOptions);
        var plain = FamilyEnvelopeQuant.BuildAttributionFromCuration(rows, file, unconfigured);
        Check("LXA-off credits and missing-position audit match an unconfigured rule", offOptions.SharedDomainAttribution == null
            && off.SharedDomainAudit == null && JsonSerializer.Serialize(off.IdentifiedBySequence) == JsonSerializer.Serialize(plain.IdentifiedBySequence)
            && JsonSerializer.Serialize(off.DeNovoBySequence) == JsonSerializer.Serialize(plain.DeNovoBySequence)
            && off.IdentifiedBySequence[LxQuery].SequenceEqual(new[] { 1 }) && off.DeNovoBySequence[LxQuery].SequenceEqual(new[] { 1 }));
        var offMapping = FamilyEnvelopeQuant.ProvenanceForScience(file, .8, null, 7,
            sharedDomainAttributionScope: offOptions.SharedDomainAttributionScope)!;
        string plainMapping = JsonSerializer.Serialize(FamilyEnvelopeQuant.ProvenanceForScience(file, .8, null, 7));
        var offJson = System.Text.Json.Nodes.JsonNode.Parse(JsonSerializer.Serialize(offMapping))!.AsObject();
        bool recorded = offJson.Remove("SharedDomainAttributionScope");
        Check("LXA-off mapping bytes differ from an unconfigured rule only by the explicit scope", recorded && offJson.ToJsonString() == plainMapping);
        string offPath = Path.Combine(folder, "domain-off.fqproj");
        ProjectStore.WriteFqproj(offPath, file, rows, new QuantManifest { FamilyMapping = offMapping });
        var reopened = HomologyDefaults.ForStoredMapping(ProjectStore.ReadFqproj(offPath).manifest.FamilyMapping);
        Check("LXA-off saved selection reopens and clones as Off", reopened.SharedDomainAttribution == null
            && reopened.SharedDomainAttributionScope == SharedDomainAttributionScope.Off
            && reopened.Clone().SharedDomainAttributionScope == SharedDomainAttributionScope.Off);
        string offCache = Path.Combine(folder, "off-cache-" + Guid.NewGuid().ToString("N")); var offStates = new List<bool>();
        CurationHomologyCache.GetOrSearch(rows, file, offCache, unconfigured, progress: offStates.Add);
        CurationHomologyCache.GetOrSearch(rows, file, offCache, offOptions, progress: offStates.Add);
        CurationHomologyCache.GetOrSearch(rows, file, offCache, reopened, progress: offStates.Add);
        Check("LXA-off cache records explicit Off separately and reuses it after reopen", offStates.SequenceEqual(new[] { false, false, true }));
        var backOn = offOptions.Clone(); SharedDomainAttributionScopes.Apply(backOn, SharedDomainAttributionScope.IdentifiedOnly);
        Check("LXA-off switching back to identified-only preserves the existing credits", backOn.SharedDomainAttributionScope == null
            && JsonSerializer.Serialize(FamilyEnvelopeQuant.BuildAttributionFromCuration(rows, file, backOn).IdentifiedBySequence)
                == JsonSerializer.Serialize(identified.IdentifiedBySequence)
            && SharedDomainAttributionScopes.Parse("oFf") == SharedDomainAttributionScope.Off
            && Throws<ArgumentException>(() => SharedDomainAttributionScopes.Parse("unknown")));
    }

    private static void HomologyEvidenceScopeTests(string folder, FamilyClusterFile file, QuantRow[] rows)
    {
        var rule = new HomologyShortWindowEvidenceOptions { Form = HomologyShortWindowEvidenceForm.ShortWindowIdentity, Minimum = .95,
            Scope = HomologyShortWindowEvidenceScope.IdentifiedOnly };
        var options = new HomologyOptions { MinimumHomologyLength = 7, ShortWindowEvidence = rule };
        var identified = FamilyEnvelopeQuant.BuildAttributionFromCuration(rows, file, options);
        var allOptions = options.Clone(); allOptions.ShortWindowEvidence = rule.WithScope(HomologyShortWindowEvidenceScope.AllRoutes);
        var all = FamilyEnvelopeQuant.BuildAttributionFromCuration(rows, file, allOptions);
        Check("LX1 identified-only scope changes identified credit and leaves de novo gates unchanged",
            identified.IdentifiedBySequence[LxQuery].Count == 0 && identified.DeNovoBySequence[LxQuery].SequenceEqual(new[] { 1 })
            && all.IdentifiedBySequence[LxQuery].Count == 0 && all.DeNovoBySequence[LxQuery].Count == 0);
        var database = HomologyDatabase.Build(file.MyExtendedFastaItems.Select(p => (p.SequenceIdentifier, p.Sequence)));
        var rescue = options.Clone(); rescue.CreditRoute = HomologyQueryRole.Identified;
        rescue.Science = new() { QueryRole = HomologyQueryRole.DeNovo, ScoreTier = new() { Enabled = true, MaximumPamScoreDrop = 0 } };
        Check("LX1 core acceptance distinguishes credit source from the experimental gate role",
            HomologySearch.Search(new[] { LxQuery }, database, options).Single().Hits.Count > 0
            && HomologySearch.Search(new[] { LxQuery }, database, rescue).Single().Hits.Count == 0);
        string cache = Path.Combine(folder, "scope-cache-" + Guid.NewGuid().ToString("N")); var states = new List<bool>();
        CurationHomologyCache.GetOrSearch(rows, file, cache, options, progress: states.Add);
        CurationHomologyCache.GetOrSearch(rows, file, cache, allOptions, progress: states.Add);
        CurationHomologyCache.GetOrSearch(rows, file, cache, options, progress: states.Add);
        Check("LX1 scope separates stored hit caches", states.SequenceEqual(new[] { false, false, true }) && Directory.GetFiles(cache, "*.fqhits").Length == 2);
        var recorded = HomologyShortWindowEvidenceDefaults.Create()!.WithScope(HomologyShortWindowEvidenceScope.IdentifiedOnly);
        var manifest = new QuantManifest { FamilyMapping = FamilyEnvelopeQuant.ProvenanceForScience(file, .8, null, 7, recorded) };
        string project = Path.Combine(folder, "scope-" + Guid.NewGuid().ToString("N") + ".fqproj");
        ProjectStore.WriteFqproj(project, file, rows, manifest);
        var restored = ProjectStore.ReadFqproj(project).manifest.FamilyMapping!;
        Check("LX1 project provenance preserves applied scope and the independently measured calibration scope",
            HomologyDefaults.ForStoredMapping(restored).ShortWindowEvidence is
                { Scope: HomologyShortWindowEvidenceScope.IdentifiedOnly, Calibration.Scope: HomologyShortWindowEvidenceScope.AllRoutes,
                    Calibration.AppliedScope: HomologyShortWindowEvidenceScope.IdentifiedOnly }
            && restored.Method.Contains("identified-only", StringComparison.Ordinal));
        var historical = JsonSerializer.Deserialize<HomologyShortWindowEvidenceOptions>("{\"Form\":1,\"Minimum\":0.95}")!;
        Check("LX1 legacy without B stays off and historical B without scope retains its original all-routes meaning",
            HomologyDefaults.ForStoredMapping(new FamilyMappingProvenance()).ShortWindowEvidence == null
            && historical.Scope == HomologyShortWindowEvidenceScope.AllRoutes);
        Check("LX1 new Compute defaults to the named identified-only scope",
            HomologyShortWindowEvidenceDefaults.DefaultScope == HomologyShortWindowEvidenceScope.IdentifiedOnly
            && HomologyDefaults.ForNewCompute().ShortWindowEvidence?.Scope == HomologyShortWindowEvidenceDefaults.DefaultScope);
        var weak = new FamilyClusterFile { MyExtendedFastaItems = new() { new()
            { SequenceIdentifier = "default-scope-target", Sequence = "TTTACDEYGHLNMTTT", UserID = 1 } } };
        var defaults = HomologyDefaults.ForNewCompute();
        var defaultCredits = FamilyEnvelopeQuant.BuildAttributionFromCuration(rows, weak, defaults);
        var alternative = defaults.Clone();
        alternative.ShortWindowEvidence = defaults.ShortWindowEvidence!.WithScope(HomologyShortWindowEvidenceScope.AllRoutes);
        var alternativeCredits = FamilyEnvelopeQuant.BuildAttributionFromCuration(rows, weak, alternative);
        Check("LX1 identified-only default gates weak identified homology while the recorded all-routes alternative also gates de novo",
            defaultCredits.IdentifiedBySequence[LxQuery].Count == 0 && defaultCredits.DeNovoBySequence[LxQuery].SequenceEqual(new[] { 1 })
            && alternativeCredits.IdentifiedBySequence[LxQuery].Count == 0 && alternativeCredits.DeNovoBySequence[LxQuery].Count == 0);
    }

    private static void HomologyStoredFallbackTests(string workDir, List<QuantRow> rows)
    {
        var file = LxDomainFixture();
        var manifest = new QuantManifest { DerivedMethod = NativeQuantFractions.Method, IsotopeCount = 1,
            FamilyMapping = FamilyEnvelopeQuant.ProvenanceForScience(file, .8, null, 11) };
        var proposal = new EvidenceTaskProposal { Provider = "UniProt", Release = "fixture",
            Clade = new() { TaxonId = 1, ScientificName = "Synthetic", Rank = "family" },
            SourceFingerprint = (string)typeof(EvidenceTaskDiscovery).GetMethod("SourceFingerprint",
                System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)!.Invoke(null, new object[] { file })! };
        var snapshot = new FamilyWorldSnapshot { Provider = "UniProt", Release = "fixture",
            Task = EvidenceTaskDiscovery.Confirm(file, proposal, new[] { "fixture" }), Families = new() { "source-fixture" },
            Entries = new() { new() { Accession = "P00999", Sequence = "WWWWWWWWWWWWWWWW", TaxonId = 3, LineageTaxonIds = new() { 1 },
                FromReviewedPanel = true, Evidence = new() { Reviewed = true, Family = "source-fixture" } } },
            Queries = new() { new() { Family = "source-fixture", Partition = "reviewed" }, new() { Family = "source-fixture", Partition = "clade" } },
        };
        snapshot.ContentSha256 = FamilyWorldFetcher.ContentHash(snapshot);
        file.EvidenceSource = new() { FamilyWorld = snapshot };
        var fromStored = FamilyWorldAnalysis.FromStoredWorld(rows, file, Array.Empty<SpectrumComparisonRow>(), manifest: manifest);
        Check("D158 stored-world analysis first pass honors the recorded homology minimum", fromStored.Summary.UnattributedIdentifiedEnvelope == 100
            && fromStored.Summary.ResidualEnvelope == 50);
        var world = FamilyWorld.FromSnapshot(snapshot);
        var pass = FamilyWorldPass.Run(rows, file, world, manifest: manifest);
        Check("D158 project-to-world pass honors the recorded homology minimum", pass.ResidualEnvelope == 50);
        EnsureApplication();
        var model = new AnalyticsViewModel(rows, manifest, file);
        Check("D158 Results without supplied attribution honors the stored mapping", model.Families?.UnattributedTotalEnvelopeReferenceCalibrated == 150);
        string current = Path.Combine(workDir, "recorded-figures-" + Guid.NewGuid().ToString("N"));
        string legacy = Path.Combine(workDir, "legacy-figures-" + Guid.NewGuid().ToString("N"));
        AnalyticsFigures.SaveFromProject(rows, manifest, file, current);
        AnalyticsFigures.SaveFromProject(rows, new QuantManifest { DerivedMethod = NativeQuantFractions.Method, IsotopeCount = 1 }, file, legacy);
        Check("D158 project-to-figure fallback uses recorded gates while legacy remains unchanged",
            !File.ReadAllBytes(Path.Combine(current, AnalyticsFigures.FamilyContributionFile))
                .SequenceEqual(File.ReadAllBytes(Path.Combine(legacy, AnalyticsFigures.FamilyContributionFile))));
    }
}
