using FamilyQuant.DeNovo;
using FamilyQuant.Homology;
using FamilyQuant.Operations;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace FamilyQuant;

/// <summary>One rule set of the family-world rule study: the known-answer counts and right rate, and the envelope the
/// world pass credits from the first pass's residual with the decoy share of it.</summary>
public sealed record FamilyWorldRuleRow(string Rule, bool Primary, int? MinimumHomologyLength, string RuleA, string RuleB,
    int KnownPairs, int KnownLanded, int KnownRight, double? RightRate, double ResidualEnvelope, double CreditedEnvelope,
    double DecoyEnvelope, double? DecoyRate, string KnownOutcomes)
{
    public string DecoyRateStatus => FamilyWorldDecoyRates.Status(CreditedEnvelope, DecoyEnvelope, DecoyRate);
}

/// <summary>
/// WORLD-RULES: the family-world analysis (database gap, B4) of one project under every named rule set of the rule
/// sensitivity (<see cref="WithholdingLadder.RuleGrid"/>), with only the first-pass homology rule changed. The known
/// answers are accepted de novo calls on identified spectra, credited in the world without the sample's species by the
/// world pass's own search options; they do not pass through the first-pass rule, so their counts and right rate are the
/// same under every rule set by construction. A rule changes the first pass's residual, and so the envelope the world
/// pass credits and the decoy share of it.
/// </summary>
public static class FamilyWorldRuleStudy
{
    public const string Note = "Known answers are credited in the world without the sample's species by the world pass's own search "
        + "options and do not pass through the first-pass rule, so their right rate is the same under every rule set by construction; "
        + "each rule set changes only the first-pass residual, the envelope the world pass credits from it and the decoy share of that envelope.";

    public static IReadOnlyList<(FamilyWorldRuleRow Row, FamilyWorldAnalysisResult Analysis)> Run(IReadOnlyList<QuantRow> rows,
        FamilyClusterFile curation, IReadOnlyList<SpectrumComparisonRow> spectra, FamilyWorld world, string worldRelease,
        WithholdingRuleGrid grid, OperationContext? operation = null, Action<string>? log = null)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(curation);
        ArgumentNullException.ThrowIfNull(spectra);
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(grid);
        var results = new List<(FamilyWorldRuleRow, FamilyWorldAnalysisResult)>();
        foreach (var (key, options) in grid.Rules)
        {
            operation?.CancellationToken.ThrowIfCancellationRequested();
            log?.Invoke("World rules: " + key);
            FamilyWorldAnalysisResult analysis = FamilyWorldAnalysis.Run(rows, curation, spectra, world, worldRelease,
                options: new FamilyWorldOptions { Science = options.Science?.Clone() }, operation: operation, homology: options);
            var known = analysis.KnownAnswers.Where(a => a.IsKnown).ToList();
            int landed = known.Count(a => a.Landed), right = known.Count(a => a.Landed && a.Right);
            double Envelope(FamilyWorldOutcome outcome) => analysis.Summary.Outcomes.Where(o => o.Outcome == outcome.ToString()).Sum(o => o.Envelope);
            double credited = Envelope(FamilyWorldOutcome.Credited), decoy = Envelope(FamilyWorldOutcome.Decoy);
            string outcomes = string.Join(" ", Enum.GetValues<FamilyWorldOutcome>().Select(o =>
                o + "=" + known.Count(a => a.Credit?.Outcome == o).ToString(CultureInfo.InvariantCulture)));
            results.Add((new FamilyWorldRuleRow(key, key == grid.PrimaryKey, options.MinimumHomologyLength,
                options.SharedDomainAttribution?.Scope.ToString() ?? nameof(SharedDomainAttributionScope.Off),
                options.ShortWindowEvidence?.Scope.ToString() ?? "Off", known.Count, landed, right,
                landed > 0 ? right / (double)landed : null, analysis.Summary.ResidualEnvelope, credited, decoy,
                FamilyWorldDecoyRates.Calculate(credited, decoy), outcomes), analysis));
        }
        return results;
    }

    public static string BuildCsv(IEnumerable<FamilyWorldRuleRow> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        string N(double? value) => value?.ToString("R", CultureInfo.InvariantCulture) ?? string.Empty;
        var csv = new StringBuilder("rule,primary,minimum_homology_length,rule_a,rule_b,known_pairs,known_landed,known_right,right_rate,"
            + "residual_envelope,credited_envelope,decoy_envelope,decoy_rate_of_credited,known_outcomes,decoy_rate_status\r\n");
        foreach (var r in rows)
            csv.Append(string.Join(",", Csv(r.Rule), r.Primary ? "yes" : "no", r.MinimumHomologyLength?.ToString(CultureInfo.InvariantCulture) ?? string.Empty,
                r.RuleA, r.RuleB, r.KnownPairs.ToString(CultureInfo.InvariantCulture), r.KnownLanded.ToString(CultureInfo.InvariantCulture),
                r.KnownRight.ToString(CultureInfo.InvariantCulture), N(r.RightRate), N(r.ResidualEnvelope), N(r.CreditedEnvelope),
                N(r.DecoyEnvelope), N(FamilyWorldDecoyRates.Recorded(r.DecoyRate, r.CreditedEnvelope, r.DecoyEnvelope)), r.KnownOutcomes, Csv(r.DecoyRateStatus))).Append("\r\n");
        return csv.ToString();
    }

    private static string Csv(string value) => value.IndexOfAny(new[] { ',', '"', '\r', '\n' }) < 0 ? value
        : "\"" + value.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";
}
