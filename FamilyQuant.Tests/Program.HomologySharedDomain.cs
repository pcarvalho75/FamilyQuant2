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
        var provenance = FamilyEnvelopeQuant.ProvenanceForScience(file, .8, null, 7, enabled.SharedDomainAttribution, shared.SharedDomainAudit)!;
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
            .Any(t => t.FileName == "rule_position_coverage.csv") && WithholdingLadder.RuleSensitivityRows(ladder)
            .Select(r => r.Rule).Distinct().Order().SequenceEqual(new[] { "HR1", "HR1+A", "old" }.Order()));
    }
}
