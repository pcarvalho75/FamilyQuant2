using FamilyQuant.DeNovo;
using FamilyQuant.Homology;
using FamilyQuant.Report;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace FamilyQuant;

public sealed record HomologyRuleStudyShare(string Rule, int FamilyUserId, string Family, string Run,
    double BeforeSignal, double AfterSignal, double? BeforeShare, double? AfterShare)
{
    public double? ChangePoints => 100 * (AfterShare - BeforeShare);
}
public sealed record HomologyRuleStudyRun(string Rule, HomologyOptions Options, FamilyMappingProvenance? Mapping,
    int RepresentativesChanged, int MovedToSharedRepresentatives, double MovedToSharedSignal, int BecameUnattributedRepresentatives,
    double BecameUnattributedSignal, double MeasuredSignal);
public sealed record HomologyRuleStudyTransition(string BeforeRule, string AfterRule, int RepresentativesChanged,
    int MovedToSharedRepresentatives, double MovedToSharedSignal, int BecameUnattributedRepresentatives,
    double BecameUnattributedSignal);
public sealed class HomologyRuleStudyResult
{
    public string Method { get; init; } = "Stored measured representatives and current curation; no extraction or external inputs. "
        + "Before is HR1 with recorded identity/science and the recorded de novo minimum length (program default if absent). "
        + "Per-run family-unique shares divide by all measured PSM and de novo envelope signal, including shared/unattributed signal. "
        + "No-position counts refer to retained homology query/target opportunities; distinct proteins are also reported. Exact containment bypasses the rules.";
    public IReadOnlyList<HomologyRuleStudyRun> Runs { get; init; } = Array.Empty<HomologyRuleStudyRun>();
    public IReadOnlyList<HomologyRuleStudyShare> Shares { get; init; } = Array.Empty<HomologyRuleStudyShare>();
    public IReadOnlyList<HomologyRuleStudyTransition> Transitions { get; init; } = Array.Empty<HomologyRuleStudyTransition>();
    public double? LargestAbsoluteChangePoints => Shares.Select(s => s.ChangePoints is double p ? (double?)Math.Abs(p) : null).Max();
}

/// <summary>Native controlled before/after study on a saved test project. All input measurements stay fixed.</summary>
public static class HomologyRuleStudy
{
    public static HomologyRuleStudyResult Run(FamilyClusterFile file, IReadOnlyList<QuantRow> rows, QuantManifest manifest,
        string cacheDirectory, Action<string>? log = null)
    {
        if (rows.Count == 0) throw new InvalidOperationException("The rule study needs stored quantitation.");
        var baseline = HomologyDefaults.ForStoredMapping(manifest.FamilyMapping);
        baseline.MinimumHomologyLength ??= HomologyDefaults.StoredDeNovoMinimumLength(manifest) ?? new DeNovoFilterCriteria().MinLength;
        baseline.SharedDomainAttribution = null;
        baseline.SharedDomainAttributionScope = null;
        baseline.ShortWindowEvidence = null;
        var evidence = manifest.FamilyMapping?.ShortWindowEvidence?.Clone() ?? HomologyShortWindowEvidenceDefaults.Create();
        var options = WithholdingLadder.RuleProfiles(baseline, evidence).Select(p => (Name: p.Key, p.Options)).ToArray();
        var prepared = FamilyEnvelopeQuant.PreparePeptides(rows);
        var names = FamilyNaming.Names(file.MyExtendedFastaItems.Where(p => !SequenceLabels.IsDecoy(p.SequenceIdentifier)));
        var mapped = options.Select(rule =>
        {
            log?.Invoke("Full database: " + rule.Name);
            var hits = CurationHomologyCache.GetOrSearch(rows, file, cacheDirectory, rule.Options);
            var attribution = FamilyEnvelopeQuant.AttributeHits(hits, file);
            var peptides = FamilyEnvelopeQuant.AttributePeptides(prepared, attribution);
            return (rule.Name, rule.Options, Attribution: attribution, Peptides: peptides,
                Shares: FamilyCompositionStudy.BuildRunShares(peptides, manifest.PerRunTic.Keys, SharedPeptidePolicy.FamilyUnique, manifest.PerRunTic));
        }).ToArray();
        var before = mapped[0];
        var reads = new List<HomologyRuleStudyRun>(); var shares = new List<HomologyRuleStudyShare>();
        foreach (var after in mapped)
        {
            if (before.Peptides.Peptides.Count != after.Peptides.Peptides.Count) throw new InvalidOperationException("A rule changed the measured representatives.");
            var pairs = before.Peptides.Peptides.Zip(after.Peptides.Peptides).ToArray();
            if (pairs.Any(p => !ReferenceEquals(p.First.Peptide, p.Second.Peptide))) throw new InvalidOperationException("Representative order changed.");
            bool Changed((FamilyAttributedPeptide First, FamilyAttributedPeptide Second) p) => !p.First.FamilyUserIds.SequenceEqual(p.Second.FamilyUserIds);
            var moved = pairs.Where(p => p.First.FamilyUserIds.Count == 1 && p.Second.FamilyUserIds.Count > 1).ToArray();
            var lost = pairs.Where(p => p.First.FamilyUserIds.Count > 0 && p.Second.FamilyUserIds.Count == 0).ToArray();
            reads.Add(new(after.Name, after.Options, FamilyEnvelopeQuant.ProvenanceForScience(file, after.Options.MinIdentity,
                after.Options.Science, after.Options.MinimumHomologyLength, shortWindowEvidence: after.Options.ShortWindowEvidence,
                sharedDomainAttribution: after.Options.SharedDomainAttribution, sharedDomainCoverage: after.Attribution.SharedDomainAudit,
                sharedDomainAttributionScope: after.Options.SharedDomainAttributionScope),
                pairs.Count(Changed), moved.Length, moved.Sum(p => p.First.Peptide.EnvelopeSum), lost.Length,
                lost.Sum(p => p.First.Peptide.EnvelopeSum), after.Peptides.Peptides.Sum(p => p.Peptide.EnvelopeSum)));
            foreach (int family in before.Shares.Families.Select(f => f.FamilyUserId).Union(after.Shares.Families.Select(f => f.FamilyUserId)).Order())
                foreach (var run in before.Shares.Runs)
                {
                    var a = before.Shares.Families.FirstOrDefault(f => f.FamilyUserId == family)?.Runs.FirstOrDefault(r => r.Run == run.Run);
                    var b = after.Shares.Families.FirstOrDefault(f => f.FamilyUserId == family)?.Runs.FirstOrDefault(r => r.Run == run.Run);
                    double signalA = a?.Signal ?? 0, signalB = b?.Signal ?? 0;
                    shares.Add(new(after.Name, family, names.GetValueOrDefault(family) ?? family.ToString(CultureInfo.InvariantCulture), run.Run,
                        signalA, signalB, run.MeasuredSignal > 0 ? signalA / run.MeasuredSignal : null,
                        run.MeasuredSignal > 0 ? signalB / run.MeasuredSignal : null));
                }
        }
        var comparisons = new List<(int Before, int After)>();
        int Index(HomologyShortWindowEvidenceScope? a, HomologyShortWindowEvidenceScope? b) =>
            Array.FindIndex(mapped, p => p.Name == WithholdingLadder.EvidenceRuleKey(a, b));
        foreach (var a in new[] { HomologyShortWindowEvidenceScope.AllRoutes, HomologyShortWindowEvidenceScope.IdentifiedOnly })
            comparisons.Add((0, Index(a, null)));
        if (evidence != null)
            foreach (var b in new[] { HomologyShortWindowEvidenceScope.IdentifiedOnly, HomologyShortWindowEvidenceScope.AllRoutes })
            {
                comparisons.Add((0, Index(null, b)));
                foreach (var a in new[] { HomologyShortWindowEvidenceScope.IdentifiedOnly, HomologyShortWindowEvidenceScope.AllRoutes })
                {
                    comparisons.Add((Index(a, null), Index(a, b)));
                    comparisons.Add((Index(null, b), Index(a, b)));
                }
            }
        var transitions = comparisons.Select(pair =>
        {
            var a = mapped[pair.Before]; var b = mapped[pair.After];
            var pairs = a.Peptides.Peptides.Zip(b.Peptides.Peptides).ToArray();
            var moved = pairs.Where(p => p.First.FamilyUserIds.Count == 1 && p.Second.FamilyUserIds.Count > 1).ToArray();
            var lost = pairs.Where(p => p.First.FamilyUserIds.Count > 0 && p.Second.FamilyUserIds.Count == 0).ToArray();
            return new HomologyRuleStudyTransition(a.Name, b.Name,
                pairs.Count(p => !p.First.FamilyUserIds.SequenceEqual(p.Second.FamilyUserIds)),
                moved.Length, moved.Sum(p => p.First.Peptide.EnvelopeSum), lost.Length, lost.Sum(p => p.First.Peptide.EnvelopeSum));
        }).ToArray();
        return new() { Runs = reads, Shares = shares, Transitions = transitions };
    }

    public static IReadOnlyList<WithholdingLadder.ExportTable> Tables(HomologyRuleStudyResult result)
    {
        string N(int value) => value.ToString(CultureInfo.InvariantCulture);
        string R(double? value) => value?.ToString("R", CultureInfo.InvariantCulture) ?? "";
        var tables = new List<WithholdingLadder.ExportTable>
        {
            new("homology_rule_full_database.csv", "Full-database family shares", new[] { "rule", "family_user_id", "family", "run",
                "before_signal", "after_signal", "before_fraction_measured", "after_fraction_measured", "change_percentage_points" },
                result.Shares.Select(s => (IReadOnlyList<string>)new[] { s.Rule, N(s.FamilyUserId), s.Family, s.Run,
                    R(s.BeforeSignal), R(s.AfterSignal), R(s.BeforeShare), R(s.AfterShare), R(s.ChangePoints) }).ToArray()),
            new("homology_rule_counts.csv", "Rule credit changes", new[] { "rule", "representatives_changed", "moved_to_shared_representatives",
                "moved_to_shared_signal", "became_unattributed_representatives", "became_unattributed_signal", "measured_signal",
                "homology_target_opportunities", "no_positions_opportunities", "distinct_homology_targets", "distinct_targets_without_positions" },
                result.Runs.Select(r => (IReadOnlyList<string>)new[] { r.Rule, N(r.RepresentativesChanged), N(r.MovedToSharedRepresentatives),
                    R(r.MovedToSharedSignal), N(r.BecameUnattributedRepresentatives), R(r.BecameUnattributedSignal), R(r.MeasuredSignal),
                    r.Mapping?.SharedDomainCoverage is { } a ? N(a.HomologyTargetHits) : "",
                    r.Mapping?.SharedDomainCoverage is { } b ? N(b.NoPositionsTargetHits) : "",
                    r.Mapping?.SharedDomainCoverage is { } c ? N(c.DistinctHomologyTargets) : "",
                    r.Mapping?.SharedDomainCoverage is { } d ? N(d.DistinctTargetsWithoutPositions) : "" }).ToArray()),
        };
        var coverage = result.Runs.Where(r => r.Mapping?.SharedDomainCoverage != null).Select(r => (r.Rule, Audit: r.Mapping!.SharedDomainCoverage!)).ToArray();
        tables.Add(new("homology_rule_step_changes.csv", "Incremental rule credit changes", new[] { "before_rule", "after_rule", "representatives_changed",
            "moved_to_shared_representatives", "moved_to_shared_signal", "became_unattributed_representatives", "became_unattributed_signal" },
            result.Transitions.Select(t => (IReadOnlyList<string>)new[] { t.BeforeRule, t.AfterRule, N(t.RepresentativesChanged), N(t.MovedToSharedRepresentatives),
                R(t.MovedToSharedSignal), N(t.BecameUnattributedRepresentatives), R(t.BecameUnattributedSignal) }).ToArray()));
        tables.Add(new("homology_rule_position_sources.csv", "Position sources", new[] { "rule", "protein", "family_user_id", "status", "provider",
            "release", "retrieved_utc", "endpoints", "response_sha256", "position_sequence_sha256", "protein_sequence_sha256" },
            coverage.SelectMany(c => c.Audit.PositionSources.Select(s => (IReadOnlyList<string>)new[] { c.Rule, s.Protein, N(s.FamilyUserId), s.Status,
                s.Source?.Provider ?? "", s.Source?.Release ?? "", s.Source?.RetrievedAtUtc.ToString("O", CultureInfo.InvariantCulture) ?? "",
                string.Join(";", s.Source?.Responses.Select(r => r.Url) ?? Array.Empty<string>()),
                string.Join(";", s.Source?.Responses.Select(r => r.Sha256) ?? Array.Empty<string>()), s.PositionSequenceSha256, s.ProteinSequenceSha256 })).ToArray()));
        tables.Add(new("homology_rule_position_coverage.csv", "Position coverage per family", new[] { "rule", "family_user_id", "no_positions_opportunities", "distinct_targets_without_positions" },
            coverage.SelectMany(c => c.Audit.NoPositionsByFamily.Keys.Union(c.Audit.DistinctTargetsWithoutPositionsByFamily.Keys).Order()
                .Select(f => (IReadOnlyList<string>)new[] { c.Rule, N(f), N(c.Audit.NoPositionsByFamily.GetValueOrDefault(f)),
                    N(c.Audit.DistinctTargetsWithoutPositionsByFamily.GetValueOrDefault(f)) })).ToArray()));
        return tables;
    }

    public static byte[] Workbook(HomologyRuleStudyResult result)
    {
        var section = new ReportSection("homology-rules", "Homology rules", Array.Empty<ReportBlock>());
        var document = new ReportDocument { Title = "Homology rule study", Sections = new[] { section } };
        return ReportSupplementWorkbook.BuildBytes(document, Tables(result).Select(t => new ReportSupplementSheet(t.FileName, section.Id, t.Title,
            new ReportTable(t.FileName, t.Title, t.Columns, t.Rows, result.Method))).ToArray());
    }
}
