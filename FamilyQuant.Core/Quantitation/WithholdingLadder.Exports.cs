using FamilyQuant.Report;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace FamilyQuant
{
    /// <summary>One family's recovery at each ladder step, for the recovery figure.</summary>
    public sealed record WithholdingRecoverySeries(int FamilyUserId, string Label, double FullSignal,
        IReadOnlyList<WithholdingRecoveryPoint> Points);

    public sealed record WithholdingRecoveryPoint(int Step, string StepLabel, string TaxonName, double? Mean, double? StandardDeviation, int RunCount);

    /// <summary>The leak matrix of one step with the other families pooled: rows are full-database families,
    /// columns the destinations, cells the mean fraction of the row family's full-database signal.</summary>
    public sealed record WithholdingLeakHeatMap(int Step, string StepLabel, string TaxonName,
        IReadOnlyList<string> Columns, IReadOnlyList<WithholdingLeakHeatMapRow> Rows);

    public sealed record WithholdingLeakHeatMapRow(int FamilyUserId, string Label, double FullSignal, IReadOnlyList<double?> Means);

    public static partial class WithholdingLadder
    {
        public static readonly IReadOnlyList<string> HeatMapColumns = new[]
        {
            "Same family", "Other families", "Shared", "Unattributed", "Contaminants",
        };

        /// <summary>Data for the recovery figure: every X family, its recovery mean and SD at each step.</summary>
        public static IReadOnlyList<WithholdingRecoverySeries> RecoverySeries(WithholdingLadderResult result) =>
            result.Families.Select(f => new WithholdingRecoverySeries(f.FamilyUserId, Label(result, f.FamilyUserId), f.FullSignal,
                result.Plan.Steps.Select(s =>
                {
                    WithholdingStatistic? r = result.Recovery(s.Index, f.FamilyUserId)?.Fraction;
                    return new WithholdingRecoveryPoint(s.Index, s.Label, s.TaxonName, r?.Mean, r?.StandardDeviation, r?.RunCount ?? 0);
                }).ToArray())).ToArray();

        /// <summary>Data for the leak heat map at one step. Other families are pooled per run before the mean,
        /// so each row's means add up to one over the same runs.</summary>
        public static WithholdingLeakHeatMap LeakHeatMap(WithholdingLadderResult result, int step)
        {
            WithholdingStep s = result.Plan.Steps.Single(x => x.Index == step);
            var rows = new List<WithholdingLeakHeatMapRow>();
            foreach (WithholdingFamily family in result.Families)
                rows.Add(new WithholdingLeakHeatMapRow(family.FamilyUserId, Label(result, family.FamilyUserId), family.FullSignal,
                    LeakMeans(result, step, new HashSet<int> { family.FamilyUserId })));
            return new WithholdingLeakHeatMap(step, s.Label, s.TaxonName, HeatMapColumns, rows);
        }

        /// <summary>Mean over runs of the destination shares (in <see cref="HeatMapColumns"/> order) of a set of row
        /// families pooled per run: each run's signal to a destination over the rows' summed full-database signal.</summary>
        public static IReadOnlyList<double?> LeakMeans(WithholdingLadderResult result, int step, IReadOnlySet<int> families)
        {
            ArgumentNullException.ThrowIfNull(result);
            var runs = result.Leak.Where(c => c.Step == step && families.Contains(c.FromFamily) && c.BaseSignal > 0)
                .GroupBy(c => c.Run, StringComparer.Ordinal).ToList();
            return HeatMapColumns.Select((_, column) => WithholdingStatistic.Of(runs.Select(run =>
                run.Where(c => HeatMapColumn(c) == column).Sum(c => c.Signal)
                / run.GroupBy(c => c.FromFamily).Sum(g => g.First().BaseSignal))).Mean).ToArray();
        }

        /// <summary>Mean over runs of a set of families' full-database share of the run's measured signal.</summary>
        public static double? FullMeasuredShare(WithholdingLadderResult result, IReadOnlySet<int> families)
        {
            ArgumentNullException.ThrowIfNull(result);
            return WithholdingStatistic.Of(result.Composition.Where(c => c.Step == 0 && c.MeasuredSignal > 0)
                .GroupBy(c => c.Run, StringComparer.Ordinal)
                .Select(g => g.Where(c => c.FamilyUserId is int id && families.Contains(id)).Sum(c => c.FullSignal) / g.First().MeasuredSignal)).Mean;
        }

        /// <summary>A fraction as a figure label: whole percent when within 0.05 of one, else one decimal.</summary>
        public static string PercentLabel(double? fraction) => fraction is double f
            ? (100 * f).ToString(Math.Abs(100 * f - Math.Round(100 * f)) < .05 ? "0" : "0.0", CultureInfo.InvariantCulture) + "%" : "n/a";

        private static int HeatMapColumn(WithholdingLeakCell cell) =>
            cell.ToFamily == cell.FromFamily ? 0 : cell.ToFamily != null ? 1
                : cell.To == WithholdingDestination.Shared ? 2 : cell.To == WithholdingDestination.Unattributed ? 3 : 4;

        private static string Label(WithholdingLadderResult result, int family) =>
            result.Labels.TryGetValue(family, out string? label) && label.Length > 0 ? label : WithholdingDestination.Family(family);

        /// <summary>One export table: its file name, workbook sheet, and literal cells shared by the CSV and the workbook.</summary>
        public sealed record ExportTable(string FileName, string Title, IReadOnlyList<string> Columns, IReadOnlyList<IReadOnlyList<string>> Rows)
        {
            public string Csv()
            {
                var csv = new StringBuilder();
                csv.Append(string.Join(",", Columns.Select(CsvFormatting.Guarded))).Append("\r\n");
                foreach (IReadOnlyList<string> row in Rows) csv.Append(string.Join(",", row.Select(CsvFormatting.Guarded))).Append("\r\n");
                return csv.ToString();
            }
        }

        private static string R(double value) => double.IsFinite(value) ? CsvFormatting.RoundTrip(value) : string.Empty;
        private static string R(double? value) => value is double v ? R(v) : string.Empty;
        private static string N(int value) => CsvFormatting.Number(value);
        private static string N(int? value) => value is int v ? N(v) : string.Empty;

        /// <summary>KO1-leak: a family enters the leak-detail table when its leak to other families reaches this share of
        /// its full-database family-unique signal at a step under either rule; the maps letter the same leaks.</summary>
        public const double LeakDetailFloor = .01;

        /// <summary>A leak resting on this many distinct sequences or fewer lists each one.</summary>
        public const int LeakDetailListedSequences = 10;

        private static readonly string[] LeakDetailColumns =
        {
            "row", "step", "step_label", "rule", "source_family_user_id", "source_family", "source_full_share_mean", "source_full_share_sd",
            "leak_to_other_families_mean", "leak_to_other_families_sd", "destination_family_user_id", "destination_family",
            "destination_share_mean", "destination_share_sd", "identified_representatives", "de_novo_representatives", "distinct_sequences",
            "shared_pfam", "shared_pfam_ids", "sequence", "window_length", "identities", "route", "destination_accessions", "destination_window",
        };

        private static IEnumerable<(WithholdingLadderResult Rule, string Name)> Rules(WithholdingLadderResult result) =>
            new[] { (result.WithoutMinimumLength, RuleName(null)), (result, RuleName(result.MinimumHomologyLength)) }
                .Where(r => r.Item1 != null).Select(r => (r.Item1!, r.Item2));

        /// <summary>KO1-leak: the families whose leak to other families reaches <see cref="LeakDetailFloor"/> at a step under
        /// either homology rule, largest leak first.</summary>
        public static IReadOnlyList<int> LeakDetailSources(WithholdingLadderResult result)
        {
            ArgumentNullException.ThrowIfNull(result);
            var largest = new Dictionary<int, double>();
            foreach (var (rule, _) in Rules(result))
                foreach (WithholdingFamily family in rule.Families)
                    foreach (WithholdingStep step in rule.Plan.Steps.Skip(1))
                    {
                        double leak = UnitLeak(rule, step.Index, new HashSet<int> { family.FamilyUserId }, pooledOthers: false)[1].Mean ?? 0;
                        if (leak >= LeakDetailFloor) largest[family.FamilyUserId] = Math.Max(largest.GetValueOrDefault(family.FamilyUserId), leak);
                    }
            return largest.OrderByDescending(p => p.Value).ThenBy(p => p.Key).Select(p => p.Key).ToList();
        }

        /// <summary>The Pfam accessions two families share in stored evidence, as LO1 intersects them (ordinal, ordered);
        /// null when either family has no Pfam accession on record.</summary>
        public static IReadOnlyList<string>? SharedPfam(WithholdingLadderResult result, int a, int b)
        {
            ArgumentNullException.ThrowIfNull(result);
            if (!result.FamilyPfam.TryGetValue(a, out string[]? first) || !result.FamilyPfam.TryGetValue(b, out string[]? second)
                || first.Length == 0 || second.Length == 0) return null;
            return first.Intersect(second, StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
        }

        /// <summary>The leak-detail rows: per source family, rule and step a "source" row (its full-database share of the
        /// measured signal and its leak to other families), then a "destination" row per receiving family (its share of the
        /// source's signal, the representatives and distinct sequences behind it, shared Pfam domains) and, when the leak
        /// rests on <see cref="LeakDetailListedSequences"/> distinct sequences or fewer, a "sequence" row for each.</summary>
        private static IEnumerable<IReadOnlyList<string>> LeakDetailRows(WithholdingLadderResult result)
        {
            var steps = result.Plan.Steps;
            foreach (int x in LeakDetailSources(result))
                foreach (var (rule, name) in Rules(result))
                {
                    WithholdingStatistic? fullShare = rule.CompositionSummary.FirstOrDefault(c => c.Step == 0 && c.FamilyUserId == x)?.FullShare;
                    foreach (WithholdingStep step in steps.Skip(1))
                    {
                        WithholdingStatistic leak = UnitLeak(rule, step.Index, new HashSet<int> { x }, pooledOthers: false)[1];
                        string[] Row(string kind) => new[] { kind, N(step.Index), step.Label, name, N(x), Label(result, x), R(fullShare?.Mean),
                            R(fullShare?.StandardDeviation), R(leak.Mean), R(leak.StandardDeviation) };
                        yield return Row("source").Concat(Enumerable.Repeat(string.Empty, LeakDetailColumns.Length - 10)).ToArray();
                        foreach (WithholdingLeakSummary to in rule.LeakSummary.Where(s => s.Step == step.Index && s.FromFamily == x
                                && s.ToFamily is int y && y != x && (s.Fraction.Mean ?? 0) > 0)
                            .OrderByDescending(s => s.Fraction.Mean).ThenBy(s => s.ToFamily))
                        {
                            int y = to.ToFamily!.Value;
                            List<WithholdingLeakPeptide> peptides = rule.LeakPeptides.Where(p => p.Step == step.Index && p.FromFamily == x && p.ToFamily == y)
                                .OrderByDescending(p => p.Signal).ThenBy(p => p.Sequence, StringComparer.Ordinal).ThenBy(p => p.Route, StringComparer.Ordinal).ToList();
                            int distinct = peptides.Select(p => p.Sequence).Distinct(StringComparer.Ordinal).Count();
                            IReadOnlyList<string>? shared = SharedPfam(result, x, y);
                            string[] destination = Row("destination").Concat(new[] { N(y), Label(result, y), R(to.Fraction.Mean), R(to.Fraction.StandardDeviation),
                                N(peptides.Sum(p => p.IdentifiedRepresentatives)), N(peptides.Sum(p => p.DeNovoRepresentatives)), N(distinct),
                                shared == null ? "no Pfam on record" : shared.Count > 0 ? "yes" : "no", string.Join(" ", shared ?? Array.Empty<string>()) }).ToArray();
                            yield return destination.Concat(Enumerable.Repeat(string.Empty, LeakDetailColumns.Length - destination.Length)).ToArray();
                            if (distinct > LeakDetailListedSequences) continue;
                            foreach (WithholdingLeakPeptide p in peptides)
                                yield return Row("sequence").Concat(new[] { N(y), Label(result, y), string.Empty, string.Empty,
                                    N(p.IdentifiedRepresentatives), N(p.DeNovoRepresentatives), string.Empty, string.Empty, string.Empty,
                                    p.Sequence, N(p.WindowLength), p.Identities is int i ? N(i) + " of " + N(p.WindowLength) : "not found again", p.Route,
                                    string.Join(" ", p.DestinationAccessions), p.DestinationWindow }).ToArray();
                        }
                    }
                }
        }

        /// <summary>Every readout as a table. Numbers are round-trip invariant; fractions are of the stated base.</summary>
        public static IReadOnlyList<ExportTable> Tables(WithholdingLadderResult result)
        {
            ArgumentNullException.ThrowIfNull(result);
            var steps = result.Plan.Steps.ToDictionary(s => s.Index);
            string StepLabel(int step) => steps[step].Label;
            string FamilyLabel(int? family) => family is int f ? Label(result, f) : string.Empty;
            var counts = result.Counts.ToDictionary(c => c.Step);

            var tables = new List<ExportTable>
            {
                new("ladder_steps.csv", "Ladder steps",
                    new[] { "step", "step_label", "rank", "taxon_id", "taxon_name", "basis", "withheld_targets", "withheld_decoys",
                        "withheld_contaminants", "fallback_decided_targets", "undetermined_targets", "remaining_targets",
                        "identified_sequences", "identified_contained_in_full_database", "identified_kept_sequences",
                        "identified_kept_not_contained_sequences", "identified_homology_sequences",
                        "identified_homology_mapped", "de_novo_sequences", "de_novo_mapped" },
                    result.Plan.Steps.Select(s =>
                    {
                        WithholdingStepCounts c = counts.GetValueOrDefault(s.Index) ?? new WithholdingStepCounts();
                        return (IReadOnlyList<string>)new[] { N(s.Index), s.Label, s.Rank, N(s.TaxonId), s.TaxonName, s.Basis, N(s.WithheldTargets),
                            N(s.WithheldDecoys), N(s.WithheldContaminants), N(s.FallbackDecidedTargets), N(s.UndeterminedTargets),
                            N(s.RemainingTargets), N(c.IdentifiedSequences), N(c.IdentifiedContainedInFullDatabase), N(c.IdentifiedKeptSequences), N(c.IdentifiedKeptNotContainedSequences),
                            N(c.IdentifiedHomologySequences), N(c.IdentifiedHomologyMapped), N(c.DeNovoSequences), N(c.DeNovoMapped) };
                    }).ToArray()),

                new("leak_matrix.csv", "Leak matrix, mean over runs (fractions of the row family's full-database signal)",
                    new[] { "step", "step_label", "from_family_user_id", "from_family", "to", "to_family_user_id", "to_family",
                        "mean_fraction", "sd_fraction", "runs", "mean_identified_contained", "mean_identified_not_contained", "mean_identified_homology",
                        "mean_de_novo" },
                    result.LeakSummary.Select(s => (IReadOnlyList<string>)new[] { N(s.Step), StepLabel(s.Step), N(s.FromFamily),
                        FamilyLabel(s.FromFamily), s.To, N(s.ToFamily), FamilyLabel(s.ToFamily), R(s.Fraction.Mean),
                        R(s.Fraction.StandardDeviation), N(s.Fraction.RunCount), R(s.IdentifiedContained.Mean),
                        R(s.IdentifiedNotContained.Mean), R(s.IdentifiedHomology.Mean), R(s.DeNovo.Mean) }).ToArray()),

                new("leak_matrix_by_run.csv", "Leak matrix by run (ion current, measured envelope)",
                    new[] { "step", "step_label", "run", "from_family_user_id", "from_family", "to", "to_family_user_id", "base_signal",
                        "signal", "fraction", "identified_contained", "identified_not_contained", "identified_homology", "de_novo" },
                    result.Leak.Select(c => (IReadOnlyList<string>)new[] { N(c.Step), StepLabel(c.Step), c.Run, N(c.FromFamily),
                        FamilyLabel(c.FromFamily), c.To, N(c.ToFamily), R(c.BaseSignal), R(c.Signal), R(c.Fraction),
                        R(c.IdentifiedContained), R(c.IdentifiedNotContained), R(c.IdentifiedHomology), R(c.DeNovo) }).ToArray()),

                new("recovery.csv", "Recovery per family (L[X to X]) with its route split and the withheld signal brought back",
                    new[] { "step", "step_label", "family_user_id", "family", "full_signal", "mean_recovery", "sd_recovery", "runs",
                        "mean_identified_contained", "mean_identified_not_contained", "mean_identified_homology", "mean_de_novo", "mean_withheld_fraction",
                        "sd_withheld_fraction", "mean_brought_back_of_withheld", "sd_brought_back_of_withheld", "runs_with_withheld" },
                    result.Plan.Steps.SelectMany(s => result.Families.Select(f =>
                    {
                        WithholdingLeakSummary? r = result.Recovery(s.Index, f.FamilyUserId);
                        WithholdingRecallSummary? w = result.RecallSummary.FirstOrDefault(x => x.Step == s.Index && x.FamilyUserId == f.FamilyUserId);
                        return (IReadOnlyList<string>)new[] { N(s.Index), s.Label, N(f.FamilyUserId), FamilyLabel(f.FamilyUserId), R(f.FullSignal),
                            R(r?.Fraction.Mean), R(r?.Fraction.StandardDeviation), N(r?.Fraction.RunCount ?? 0),
                            R(r?.IdentifiedContained.Mean), R(r?.IdentifiedNotContained.Mean), R(r?.IdentifiedHomology.Mean), R(r?.DeNovo.Mean),
                            R(w?.WithheldFraction.Mean), R(w?.WithheldFraction.StandardDeviation),
                            R(w?.BroughtBackFraction.Mean), R(w?.BroughtBackFraction.StandardDeviation), N(w?.BroughtBackFraction.RunCount ?? 0) };
                    })).ToArray()),

                new("withheld_by_run.csv", "Signal whose every full-database target is withheld, and the part credited back to the same family",
                    new[] { "step", "step_label", "run", "family_user_id", "family", "base_signal", "withheld_identified", "withheld_de_novo",
                        "brought_back_identified", "brought_back_de_novo" },
                    result.Recall.Select(r => (IReadOnlyList<string>)new[] { N(r.Step), StepLabel(r.Step), r.Run, N(r.FamilyUserId),
                        FamilyLabel(r.FamilyUserId), R(r.BaseSignal), R(r.WithheldIdentified), R(r.WithheldDeNovo),
                        R(r.BroughtBackIdentified), R(r.BroughtBackDeNovo) }).ToArray()),

                new("composition.csv", "Composition on the run's measured signal, full database beside the step, mean over runs",
                    new[] { "step", "step_label", "part", "family_user_id", "family", "mean_full_share", "sd_full_share", "mean_step_share",
                        "sd_step_share", "runs", "mean_clr_change", "sd_clr_change", "runs_with_clr" },
                    result.CompositionSummary.Select(c => (IReadOnlyList<string>)new[] { N(c.Step), StepLabel(c.Step), c.Part, N(c.FamilyUserId),
                        FamilyLabel(c.FamilyUserId), R(c.FullShare.Mean), R(c.FullShare.StandardDeviation), R(c.StepShare.Mean),
                        R(c.StepShare.StandardDeviation), N(c.StepShare.RunCount), R(c.CenteredLogRatioChange.Mean),
                        R(c.CenteredLogRatioChange.StandardDeviation), N(c.CenteredLogRatioChange.RunCount) }).ToArray()),

                new("composition_by_run.csv", "Composition by run (ion current, measured envelope)",
                    new[] { "step", "step_label", "run", "part", "family_user_id", "family", "measured_signal", "full_signal", "step_signal",
                        "full_share", "step_share", "clr_change" },
                    result.Composition.Select(c => (IReadOnlyList<string>)new[] { N(c.Step), StepLabel(c.Step), c.Run, c.Part, N(c.FamilyUserId),
                        FamilyLabel(c.FamilyUserId), R(c.MeasuredSignal), R(c.FullSignal), R(c.StepSignal), R(c.FullShare), R(c.StepShare),
                        R(c.CenteredLogRatioChange) }).ToArray()),

                new("rule_sensitivity.csv", "Attribution rule sensitivity: same-family recovery and other-family leak under each named rule, mean over runs",
                    new[] { "step", "step_label", "rule", "minimum_homology_length", "family_user_id", "family", "mean_same_family", "sd_same_family",
                        "mean_other_families", "sd_other_families", "mean_shared", "mean_unattributed", "runs" },
                    RuleSensitivityRows(result).Select(r => (IReadOnlyList<string>)new[] { N(r.Step), StepLabel(r.Step), r.Rule, N(r.MinimumLength),
                        N(r.Family), r.Family is int f ? FamilyLabel(f) : "all families, pooled", R(r.Shares[0].Mean), R(r.Shares[0].StandardDeviation),
                        R(r.Shares[1].Mean), R(r.Shares[1].StandardDeviation), R(r.Shares[2].Mean), R(r.Shares[3].Mean), N(r.Shares[0].RunCount) }).ToArray()),

                new("rule_full_database.csv", "D150 full-database check: each part's per-run share of the measured signal with and without the minimum homology length",
                    new[] { "run", "part", "family_user_id", "family", "share_without_minimum", "share_with_minimum", "change_percentage_points" },
                    RuleFullDatabase(result).Select(c => (IReadOnlyList<string>)new[] { c.Run, c.Part, N(c.Family), FamilyLabel(c.Family),
                        R(c.Without), R(c.With), R(c.ChangePoints) }).ToArray()),

                new("leak_detail.csv", "Leak detail: every family whose leak to other families reaches 1% at a step under either homology rule, "
                    + "its destinations, the peptides behind each leak and shared Pfam domains", LeakDetailColumns, LeakDetailRows(result).ToArray()),

                new("coherence.csv", "Subcompositional coherence: Aitchison distance between the full and step subcompositions",
                    new[] { "step", "step_label", "run", "families_at_both", "families_lost", "aitchison_distance" },
                    result.Coherence.Select(c => (IReadOnlyList<string>)new[] { N(c.Step), StepLabel(c.Step), c.Run, N(c.FamiliesAtBoth),
                        N(c.FamiliesLost), R(c.AitchisonDistance) }).ToArray()),
            };
            tables.AddRange(RulePositionTables(result));
            return tables;
        }

        /// <summary>The workbook: one sheet per readout and step, the same literal cells as the CSV files.</summary>
        public static byte[] Workbook(WithholdingLadderResult result)
        {
            IReadOnlyList<ExportTable> tables = Tables(result);
            ExportTable Get(string file) => tables.Single(t => t.FileName == file);
            var sections = new List<ReportSection>();
            var sheets = new List<ReportSupplementSheet>();
            void Add(string section, string title, string sheet, ExportTable table, Func<IReadOnlyList<string>, bool>? keep = null)
            {
                if (!sections.Any(s => s.Id == section)) sections.Add(new ReportSection(section, title, Array.Empty<ReportBlock>()));
                string id = "withholding:" + sheet;
                sheets.Add(new ReportSupplementSheet(id, section, sheet, new ReportTable(id, table.Title, table.Columns,
                    table.Rows.Where(r => keep == null || keep(r)).ToArray(), result.Method)));
            }
            Add("steps", "Ladder steps", "Steps", Get("ladder_steps.csv"));
            foreach (WithholdingStep step in result.Plan.Steps)
            {
                string s = step.Index.ToString(CultureInfo.InvariantCulture);
                bool Of(IReadOnlyList<string> row) => row[0] == s;
                Add("leak", "Leak matrix", "S" + s + " Leak", Get("leak_matrix.csv"), Of);
                Add("recovery", "Recovery per family", "S" + s + " Recovery", Get("recovery.csv"), Of);
                Add("composition", "Composition", "S" + s + " Composition", Get("composition.csv"), Of);
            }
            Add("coherence", "Subcompositional coherence", "Coherence", Get("coherence.csv"));
            Add("rule", "D150 rule sensitivity", "Rule sensitivity", Get("rule_sensitivity.csv"));
            Add("rule", "D150 rule sensitivity", "Rule full database", Get("rule_full_database.csv"));
            Add("rule", "Attribution rules", "Rule definitions", Get("rule_definitions.csv"));
            Add("rule", "Attribution rules", "Rule position coverage", Get("rule_position_coverage.csv"));
            Add("rule", "Attribution rules", "Rule position sources", Get("rule_position_sources.csv"));
            Add("leak-detail", "Leak detail", "Leak detail", Get("leak_detail.csv"));
            var document = new ReportDocument { Title = "Withholding ladder", Sections = sections };
            return ReportSupplementWorkbook.BuildBytes(document, sheets);
        }
    }
}
