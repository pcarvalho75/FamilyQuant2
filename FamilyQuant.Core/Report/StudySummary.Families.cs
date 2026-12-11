using System;
using System.Collections.Generic;
using System.Linq;
using FamilyQuant.Evidence;

namespace FamilyQuant.Report;

public static partial class StudySummary
{
    private sealed partial class Builder
    {
        private void Families(FamilyRunSharesResult? study, IReadOnlyDictionary<int, string> labels, HashSet<int> ids,
            string basis, string source, string? problem, IReadOnlyDictionary<int, string>? reportLabels = null)
        {
            basis += "; " + (study?.Policy.ToString() ?? "policy unavailable");
            string Label(int id) => "F" + id + " " + labels.GetValueOrDefault(id, "label unavailable");
            var families = study?.Families.Where(f => ids.Contains(f.FamilyUserId) && !f.NoPeptideObserved).ToArray() ?? Array.Empty<FamilyRunShareSummary>();
            string List(IEnumerable<FamilyRunShareSummary> values) => values.Any() ? string.Join("; ", values.OrderBy(f => f.FamilyUserId).Select(f => Label(f.FamilyUserId))) : "(none)";
            var reached = families;
            string reachSource = source; string? reachProblem = problem;
            FamilyRunShareSummary[]? representativeShared = null;
            if (peptideProblem == null && manifest.PeptideSharing is { } ownership
                && (source == "FamilyRunShares" && !ownership.UsesPanelFamilies || source == "PeptideSharing.Representatives" && ownership.UsesPanelFamilies))
            {
                var positive = ownership.Representatives.Where(r => r.Envelope > 0).ToArray();
                var reachedIds = positive.SelectMany(r => r.Families).Where(ids.Contains).Distinct().Order().ToArray();
                var sole = positive.Where(r => r.Families.Distinct().Count() == 1).SelectMany(r => r.Families).ToHashSet();
                reached = reachedIds.Select(id => new FamilyRunShareSummary { FamilyUserId = id }).ToArray();
                representativeShared = reached.Where(f => !sole.Contains(f.FamilyUserId)).ToArray();
                reachSource = "PeptideSharing.Representatives"; reachProblem = null;
            }
            Text("families_reached", basis, All, List(reached), "list", reachSource, "Observed candidate families in the completed stored study, including families reached only by shared peptides; no biological absence is inferred.", reachProblem);
            Number("families_reached_total", basis, All, reached.Length, "families", reachSource, "Number of families in families_reached.", reachProblem);
            string? sharedProblem = problem ?? (study!.Policy != SharedPeptidePolicy.FamilyUnique ? "shared-only status requires a stored FamilyUnique study." : null);
            var shared = representativeShared ?? families.Where(f => f.PooledSignal == 0).ToArray();
            if (representativeShared != null) sharedProblem = null;
            Text("families_shared_only", basis, All, List(shared), "list", representativeShared == null ? source : reachSource, "Observed candidate families without positive sole-family representative signal; under a stored FamilyUnique study this is observed families with zero pooled signal.", sharedProblem);
            Number("families_shared_only_total", basis, All, shared.Length, "families", representativeShared == null ? source : reachSource, "Number of observed families supported only by shared representatives.", sharedProblem);
            Number("top_n_requested", basis, All, topN, "families", "Command option", "Requested ranking size, before limiting to positive observed families.");
            string? rankingProblem = problem ?? (study!.Policy is not (SharedPeptidePolicy.FamilyUnique or SharedPeptidePolicy.SplitEqually) ? "overlapping full counts cannot form normalized family shares."
                : families.Any(f => f.MeanShare is not double value || !double.IsFinite(value) || value < 0) ? "not every observed family has an available finite run-mean share." : null);
            var top = families.Where(f => f.MeanShare > 0).OrderByDescending(f => f.MeanShare).ThenBy(f => f.FamilyUserId).Take(topN).ToArray();
            Number("top_n_included", basis, All, top.Length, "families", source, "Actual positive families included; deterministic ties use the recorded family ID.", rankingProblem);
            Text("top_families", basis, All, List(top), "list", source, "Families ranked by arithmetic mean of per-run shares of all assigned family signal; contaminants are excluded from ranking, not silently removed from the stored denominator.", rankingProblem);
            for (int i = 0; i < top.Length; i++)
            {
                Number("top_family_share", basis, "rank=" + (i + 1) + "; F" + top[i].FamilyUserId, 100 * top[i].MeanShare, "percent", source,
                    Label(top[i].FamilyUserId) + ": percentage of the signal credited to families, mean over runs.", rankingProblem);
                Number("top_family_share_pooled", basis, "rank=" + (i + 1) + "; F" + top[i].FamilyUserId, 100 * top[i].PooledShare, "percent", source,
                    Label(top[i].FamilyUserId) + ": recorded pooled assigned-family share for the same run-mean-selected family.", rankingProblem);
            }
            Number("top_n_share_sum", basis, All, top.Sum(f => 100 * f.MeanShare), "percent", source, "Sum of selected top-N percentages of the signal credited to families, mean over runs.", rankingProblem ?? (top.Length == 0 ? "no positive ranked family share." : null));
            string? cvProblem = rankingProblem ?? (top.Length == 0 ? "no positive ranked family." : top.Any(f => !f.CoefficientOfVariation.HasValue
                || !double.IsFinite(f.CoefficientOfVariation.Value) || f.CoefficientOfVariation < 0) ? "a selected family's CV is undefined; available-only extrema are not substituted." : null);
            Number("top_n_cv_min", basis, All, top.Length == 0 ? null : 100 * top.Min(f => f.CoefficientOfVariation), "percent", source, "Minimum stored sample SD / mean among every selected top-N family.", cvProblem);
            Number("top_n_cv_max", basis, All, top.Length == 0 ? null : 100 * top.Max(f => f.CoefficientOfVariation), "percent", source, "Maximum stored sample SD / mean among every selected top-N family.", cvProblem);
            var minor = families.Where(f => f.MeanShare > 0).OrderByDescending(f => f.MeanShare).ThenBy(f => f.FamilyUserId).Skip(topN).ToArray();
            string? minorProblem = rankingProblem ?? (minor.Length == 0 ? "no positive family remains below the selected top N."
                : minor.Any(f => !f.CoefficientOfVariation.HasValue || !double.IsFinite(f.CoefficientOfVariation.Value) || f.CoefficientOfVariation < 0)
                    ? "a below-top-N family's CV is undefined; available-only extrema are not substituted." : null);
            Number("below_top_n_cv_min", basis, All, minor.Length == 0 ? null : 100 * minor.Min(f => f.CoefficientOfVariation), "percent", source,
                "Minimum stored sample SD / mean among all positive observed families after the same top-N ranking; zero-share families are not ranked.", minorProblem);
            Number("below_top_n_cv_max", basis, All, minor.Length == 0 ? null : 100 * minor.Max(f => f.CoefficientOfVariation), "percent", source,
                "Maximum stored sample SD / mean among all positive observed families after the same top-N ranking; zero-share families are not ranked.", minorProblem);
            AllFamilyDeNovo(study, basis, source, problem);
            var dn = new List<(int Id, double Share, double Signal)>();
            foreach (var family in families)
            {
                double total = family.Runs.Sum(r => r.Signal), identified = family.Runs.Sum(r => r.IdentifiedSignal ?? 0);
                string? why = problem ?? (family.Runs.Count == 0 || family.Runs.Count != study!.Runs.Count
                    || !family.Runs.Select(r => r.Run).Order(StringComparer.OrdinalIgnoreCase).SequenceEqual(study.Runs.Select(r => r.Run).Order(StringComparer.OrdinalIgnoreCase), StringComparer.OrdinalIgnoreCase)
                    || family.Runs.Any(r => !r.IdentifiedSignal.HasValue || !double.IsFinite(r.Signal)
                    || !double.IsFinite(r.IdentifiedSignal.Value) || r.Signal < 0 || r.IdentifiedSignal < 0 || r.IdentifiedSignal > r.Signal)
                    ? "per-run identified/total signal parts are absent or invalid." : total <= 0 ? "zero family-signal denominator." : null);
                double? share = total > 0 ? (total - identified) / total : null;
                Number("family_de_novo_share", basis, "F" + family.FamilyUserId, 100 * share, "percent", source,
                    Label(family.FamilyUserId) + ": pooled (total minus identified) signal / pooled family signal under the recorded policy; not a peptide count.", why);
                double? measured = study?.Runs.Sum(r => r.MeasuredSignal);
                Number("family_de_novo_measured_percent", basis, "F" + family.FamilyUserId, measured > 0 ? 100 * (total - identified) / measured : null,
                    "percent", source, Label(family.FamilyUserId) + ": its pooled credited de novo signal as a percentage of the measured base.", why);
                if (why == null && share.HasValue) dn.Add((family.FamilyUserId, share.Value, total - identified));
            }
            if (families.Length == 0) Number("family_de_novo_share", basis, All, null, "percent", source, "Per-family de novo fraction.", problem ?? "no observed family signal.");
            var best = dn.OrderByDescending(f => f.Share).ThenBy(f => f.Id).FirstOrDefault();
            string? dnProblem = problem ?? (dn.Count == 0 ? "no defined family de novo fraction." : dn.Count != families.Count(f => f.PooledSignal > 0) ? "a positive family's de novo fraction is unavailable; a global winner cannot be established." : null);
            Text("de_novo_top_family", basis, All, Label(best.Id), "family", source, "Family with the largest within-family pooled de novo fraction; ties use family ID.", dnProblem);
            Text("de_novo_top_family_report_name", basis, All, "F" + best.Id + " " + (reportLabels ?? labels).GetValueOrDefault(best.Id, "label unavailable"),
                "family", source, "Report display name of de_novo_top_family from the same report-name resolver; the curation name is retained in the preceding statistic.", dnProblem);
            Number("de_novo_top_family_share", basis, All, 100 * best.Share, "percent", source, "Largest within-family pooled de novo fraction.", dnProblem);
            var strongest = dn.OrderByDescending(f => f.Signal).ThenBy(f => f.Id).FirstOrDefault();
            Text("de_novo_top_signal_family", basis, All, Label(strongest.Id), "family", source, "Family with the greatest pooled credited de novo signal; distinct from the largest within-family de novo fraction.", dnProblem);
            Text("de_novo_top_signal_family_report_name", basis, All, "F" + strongest.Id + " " + (reportLabels ?? labels).GetValueOrDefault(strongest.Id, "label unavailable"),
                "family", source, "Report display name of de_novo_top_signal_family; the curation name remains in the preceding statistic.", dnProblem);
            double? measuredTotal = study?.Runs.Sum(r => r.MeasuredSignal);
            Number("de_novo_top_signal_measured_percent", basis, All, measuredTotal > 0 ? 100 * strongest.Signal / measuredTotal : null,
                "percent", source, "Strongest de novo family's credited de novo signal as a percentage of the measured base.", dnProblem);
        }

        private void Outside(FamilyRunSharesResult? study, HashSet<int> ids, string basis, string source, string? problem, HashSet<int>? outside = null)
        {
            basis += "; " + (study?.Policy.ToString() ?? "policy unavailable");
            if (study != null && study.Policy is not (SharedPeptidePolicy.FamilyUnique or SharedPeptidePolicy.SplitEqually))
                problem ??= "overlapping full counts cannot form a normalized outside-list share.";
            if (outside == null && problem == null)
            {
                if (project.FamilyPanel == null) problem = "no family list is stored.";
                else
                {
                    var map = PanelAssignmentEvidenceStore.GetCurrentFamilyMap(project);
                    if (!map.IsCurrent) problem = map.Message;
                    else if (map.UserFamilies.Values.Any(f => f.HasConflict && study!.Families.Any(s => s.FamilyUserId == f.FamilyUserId && s.PooledSignal > 0)))
                        problem = "a signal-bearing group has conflicting or mixed inside/outside assignments.";
                    else outside = ids.Where(id => map.UserFamilies.TryGetValue(id, out var member) && member.PanelKeys.Count == 0).ToHashSet();
                }
            }
            string definition = "Signal credited under the stored policy to non-contaminant families outside every list row / this run's measured peptide signal; shared signal is not split again.";
            var values = new List<double>();
            foreach (var run in study?.Runs ?? new())
            {
                var families = study!.Families.Where(f => outside?.Contains(f.FamilyUserId) == true).ToArray();
                var parts = families.Select(f => f.Runs.Where(r => string.Equals(r.Run, run.Run, StringComparison.OrdinalIgnoreCase)).ToArray()).ToArray();
                string? why = problem ?? (run.MeasuredSignal <= 0 || !double.IsFinite(run.MeasuredSignal) ? "zero or invalid measured-signal denominator."
                    : parts.Any(p => p.Length != 1 || !double.IsFinite(p[0].Signal) || p[0].Signal < 0) ? "outside-family run signal is missing or invalid." : null);
                double? value = run.MeasuredSignal > 0 ? 100 * parts.Sum(p => p.Length == 1 ? p[0].Signal : 0) / run.MeasuredSignal : null;
                Number("outside_list_measured_percent", basis, "run=" + run.Run, value, "percent", source, definition, why);
                if (why == null && value.HasValue) values.Add(value.Value);
            }
            string? aggregateProblem = problem ?? (study == null || study.Runs.Count == 0 || values.Count != study.Runs.Count ? "not every stored run has an available outside-list measured share." : null);
            double? mean = values.Count > 0 ? values.Average() : null;
            Number("outside_list_measured_percent_mean", basis, All, mean, "percent", source, "Arithmetic mean over every stored run. " + definition, aggregateProblem);
            Number("outside_list_measured_percent_sd", basis, All, values.Count < 2 ? null : Math.Sqrt(values.Sum(v => Math.Pow(v - mean!.Value, 2)) / (values.Count - 1)),
                "percentage points", source, "Sample SD (n-1) of the run percentages.", aggregateProblem ?? (values.Count < 2 ? "fewer than two available runs." : null));
        }
    }
}
