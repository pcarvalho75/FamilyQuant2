using FamilyQuant.DeNovo;
using FamilyQuant.Homology;
using FamilyQuant.Operations;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace FamilyQuant;

public sealed record WithholdingDomainCoverage(int Step, SharedDomainRuleAudit Audit);

public static partial class WithholdingLadder
{
    private static WithholdingLadderResult RunRuleSensitivity(IReadOnlyList<QuantRow> rows, QuantManifest manifest,
        FamilyClusterFile curation, WithholdingLadderPlan plan, OperationContext? operation, Action<string>? log,
        IReadOnlyDictionary<int, string>? labels)
    {
        var stored = HomologyDefaults.ForStoredMapping(manifest.FamilyMapping);
        int? recorded = stored.MinimumHomologyLength, deNovo = HomologyDefaults.StoredDeNovoMinimumLength(manifest);
        int minimum = recorded ?? deNovo ?? new DeNovoFilterCriteria().MinLength;
        string source = recorded != null ? "recorded with the project's family mapping"
            : deNovo != null ? "the project's de novo minimum length" : "the program's default de novo minimum length; the project recorded none";
        var old = stored.Clone(); old.MinimumHomologyLength = null; old.SharedDomainAttribution = null; old.ShortWindowEvidence = null;
        var hr1 = old.Clone(); hr1.MinimumHomologyLength = minimum;
        var domain = hr1.Clone(); domain.SharedDomainAttribution = new();
        var rules = new List<(string Key, HomologyOptions Options)> { ("old", old), ("HR1", hr1), ("HR1+A", domain) };
        var evidence = stored.ShortWindowEvidence?.Clone() ?? HomologyShortWindowEvidenceDefaults.Create();
        if (evidence != null)
        {
            var combined = domain.Clone(); combined.ShortWindowEvidence = evidence;
            rules.Add(("HR1+A+B", combined));
        }
        var results = new List<WithholdingLadderResult>();
        foreach (var rule in rules)
        {
            log?.Invoke("Rule sensitivity: " + rule.Key);
            var result = RunWith(rows, curation, plan, rule.Options, operation, log, labels);
            result.RuleKey = rule.Key; result.AppliedOptions = rule.Options.Clone();
            result.MinimumHomologyLength = rule.Options.MinimumHomologyLength; result.MinimumHomologyLengthSource = source;
            result.Method += " Counterfactual rule " + rule.Key + "; stored measurements and curated families unchanged. "
                + "D150 minimum homology length: " + (result.MinimumHomologyLength?.ToString(CultureInfo.InvariantCulture) ?? "none")
                + " (" + source + "). " + SharedDomainCaption(result) + " " + ShortEvidenceCaption(result);
            results.Add(result);
        }
        var pfam = FamilyPfam(curation, results);
        foreach (var result in results) result.FamilyPfam = pfam;
        var primary = results[^1];
        primary.RuleRuns = results; primary.WithoutMinimumLength = results[0];
        return primary;
    }

    public static IReadOnlyList<WithholdingLadderResult> RuleResults(WithholdingLadderResult result) => result.RuleRuns.Count > 0
        ? result.RuleRuns : new[] { result.WithoutMinimumLength, result }.Where(r => r != null).Select(r => r!).ToArray();

    public static string SharedDomainCaption(WithholdingLadderResult result) => result.AppliedOptions?.SharedDomainAttribution is { } rule
        ? "D154 Rule A: homology-only aligned windows overlapping at least " + (100 * rule.MinimumOverlapFraction).ToString("0.###", CultureInfo.InvariantCulture)
            + "% of one Pfam instance carried by two or more full-curation families remain shared. Only source-sequence-verified stored positions are used; unavailable positions do not trigger the rule and are counted. Exact containment is unchanged."
        : "D154 Rule A is off for this rule set.";

    public static string ShortEvidenceCaption(WithholdingLadderResult result) => result.AppliedOptions?.ShortWindowEvidence is { } rule
        ? rule.Method + ". Calibration source: " + (rule.Calibration is { } calibration
            ? calibration.Source + "; " + calibration.PeptideUnit + "; input SHA-256 " + calibration.InputSha256
            : "not recorded for this explicitly configured rule") + "."
        : "D154 Rule B is off for this rule set; no unrecorded or pending minimum is substituted.";

    public static string RuleComparisonCaption(WithholdingLadderResult before, WithholdingLadderResult after, int step)
    {
        var coverage = after.DomainCoverage.FirstOrDefault(c => c.Step == step)?.Audit;
        string sources = coverage == null ? "Position coverage is unavailable."
            : "Usable positions were absent on " + coverage.DistinctTargetsWithoutPositions.ToString(CultureInfo.InvariantCulture)
                + " distinct retained homology hit targets (" + coverage.NoPositionsTargetHits.ToString(CultureInfo.InvariantCulture)
                + " side/sequence/target opportunities); Rule A did not fire for those windows. Sources are recorded in rule_position_sources.csv: "
                + string.Join("; ", coverage.PositionSources.Where(s => s.Source != null).Select(s => s.Source!).Select(s => s.Provider
                    + (s.Release.Length > 0 ? " release " + s.Release : "; release not reported, retrieved " + s.RetrievedAtUtc.ToString("O", CultureInfo.InvariantCulture)))
                    .Distinct(StringComparer.Ordinal));
        return "Before: " + before.RuleKey + ". After: " + after.RuleKey + ". "
            + "The same measured features and curated families are used. Cells are arithmetic mean per-run destination fractions of each rule's full-database family-unique signal; "
            + "different full-database bases are disclosed in rule_full_database_by_rule.csv and n/a is never zero. "
            + SharedDomainCaption(after) + " " + ShortEvidenceCaption(after) + " " + sources;
    }
}
