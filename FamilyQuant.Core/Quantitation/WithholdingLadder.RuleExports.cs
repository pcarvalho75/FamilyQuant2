using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;

namespace FamilyQuant;

public static partial class WithholdingLadder
{
    private static IReadOnlyList<ExportTable> RulePositionTables(WithholdingLadderResult result)
    {
        string N(int value) => value.ToString(CultureInfo.InvariantCulture);
        string R(double? value) => value?.ToString("R", CultureInfo.InvariantCulture) ?? "";
        var rules = RuleResults(result);
        var baseline = rules.FirstOrDefault(r => r.RuleKey == "HR1") ?? rules[0];
        var before = baseline.Composition.Where(c => c.Step == 0).ToDictionary(c => (c.Run, c.Part));
        var fullDatabase = new List<IReadOnlyList<string>>();
        foreach (var rule in rules)
        {
            var after = rule.Composition.Where(c => c.Step == 0).ToDictionary(c => (c.Run, c.Part));
            foreach (var key in before.Keys.Union(after.Keys).OrderBy(k => k.Run, StringComparer.Ordinal).ThenBy(k => k.Part, StringComparer.Ordinal))
            {
                var first = before.GetValueOrDefault(key); var last = after.GetValueOrDefault(key);
                fullDatabase.Add(new[] { baseline.RuleKey, rule.RuleKey, key.Run, key.Part,
                    (last ?? first)!.FamilyUserId is int family ? N(family) : "", R(first?.StepShare ?? 0), R(last?.StepShare ?? 0),
                    R(100 * ((last?.StepShare ?? 0) - (first?.StepShare ?? 0))) });
            }
        }
        var definitions = new ExportTable("rule_definitions.csv", "Rule definitions", new[] { "rule", "minimum_homology_length", "shared_domain_version",
            "minimum_window_overlap_fraction", "parameters_json", "note" }, rules.Select(r => (IReadOnlyList<string>)new[]
        {
            r.RuleKey, r.MinimumHomologyLength is int m ? N(m) : "", r.AppliedOptions?.SharedDomainAttribution?.Version ?? "off",
            R(r.AppliedOptions?.SharedDomainAttribution?.MinimumOverlapFraction), JsonSerializer.Serialize(r.AppliedOptions),
            "Counterfactual attribution only; source project measurement values are unchanged. " + SharedDomainCaption(r) + " " + ShortEvidenceCaption(r),
        }).ToArray());
        var coverage = new List<IReadOnlyList<string>>(); var sources = new List<IReadOnlyList<string>>();
        foreach (var rule in rules)
            foreach (var step in rule.DomainCoverage)
            {
                var audit = step.Audit;
                coverage.Add(new[] { rule.RuleKey, N(step.Step), "", N(audit.HomologyTargetHits), N(audit.NoPositionsTargetHits),
                    N(audit.DistinctHomologyTargets), N(audit.DistinctTargetsWithoutPositions), N(audit.SharedDomainQueries), N(audit.MovedToSharedQueries), audit.CurationDomainFingerprint });
                foreach (int family in audit.NoPositionsByFamily.Keys.Union(audit.DistinctTargetsWithoutPositionsByFamily.Keys).Order())
                    coverage.Add(new[] { rule.RuleKey, N(step.Step), N(family), "", N(audit.NoPositionsByFamily.GetValueOrDefault(family)), "",
                        N(audit.DistinctTargetsWithoutPositionsByFamily.GetValueOrDefault(family)), "", "", audit.CurationDomainFingerprint });
                foreach (var p in audit.PositionSources)
                    sources.Add(new[] { rule.RuleKey, N(step.Step), p.Protein, N(p.FamilyUserId), p.Status, p.Source?.Provider ?? "",
                        p.Source?.Release ?? "", p.Source?.RetrievedAtUtc.ToString("O", CultureInfo.InvariantCulture) ?? "",
                        string.Join(";", p.Source?.Responses.Select(r => r.Url) ?? Array.Empty<string>()),
                        string.Join(";", p.Source?.Responses.Select(r => r.Sha256) ?? Array.Empty<string>()),
                        p.PositionSequenceSha256, p.ProteinSequenceSha256 });
            }
        return new[] { definitions,
            new ExportTable("rule_full_database_by_rule.csv", "Full-database shares by rule", new[] { "before_rule", "after_rule", "run", "part",
                "family_user_id", "before_fraction_measured", "after_fraction_measured", "change_percentage_points" }, fullDatabase),
            new ExportTable("rule_position_coverage.csv", "Rule position coverage", new[] { "rule", "step", "family_user_id", "homology_target_opportunities",
                "no_positions_opportunities", "distinct_homology_targets", "distinct_targets_without_positions", "shared_domain_queries", "moved_to_shared_queries", "full_curation_domain_sha256" }, coverage),
            new ExportTable("rule_position_sources.csv", "Rule position sources", new[] { "rule", "step", "protein", "family_user_id", "status", "provider", "release",
                "retrieved_utc", "endpoints", "response_sha256", "position_sequence_sha256", "protein_sequence_sha256" }, sources),
        };
    }
}
