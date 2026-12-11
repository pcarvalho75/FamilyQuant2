using FamilyQuant.DeNovo;
using FamilyQuant.Homology;
using FamilyQuant.Operations;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace FamilyQuant;

public sealed record WithholdingDomainCoverage(int Step, SharedDomainRuleAudit Audit);

/// <summary>The named rule sets of the rule sensitivity, built from a project's stored mapping, and the primary one.</summary>
public sealed record WithholdingRuleGrid(IReadOnlyList<(string Key, HomologyOptions Options)> Rules, string PrimaryKey,
    int MinimumHomologyLength, string MinimumHomologyLengthSource);

public static partial class WithholdingLadder
{
    private static WithholdingLadderResult RunRuleSensitivity(IReadOnlyList<QuantRow> rows, QuantManifest manifest,
        FamilyClusterFile curation, WithholdingLadderPlan plan, OperationContext? operation, Action<string>? log,
        IReadOnlyDictionary<int, string>? labels, HomologyShortWindowEvidenceScope? scopeOverride,
        SharedDomainAttributionScope? domainScopeOverride)
    {
        var grid = RuleGrid(manifest, scopeOverride, domainScopeOverride);
        string source = grid.MinimumHomologyLengthSource;
        var results = new List<WithholdingLadderResult>();
        foreach (var rule in grid.Rules)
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
        var primary = results.Single(r => r.RuleKey == grid.PrimaryKey);
        primary.RuleRuns = results; primary.WithoutMinimumLength = results[0];
        return primary;
    }

    /// <summary>The rule sets every rule study runs, from the stored mapping: old (no minimum length, no Rule A or B), HR1
    /// (D150 minimum length) and HR1 with Rule A and Rule B in each scope and pair; Rule A Off is the absent rule. The
    /// primary is the chosen or recorded scope pair. The ladder and the family-world rule study share it.</summary>
    public static WithholdingRuleGrid RuleGrid(QuantManifest manifest, HomologyShortWindowEvidenceScope? scopeOverride = null,
        SharedDomainAttributionScope? domainScopeOverride = null)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        var stored = HomologyDefaults.ForStoredMapping(manifest.FamilyMapping);
        int? recorded = stored.MinimumHomologyLength, deNovo = HomologyDefaults.StoredDeNovoMinimumLength(manifest);
        int minimum = recorded ?? deNovo ?? new DeNovoFilterCriteria().MinLength;
        string source = recorded != null ? "recorded with the project's family mapping"
            : deNovo != null ? "the project's de novo minimum length" : "the program's default de novo minimum length; the project recorded none";
        var old = stored.Clone(); old.MinimumHomologyLength = null; old.SharedDomainAttribution = null; old.ShortWindowEvidence = null;
        old.SharedDomainAttributionScope = null;
        var hr1 = old.Clone(); hr1.MinimumHomologyLength = minimum;
        var evidence = stored.ShortWindowEvidence?.Clone() ?? HomologyShortWindowEvidenceDefaults.Create();
        var selectedScope = scopeOverride ?? stored.ShortWindowEvidence?.Scope ?? HomologyShortWindowEvidenceDefaults.DefaultScope;
        var selectedDomainScope = domainScopeOverride ?? SharedDomainAttributionScopes.Recorded(stored)
            ?? SharedDomainAttributionScopes.FromRuleScope(SharedDomainAttributionDefaults.DefaultScope);
        if (!Enum.IsDefined(selectedScope)) throw new ArgumentOutOfRangeException(nameof(scopeOverride));
        if (!Enum.IsDefined(selectedDomainScope)) throw new ArgumentOutOfRangeException(nameof(domainScopeOverride));
        var rules = new List<(string Key, HomologyOptions Options)> { ("old", old) };
        rules.AddRange(RuleProfiles(hr1, evidence));
        string primaryKey = EvidenceRuleKey(SharedDomainAttributionScopes.RuleScope(selectedDomainScope), evidence == null ? null : selectedScope);
        if (selectedDomainScope == SharedDomainAttributionScope.Off)
            SharedDomainAttributionScopes.Apply(rules.Single(r => r.Key == primaryKey).Options, selectedDomainScope);
        return new WithholdingRuleGrid(rules, primaryKey, minimum, source);
    }

    public static string EvidenceRuleKey(bool withA, HomologyShortWindowEvidenceScope scope) =>
        EvidenceRuleKey(withA ? scope : null, scope);

    public static string EvidenceRuleKey(HomologyShortWindowEvidenceScope? aScope, HomologyShortWindowEvidenceScope? bScope)
    {
        string Label(HomologyShortWindowEvidenceScope scope) => HomologyShortWindowEvidenceScopes.Label(scope);
        if (aScope == null) return bScope == null ? "HR1" : "HR1+B " + Label(bScope.Value);
        if (bScope == null) return aScope == HomologyShortWindowEvidenceScope.AllRoutes ? "HR1+A" : "HR1+A identified-only";
        return aScope == bScope ? "HR1+A+B " + Label(bScope.Value)
            : "HR1+A(" + Label(aScope.Value) + ")+B " + Label(bScope.Value);
    }

    internal static IReadOnlyList<(string Key, HomologyOptions Options)> RuleProfiles(HomologyOptions baseline,
        HomologyShortWindowEvidenceOptions? evidence)
    {
        var profiles = new List<(string Key, HomologyOptions Options)>();
        void Add(HomologyShortWindowEvidenceScope? a, HomologyShortWindowEvidenceScope? b)
        {
            var options = baseline.Clone();
            options.SharedDomainAttribution = a is { } domainScope ? new SharedDomainAttributionOptions { Scope = domainScope } : null;
            options.ShortWindowEvidence = b is { } evidenceScope ? evidence!.WithScope(evidenceScope) : null;
            profiles.Add((EvidenceRuleKey(a, b), options));
        }
        Add(null, null);
        Add(HomologyShortWindowEvidenceScope.AllRoutes, null); // preserve the original A-control key and meaning
        Add(HomologyShortWindowEvidenceScope.IdentifiedOnly, null);
        if (evidence != null)
        {
            foreach (var b in new[] { HomologyShortWindowEvidenceScope.IdentifiedOnly, HomologyShortWindowEvidenceScope.AllRoutes }) Add(null, b);
            foreach (var a in new[] { HomologyShortWindowEvidenceScope.IdentifiedOnly, HomologyShortWindowEvidenceScope.AllRoutes })
                foreach (var b in new[] { HomologyShortWindowEvidenceScope.IdentifiedOnly, HomologyShortWindowEvidenceScope.AllRoutes }) Add(a, b);
        }
        return profiles;
    }

    public static IReadOnlyList<WithholdingLadderResult> RuleResults(WithholdingLadderResult result) => result.RuleRuns.Count > 0
        ? result.RuleRuns : new[] { result.WithoutMinimumLength, result }.Where(r => r != null).Select(r => r!).ToArray();

    public static string SharedDomainCaption(WithholdingLadderResult result) => result.AppliedOptions?.SharedDomainAttribution is { } rule
        ? "D154 Rule A: homology-only aligned windows overlapping at least " + (100 * rule.MinimumOverlapFraction).ToString("0.###", CultureInfo.InvariantCulture)
            + "% of one Pfam instance carried by two or more full-curation families remain shared; scope "
            + HomologyShortWindowEvidenceScopes.Label(rule.Scope) + ". Only source-sequence-verified stored positions are used; unavailable positions do not trigger the rule and are counted. Exact containment is unchanged."
        : "D154 Rule A is off for this rule set.";

    public static string ShortEvidenceCaption(WithholdingLadderResult result) => result.AppliedOptions?.ShortWindowEvidence is { } rule
        ? rule.Method + ". Calibration source: " + (rule.Calibration is { } calibration
            ? calibration.Source + "; " + calibration.PeptideUnit + "; measured calibration scope "
                + HomologyShortWindowEvidenceScopes.Label(calibration.Scope) + "; input SHA-256 " + calibration.InputSha256
            : "not recorded for this explicitly configured rule") + "."
        : "D154 Rule B is off for this rule set; no unrecorded or pending minimum is substituted.";

    public static string RuleFigureTitle(WithholdingLadderResult result, string prefix)
    {
        string minimum = result.MinimumHomologyLength is int minimumLength
            ? "minimum length " + minimumLength.ToString(CultureInfo.InvariantCulture) : "no minimum length";
        bool a = result.AppliedOptions?.SharedDomainAttribution != null;
        bool b = result.AppliedOptions?.ShortWindowEvidence != null;
        string Credits(HomologyShortWindowEvidenceScope scope) => scope == HomologyShortWindowEvidenceScope.AllRoutes ? "all credits" : "identified credits";
        string rules = (a, b) switch
        {
            (false, false) => "no short-window rule",
            (true, false) => "Rule A on " + Credits(result.AppliedOptions!.SharedDomainAttribution!.Scope),
            (false, true) => "Rule B on " + Credits(result.AppliedOptions!.ShortWindowEvidence!.Scope),
            _ => "Rule A on " + Credits(result.AppliedOptions!.SharedDomainAttribution!.Scope)
                + "; Rule B on " + Credits(result.AppliedOptions!.ShortWindowEvidence!.Scope),
        };
        return prefix + ": " + minimum + ", " + rules;
    }

    public static string RuleComparisonCaption(WithholdingLadderResult before, WithholdingLadderResult after, int step) =>
        RuleFigureTitle(before, "Before") + ". " + RuleFigureTitle(after, "After") + ". "
        + "The same measured features and curated families are used. Cells are arithmetic mean per-run destination fractions of each rule's full-database family-unique signal; "
        + "different full-database bases are disclosed in rule_full_database_by_rule.csv and n/a is never zero. "
        + "Rule definitions and position receipts are in rule_definitions.csv and rule_position_sources.csv; leak destinations and peptides are in leak_detail.csv.";
}
