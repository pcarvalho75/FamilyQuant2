using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace FamilyQuant.Report;

public static partial class LadderSummary
{
    private sealed partial class Builder
    {
        private void LargestLeak()
        {
            string? problem = leak.Require("step", "from_family_user_id", "to_family_user_id", "mean_fraction", "runs");
            var candidates = leak.Rows.Where(r => Number(r, "step") > 0 && Cell(r, "to_family_user_id").Length > 0
                && Cell(r, "from_family_user_id") != Cell(r, "to_family_user_id")).ToArray();
            bool supported = leak.Rows.Any(r => Number(r, "step") > 0 && Number(r, "mean_fraction").HasValue && Number(r, "runs") > 0);
            problem ??= candidates.Length == 0 && !supported ? "no defined withholding-step family cell is stored." : candidates.Any(r => !Number(r, "mean_fraction").HasValue || Number(r, "runs") is not > 0)
                ? "an off-diagonal cell has no defined run mean." : primary == null ? "the stored primary rule cannot be identified." : null;
            var best = candidates.OrderByDescending(r => Number(r, "mean_fraction")).ThenBy(r => Number(r, "step"))
                .ThenBy(r => Number(r, "from_family_user_id")).ThenBy(r => Number(r, "to_family_user_id")).FirstOrDefault();
            Add("largest_other_family_leak", best == null ? supported ? "all withholding steps" : null : Cell(best, "step"), primary,
                best == null ? "no off-diagonal credit observed" : Family(Cell(best, "from_family_user_id")) + " -> " + Family(Cell(best, "to_family_user_id")),
                best == null ? supported ? 0 : null : 100 * Number(best, "mean_fraction"), "percent",
                "Largest off-diagonal native mean across withholding steps: mean over available runs of this source family's signal to one other UserID family / its own full-database family-unique signal. Self, shared, contaminants and unattributed cells are excluded. A complete supported native table with no off-diagonal credit establishes zero.", problem);
        }

        private void GenusRecovery()
        {
            var routes = new[] { ("identified_homology", "identified_homology"), ("identified_contained", "identified_contained"),
                ("de_novo", "de_novo"), ("identified_not_contained", "identified_not_contained") };
            string? problem = genusProblem ?? byRun.Require("step", "run", "from_family_user_id", "to_family_user_id", "base_signal",
                "identified_contained", "identified_not_contained", "identified_homology", "de_novo")
                ?? (primary == null ? "the stored primary rule cannot be identified." : null);
            var source = byRun.Rows.Where(r => Cell(r, "step") == genus).ToArray();
            if (source.Any(r => Number(r, "base_signal") == null || Number(r, "base_signal") < 0)) problem ??= "a stored full-family base is absent or invalid.";
            var runs = source.Where(r => Number(r, "base_signal") > 0).GroupBy(r => Cell(r, "run"), StringComparer.Ordinal).ToArray();
            if (runs.Length == 0) problem ??= "no genus run has positive full-family signal.";
            foreach (var route in routes)
            {
                var values = new List<double>(); string? why = problem;
                foreach (var run in runs)
                {
                    var families = run.GroupBy(r => Cell(r, "from_family_user_id"), StringComparer.Ordinal).ToArray();
                    if (families.Any(f => f.Select(r => Number(r, "base_signal")).Distinct().Count() != 1)) why ??= "the repeated full-family bases disagree within a run.";
                    if (families.Any(f => f.Count(r => Cell(r, "from_family_user_id") == Cell(r, "to_family_user_id")) != 1)) why ??= "a native self-destination cell is missing or duplicated.";
                    double denominator = families.Sum(f => Number(f.First(), "base_signal")!.Value);
                    var self = run.Where(r => Cell(r, "from_family_user_id") == Cell(r, "to_family_user_id")).ToArray();
                    if (self.Any(r => Number(r, route.Item2) == null || Number(r, route.Item2) < 0)) why ??= "a stored recovery route is absent or invalid.";
                    values.Add(100 * self.Sum(r => Number(r, route.Item2) ?? 0) / denominator);
                }
                Add("genus_recovery_" + route.Item1, genus, primary, "all families pooled", values.Count > 0 ? values.Average() : null, "percent",
                    "Genus same-family " + route.Item1 + " recovery: sum route signal to each source family's own UserID / sum full-database family-unique bases within each run, then arithmetic mean over positive-base runs. Each repeated row base is counted once. The not-contained identified route is separate.", why);
            }
        }

        private void WrongRate(string statistic, string? rule)
        {
            string? problem = genusProblem ?? sensitivity.Require("step", "rule", "family_user_id", "mean_other_families", "runs")
                ?? (rule == null ? "the stored primary rule cannot be identified." : null);
            var selected = sensitivity.Rows.Where(r => Cell(r, "step") == genus && Cell(r, "rule") == rule && Cell(r, "family_user_id").Length == 0).ToArray();
            problem ??= selected.Length != 1 ? "no unique stored all-families pooled row for this rule at genus." : Number(selected[0], "runs") is not > 0 ? "no supported pooled run mean." : null;
            Add(statistic, genus, rule, "all families pooled", selected.Length == 1 ? 100 * Number(selected[0], "mean_other_families") : null, "percent",
                "Native genus pooled wrong-family share: per run, signal to another UserID family / summed full-database family-unique bases, then arithmetic mean over available runs. Shared and unattributed signals remain outside the numerator; denominator is full signal, not accepted same-plus-wrong signal.", problem);
        }

        private void FullChange(string statistic, string before, string? after)
        {
            string? problem = full.Require("before_rule", "after_rule", "run", "part", "family_user_id", "change_percentage_points")
                ?? (after == null ? "the stored primary rule cannot be identified." : null);
            var changes = full.Rows.Where(r => Cell(r, "before_rule") == before && Cell(r, "after_rule") == after)
                .Select(r => (Row: r, Change: Number(r, "change_percentage_points"))).ToArray();
            if (changes.Length == 0)
                changes = full.Rows.Where(r => Cell(r, "before_rule") == after && Cell(r, "after_rule") == before)
                    .Select(r => (Row: r, Change: -Number(r, "change_percentage_points"))).ToArray();
            var available = changes.Where(c => c.Change.HasValue).OrderByDescending(c => Math.Abs(c.Change!.Value))
                .ThenBy(c => Cell(c.Row, "run"), StringComparer.Ordinal).ThenBy(c => Cell(c.Row, "part"), StringComparer.Ordinal).ToArray();
            problem ??= changes.Length == 0 ? "the required before/after rule comparison is not stored." : available.Length == 0 ? "no comparison has a defined measured-signal share." : null;
            var best = available.FirstOrDefault();
            string detail = available.Length == 0 ? "" : " Run=" + Cell(best.Row, "run") + "; part=" + Cell(best.Row, "part")
                + "; signed after-minus-before change=" + best.Change!.Value.ToString("R", CultureInfo.InvariantCulture) + " percentage points.";
            Add(statistic, "0", after == null ? null : before + " -> " + after, available.Length == 0 ? "all parts" : Family(Cell(best.Row, "family_user_id"), Cell(best.Row, "part")),
                available.Length == 0 ? null : Math.Abs(best.Change!.Value), "percentage points",
                "Largest absolute full-database per-run measured-signal share change among defined native comparison rows, including named families and global buckets; each uses the same run's measured base. Ties use run then part; direction is after minus before." + detail, problem);
        }

        private void RuleChange()
        {
            string? problem = sensitivity.Require("step", "rule", "family_user_id", "runs", "mean_same_family", "mean_other_families", "mean_shared", "mean_unattributed");
            var candidates = new List<(string Step, string Family, string Destination, double Change)>();
            var relevant = sensitivity.Rows.Where(r => Cell(r, "rule") is "old" or "HR1").ToArray();
            foreach (var group in relevant.GroupBy(r => (Step: Cell(r, "step"), Family: Cell(r, "family_user_id"))))
            {
                var before = group.Where(r => Cell(r, "rule") == "old").ToArray();
                var after = group.Where(r => Cell(r, "rule") == "HR1").ToArray();
                if (before.Length > 1 || after.Length > 1) { problem ??= "duplicate native rule-sensitivity comparison rows."; continue; }
                if (before.Length != 1 || after.Length != 1 || Number(before[0], "runs") is not > 0 || Number(after[0], "runs") is not > 0) continue;
                foreach (string column in new[] { "mean_same_family", "mean_other_families", "mean_shared", "mean_unattributed" })
                    if (Number(before[0], column) is double first && Number(after[0], column) is double last)
                        candidates.Add((group.Key.Step, group.Key.Family, column, 100 * (last - first)));
            }
            var ordered = candidates.OrderByDescending(c => Math.Abs(c.Change)).ThenBy(c => int.Parse(c.Step, CultureInfo.InvariantCulture))
                .ThenBy(c => c.Family, StringComparer.Ordinal).ThenBy(c => c.Destination, StringComparer.Ordinal).ToArray();
            problem ??= ordered.Length == 0 ? "no paired defined old/HR1 destination fractions are stored." : null;
            var best = ordered.FirstOrDefault();
            Add("hr1_max_delta", ordered.Length == 0 ? null : best.Step, "old -> HR1", ordered.Length == 0 ? "all families"
                : Family(best.Family, "all families pooled"), ordered.Length == 0 ? null : Math.Abs(best.Change), "percentage points",
                "Largest absolute HR1-minus-old change in native mean destination fractions across paired defined steps and family/pooled rows. Each rule uses its own full-database family-unique base; unpaired/undefined rows are excluded, never filled with zero. Full-database measured-share changes are reported separately."
                + (ordered.Length == 0 ? "" : " Destination=" + best.Destination + "; signed change=" + best.Change.ToString("R", CultureInfo.InvariantCulture) + " percentage points."), problem);
        }
    }
}
