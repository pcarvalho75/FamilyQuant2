using FamilyQuant.Report;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace FamilyQuant
{
    /// <summary>One family the figures draw: a family the report ranks (its source User IDs), with its abbreviation,
    /// full name and stored colour.</summary>
    public sealed record WithholdingFigureUnit(string Key, string Abbreviation, string FullName, string Colour, IReadOnlySet<int> Members);

    /// <summary>The figures' families and the rest, with how they were chosen.</summary>
    public sealed record WithholdingFigureUnits(IReadOnlyList<WithholdingFigureUnit> Units, IReadOnlySet<int> Others, string Basis)
    {
        /// <summary>Ranked families not drawn, each with the reason, and the report basis in counts.</summary>
        public IReadOnlyList<string> Skipped { get; init; } = Array.Empty<string>();
        /// <summary>Families the report does not rank and does not count among its other families (a panel mapping
        /// conflict): neither drawn nor in the other-families band; the caption names them.</summary>
        public IReadOnlyList<WithholdingNotRanked> NotRanked { get; init; } = Array.Empty<WithholdingNotRanked>();
    }

    public sealed record WithholdingNotRanked(string Name, IReadOnlySet<int> Members, string Reason);

    /// <summary>Median and interquartile range of the other families' mean recoveries at one step.</summary>
    public sealed record WithholdingBand(int Step, int Count, double? Median, double? Lower, double? Upper);

    public static partial class WithholdingLadder
    {
        /// <summary>Families the figures draw on their own: the top seven of the ranking, in the seven distinct colours.</summary>
        public const int FigureLines = 7;

        /// <summary>
        /// The families the report ranks (its listed families above the threshold), each with the panel abbreviation
        /// (the panel family key) or a short family name, the report's full name and the colour stored in
        /// <see cref="FamilyClusterFile.FamilyColours"/>. Several source User IDs of one panel family form one unit.
        /// Without a stored ranking the largest families by full-database signal are used, and <c>Basis</c> says so.
        /// </summary>
        public static WithholdingFigureUnits FigureUnits(WithholdingLadderResult result, FamilyClusterFile project, QuantManifest manifest,
            int maximumUnits = FigureLines)
        {
            ArgumentNullException.ThrowIfNull(result);
            ArgumentNullException.ThrowIfNull(project);
            ArgumentNullException.ThrowIfNull(manifest);
            var families = result.Families.Select(f => f.FamilyUserId).ToHashSet();
            var units = new List<WithholdingFigureUnit>();
            var skipped = new List<string>();
            var notRanked = new List<WithholdingNotRanked>();
            string basisNote;
            ReportCompositionBasis? basis = null;
            try { basis = ReportCompositionBasis.Select(project, manifest); }
            catch (InvalidOperationException) { }
            catch (System.IO.InvalidDataException) { }

            string? PanelKey(int userId) => basis?.Map?.UserFamilies.GetValueOrDefault(userId)?.PanelFamilyKey;
            string? Colour(string key) => project.FamilyColours?.ByFamily.TryGetValue(key, out string? c) == true ? c : null;
            if (basis?.Grouping is { ListedFamilies.Count: > 0 } grouping)
            {
                // Headline order: the largest mean share first, as the report ranks them.
                foreach (FamilyRunShareSummary listed in grouping.ListedFamilies.OrderByDescending(f => f.MeanShare).ThenBy(f => f.FamilyUserId))
                {
                    IReadOnlyList<int> sources = basis.SourceUserIds.TryGetValue(listed.FamilyUserId, out IReadOnlyList<int>? ids) ? ids : new[] { listed.FamilyUserId };
                    var members = sources.Where(families.Contains).ToHashSet();
                    if (members.Count == 0) { skipped.Add("ranked family " + listed.FamilyUserId.ToString(CultureInfo.InvariantCulture) + ": no family-unique signal in the ladder"); continue; }
                    int first = sources.First(families.Contains);
                    string? panel = PanelKey(first);
                    string key = panel != null ? FamilyColours.PanelKey(panel) : FamilyColours.UserKey(first);
                    string name = basis.Labels.TryGetValue(listed.FamilyUserId, out string? n) && n.Length > 0 ? n : Label(result, first);
                    name = ProteinNameFormatting.ForNewOutput(name).Trim();
                    if (Colour(key) is not string colour) { skipped.Add("ranked family " + listed.FamilyUserId.ToString(CultureInfo.InvariantCulture) + ": no stored colour for " + key); continue; }
                    units.Add(new WithholdingFigureUnit(key, panel ?? Short(name, 16), name, colour, members));
                }
                basisNote = "the families the report ranks (listed above its threshold)";
                foreach (FamilyReportMappingConflict conflict in grouping.ConflictFamilies)
                {
                    int id = conflict.Family.FamilyUserId;
                    var members = (basis.SourceUserIds.TryGetValue(id, out IReadOnlyList<int>? ids) ? ids : new[] { id }).Where(families.Contains).ToHashSet();
                    if (members.Count == 0) continue;
                    string name = ProteinNameFormatting.ForNewOutput(basis.Labels.TryGetValue(id, out string? n) && n.Length > 0 ? n : Label(result, members.First())).Trim();
                    notRanked.Add(new WithholdingNotRanked(name, members, "panel mapping conflict: " + conflict.Reason.TrimEnd('.')));
                }
                skipped.Add("report basis: panel " + (basis.UsesPanel ? "yes" : "no") + ", one-to-one " + (basis.IsIdentity ? "yes" : "no")
                    + ", listed " + grouping.ListedFamilies.Count.ToString(CultureInfo.InvariantCulture)
                    + ", others " + grouping.OtherFamilies.Count.ToString(CultureInfo.InvariantCulture)
                    + ", conflicts " + grouping.ConflictFamilies.Count.ToString(CultureInfo.InvariantCulture)
                    + ", excluded " + grouping.ExcludedFamilies.Count.ToString(CultureInfo.InvariantCulture)
                    + ", unavailable " + grouping.UnavailableFamilies.Count.ToString(CultureInfo.InvariantCulture)
                    + ", contaminant families " + grouping.Contaminants.Families.Count.ToString(CultureInfo.InvariantCulture));
            }
            else
            {
                foreach (WithholdingFamily family in result.Families)
                {
                    if (units.Count == maximumUnits) break;
                    string? panel = PanelKey(family.FamilyUserId);
                    string key = panel != null ? FamilyColours.PanelKey(panel) : FamilyColours.UserKey(family.FamilyUserId);
                    if (Colour(key) is not string colour) continue;
                    string name = Label(result, family.FamilyUserId);
                    units.Add(new WithholdingFigureUnit(key, panel ?? Short(name, 16), name, colour, new HashSet<int> { family.FamilyUserId }));
                }
                basisNote = "the " + units.Count.ToString(CultureInfo.InvariantCulture)
                    + " largest families by full-database signal (the project stores no report ranking)";
            }
            // Only the top of the ranking is drawn on its own; the rest of the ranked families join the other families.
            if (units.Count > maximumUnits)
            {
                skipped.Add("ranked but drawn with the other families: " + string.Join(", ", units.Skip(maximumUnits).Select(u => u.Abbreviation)));
                units = units.Take(maximumUnits).ToList();
            }
            var shown = units.SelectMany(u => u.Members).Concat(notRanked.SelectMany(n => n.Members)).ToHashSet();
            return new WithholdingFigureUnits(units, families.Where(id => !shown.Contains(id)).ToHashSet(), basisNote) { Skipped = skipped, NotRanked = notRanked };
        }

        /// <summary>A figure label for a family without a panel abbreviation: its leading whole words up to the given
        /// length, or the first word shortened.</summary>
        private static string Short(string text, int characters)
        {
            string[] words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            string label = string.Empty;
            foreach (string word in words)
            {
                string next = label.Length == 0 ? word : label + " " + word;
                if (next.Length > characters) break;
                label = next;
            }
            return label.Length > 0 ? label : text.Substring(0, Math.Min(text.Length, characters - 3)).TrimEnd() + "...";
        }

        /// <summary>Per run, the members' full-database signal still credited to any member, over the members' signal;
        /// mean and sample SD over runs. For one family this is L[X to X].</summary>
        public static WithholdingStatistic UnitRecovery(WithholdingLadderResult result, int step, IReadOnlySet<int> members)
        {
            ArgumentNullException.ThrowIfNull(result);
            return WithholdingStatistic.Of(result.Leak.Where(c => c.Step == step && members.Contains(c.FromFamily) && c.BaseSignal > 0)
                .GroupBy(c => c.Run, StringComparer.Ordinal)
                .Select(run => run.Where(c => c.ToFamily is int to && members.Contains(to)).Sum(c => c.Signal)
                    / run.GroupBy(c => c.FromFamily).Sum(g => g.First().BaseSignal)));
        }

        /// <summary>Destination shares of a unit, pooled per run then averaged: "same family" is any member.</summary>
        public static IReadOnlyList<WithholdingStatistic> UnitLeak(WithholdingLadderResult result, int step, IReadOnlySet<int> members, bool pooledOthers)
        {
            ArgumentNullException.ThrowIfNull(result);
            var runs = result.Leak.Where(c => c.Step == step && members.Contains(c.FromFamily) && c.BaseSignal > 0)
                .GroupBy(c => c.Run, StringComparer.Ordinal).ToList();
            // For the pooled other-families row "same family" stays each family's own; for a unit it is any member.
            int Column(WithholdingLeakCell c) => pooledOthers ? HeatMapColumn(c)
                : c.ToFamily is int to && members.Contains(to) ? 0 : c.ToFamily != null ? 1 : HeatMapColumn(c);
            return HeatMapColumns.Select((_, column) => WithholdingStatistic.Of(runs.Select(run =>
                run.Where(c => Column(c) == column).Sum(c => c.Signal) / run.GroupBy(c => c.FromFamily).Sum(g => g.First().BaseSignal)))).ToArray();
        }

        /// <summary>The families' pooled full-database family-unique signal still credited to the same family at a step,
        /// split by how it was credited: exact containment (<see cref="WithholdingRoute.IdentifiedContained"/>), homology
        /// (identified peptides credited through proteins that do not contain them: <see cref="WithholdingRoute.IdentifiedNotContained"/>
        /// and <see cref="WithholdingRoute.IdentifiedHomology"/>, also returned apart) and de novo. Per run, then the mean
        /// and sample SD over runs.</summary>
        public static (WithholdingStatistic Exact, WithholdingStatistic Homology, WithholdingStatistic DeNovo,
            WithholdingStatistic KeptNotContained, WithholdingStatistic AllWithheld) RouteSplit(
            WithholdingLadderResult result, int step, IReadOnlySet<int> families)
        {
            ArgumentNullException.ThrowIfNull(result);
            var runs = result.Leak.Where(c => c.Step == step && families.Contains(c.FromFamily) && c.BaseSignal > 0)
                .GroupBy(c => c.Run, StringComparer.Ordinal).ToList();
            double Base(IGrouping<string, WithholdingLeakCell> run) => run.GroupBy(c => c.FromFamily).Sum(g => g.First().BaseSignal);
            WithholdingStatistic Part(Func<WithholdingLeakCell, double> route) => WithholdingStatistic.Of(runs.Select(run =>
                run.Where(c => c.ToFamily == c.FromFamily).Sum(route) / Base(run)));
            return (Part(c => c.IdentifiedContained), Part(c => c.IdentifiedNotContained + c.IdentifiedHomology), Part(c => c.DeNovo),
                Part(c => c.IdentifiedNotContained), Part(c => c.IdentifiedHomology));
        }

        /// <summary>Single families outside a unit that received at least <paramref name="minimum"/> of the unit's
        /// full-database signal at a step (mean over runs), largest first.</summary>
        public static IReadOnlyList<(int Family, WithholdingStatistic Share)> LeakDestinations(WithholdingLadderResult result, int step,
            IReadOnlySet<int> members, double minimum)
        {
            ArgumentNullException.ThrowIfNull(result);
            var runs = result.Leak.Where(c => c.Step == step && members.Contains(c.FromFamily) && c.BaseSignal > 0)
                .GroupBy(c => c.Run, StringComparer.Ordinal).ToList();
            return runs.SelectMany(r => r).Where(c => c.ToFamily is int to && !members.Contains(to)).Select(c => c.ToFamily!.Value).Distinct()
                .Select(to => (Family: to, Share: WithholdingStatistic.Of(runs.Select(run =>
                    run.Where(c => c.ToFamily == to).Sum(c => c.Signal) / run.GroupBy(c => c.FromFamily).Sum(g => g.First().BaseSignal)))))
                .Where(d => d.Share.Mean >= minimum).OrderByDescending(d => d.Share.Mean).ThenBy(d => d.Family).ToArray();
        }

        /// <summary>A family named where a leak goes: its panel abbreviation, else its full protein name; when several
        /// families share that name, the UniProt accession of its first member follows it.</summary>
        public static string FamilyFigureName(FamilyClusterFile project, QuantManifest manifest, int family)
        {
            ArgumentNullException.ThrowIfNull(project);
            ArgumentNullException.ThrowIfNull(manifest);
            try
            {
                if (ReportCompositionBasis.Select(project, manifest).Map?.UserFamilies.GetValueOrDefault(family)?.PanelFamilyKey is string key) return key;
            }
            catch (InvalidOperationException) { }
            catch (System.IO.InvalidDataException) { }
            var targets = project.MyExtendedFastaItems.Where(p => p != null && !SequenceLabels.IsDecoy(p.SequenceIdentifier ?? string.Empty)).ToList();
            Dictionary<int, string> names = FamilyNaming.Names(targets).ToDictionary(p => p.Key, p => ProteinNameFormatting.ForNewOutput(p.Value).Trim());
            string name = names.GetValueOrDefault(family, string.Empty);
            if (name.Length == 0) name = "family " + family.ToString(CultureInfo.InvariantCulture);
            if (names.Count(p => string.Equals(p.Value, name, StringComparison.Ordinal)) > 1
                && targets.FirstOrDefault(p => p.UserID == family) is { } member)
                name += " (" + FamilyNaming.Accession(member.SequenceIdentifier) + ")";
            return name;
        }

        /// <summary>Median and interquartile range (linear interpolation between order statistics) of the per-family mean
        /// recoveries of the given families at each step.</summary>
        public static IReadOnlyList<WithholdingBand> OthersBand(WithholdingLadderResult result, IReadOnlySet<int> others)
        {
            ArgumentNullException.ThrowIfNull(result);
            return result.Plan.Steps.Select(step =>
            {
                double[] values = others.Select(id => result.Recovery(step.Index, id)?.Fraction.Mean).Where(v => v.HasValue)
                    .Select(v => v!.Value).OrderBy(v => v).ToArray();
                return new WithholdingBand(step.Index, values.Length, Quantile(values, .5), Quantile(values, .25), Quantile(values, .75));
            }).ToArray();
        }

        private static double? Quantile(double[] sorted, double p)
        {
            if (sorted.Length == 0) return null;
            double h = (sorted.Length - 1) * p;
            int low = (int)Math.Floor(h);
            return sorted[low] + (h - low) * (sorted[Math.Min(low + 1, sorted.Length - 1)] - sorted[low]);
        }

        /// <summary>Whole percent, or "&lt; 1" for a positive value below one half percent.</summary>
        public static string CellPercent(double? fraction) => fraction is not double f ? "n/a"
            : f > 0 && f < .005 ? "< 1" : Math.Round(100 * f, MidpointRounding.AwayFromZero).ToString("0", CultureInfo.InvariantCulture);

        private static string Pm(WithholdingStatistic s) => s.Mean is double m
            ? (100 * m).ToString("0.0", CultureInfo.InvariantCulture) + (s.StandardDeviation is double sd ? " +/- " + (100 * sd).ToString("0.0", CultureInfo.InvariantCulture) : "")
            : "n/a";

        private static string Table(IReadOnlyList<string> header, IEnumerable<IReadOnlyList<string>> rows)
        {
            var all = new[] { header }.Concat(rows).ToList();
            int[] widths = Enumerable.Range(0, header.Count).Select(i => all.Max(r => r[i].Length)).ToArray();
            var text = new StringBuilder();
            foreach (IReadOnlyList<string> row in all)
                text.Append(string.Join("  ", row.Select((cell, i) => i == row.Count - 1 ? cell : cell.PadRight(widths[i])))).Append("\r\n");
            return text.ToString();
        }

        private static string SampleText(WithholdingLadderResult result) =>
            (result.Plan.SampleName.Length > 0 ? result.Plan.SampleName + ", " : "") + "taxon " + result.Plan.SampleTaxonId.ToString(CultureInfo.InvariantCulture);

        private static string LadderText(WithholdingLadderResult result)
        {
            string[] steps = result.Plan.Steps.Skip(1).Select(s => s.Rank + (s.TaxonName.Length > 0 ? " (" + s.TaxonName + ")" : "")).ToArray();
            return steps.Length <= 1 ? string.Join("", steps) : string.Join(", ", steps.Take(steps.Length - 1)) + " and " + steps[^1];
        }

        private static string ShareText(double? fraction) => fraction is not double f ? "n/a"
            : f > 0 && f < .0005 ? "< 0.1" : (100 * f).ToString("0.0", CultureInfo.InvariantCulture);

        private static string NotRankedText(WithholdingLadderResult result, WithholdingFigureUnits units) => units.NotRanked.Count == 0 ? string.Empty
            : "Not drawn: " + string.Join("; ", units.NotRanked.Select(n => n.Name + " (" + n.Reason + ", "
                + ShareText(FullMeasuredShare(result, n.Members)) + "% of the measured ion current; recovery "
                + string.Join(", ", result.Plan.Steps.Skip(1).Select(s => Pm(UnitRecovery(result, s.Index, n.Members)))) + ")")) + ". ";

        private static string LineageText(WithholdingLadderResult result) => result.Plan.UniProtRelease.Length > 0
            ? "Lineages from UniProt taxonomy, release " + result.Plan.UniProtRelease + "."
            : "Lineages unavailable; species by OX= and genus by the first word of OS= in the database headers.";

        private static string EntriesText(WithholdingLadderResult result) => string.Join("; ", result.Plan.Steps.Skip(1).Select(s =>
            s.Label.ToLowerInvariant() + " " + s.WithheldTargets.ToString("N0", CultureInfo.InvariantCulture)))
            + " of " + result.Plan.Steps[0].RemainingTargets.ToString("N0", CultureInfo.InvariantCulture) + " target entries";

        private static string Whole(double? fraction) => fraction is double f ? (100 * f).ToString("0.0", CultureInfo.InvariantCulture) : "n/a";

        /// <summary>The recovery figure's caption (panels A and C): title, definitions and the per-step tables.</summary>
        public static string RecoveryCaption(WithholdingLadderResult result, WithholdingFigureUnits units)
        {
            ArgumentNullException.ThrowIfNull(result);
            ArgumentNullException.ThrowIfNull(units);
            string runs = result.Runs.Count.ToString(CultureInfo.InvariantCulture);
            var families = result.Families.Select(f => f.FamilyUserId).ToHashSet();
            var routes = result.Plan.Steps.Select(s => RouteSplit(result, s.Index, families)).ToArray();
            // The homology route's first part is given apart unless it is exactly 0 at every step, the rule the leak maps' columns follow.
            bool keptNotContained = routes.Any(r => (r.KeptNotContained.Mean ?? 0) > 0);
            var text = new StringBuilder();
            text.Append("Recovery per protein family across the withholding ladder (sample ").Append(SampleText(result)).Append(").\r\n\r\n");
            text.Append("Proteins of the sample's ").Append(LadderText(result)).Append(" were withheld in turn from attribution only (entries withheld: ")
                .Append(EntriesText(result)).Append("): every peptide feature, its ion current and the families of the full database were kept. ")
                .Append("The PSM route under a reduced database is not tested; it needs a new database search. ")
                .Append("A: recovery is the share of a family's full-database family-unique ion current (isotope envelope) still credited to the same family at a step. ")
                .Append("Points are the mean of ").Append(runs).Append(" runs; whiskers are one sample SD. Lines: the top ")
                .Append(units.Units.Count.ToString(CultureInfo.InvariantCulture)).Append(" of ").Append(units.Basis)
                .Append(", in their project colours, labelled with the panel abbreviation and the value at the last step. Grey: the other ")
                .Append(units.Others.Count.ToString(CultureInfo.InvariantCulture))
                .Append(" families: the dashed line is their pooled recovery (their pooled full-database signal still credited to the same family, the base of panel B's ")
                .Append("other-families row and of C); the median and interquartile range of their per-family mean recoveries are in the table. ")
                .Append("C (no axis; each bar is 100% of the families' full-database signal, under its step in A): the signal of all ")
                .Append(result.Families.Count.ToString(CultureInfo.InvariantCulture))
                .Append(" families still credited to its own family at each step, as a share of their pooled full-database signal, split by how the peptide was credited: ")
                .Append("exact containment (an identified peptide on the identified rule, a protein the rule reached in the full database remaining, ")
                .Append("and a protein the rule reaches at the step containing it exactly, I and L read alike), homology (an identified peptide credited by sequence ")
                .Append("similarity instead: either a protein the rule reached in the full database remains but none the rule reaches at the step contains the peptide, ")
                .Append("so the best-scoring homologous windows carry it, as in the full attribution, or every protein the rule reached in the full database was withheld ")
                .Append("and the peptide was searched again with the stored de novo homology options; ")
                .Append(keptNotContained ? "the table gives the two apart" : "the first is exactly 0 at every step here").Append(") and de novo (de novo peptides ")
                .Append("mapped by homology), in ink and a gold ramp kept out of the family colours; the outlined rest of the bar was not recovered ")
                .Append("(credited to another family, shared or unattributed). Mean of ").Append(runs).Append(" runs. ")
                .Append("Numbers on the bars are whole percents of each route's mean, halves rounded away from zero, and \"< 1\" is above 0 and below 0.5%; ")
                .Append("the table gives one decimal. Each value is rounded on its own and no closing rule is applied, so the printed values of a step ")
                .Append("may not add up to 100. ")
                .Append(NotRankedText(result, units)).Append(LineageText(result)).Append("\r\n\r\n");
            text.Append("A. Recovery, % (mean +/- SD over ").Append(runs).Append(" runs)\r\n");
            var header = new[] { "Family", "Name" }.Concat(result.Plan.Steps.Select(s => s.Label)).ToArray();
            var rows = units.Units.Select(u => (IReadOnlyList<string>)new[] { u.Abbreviation, u.FullName }
                .Concat(result.Plan.Steps.Select(s => Pm(UnitRecovery(result, s.Index, u.Members)))).ToArray()).ToList();
            IReadOnlyList<WithholdingBand> band = OthersBand(result, units.Others);
            if (units.Others.Count > 0)
                rows.Add(new[] { "Other", "Other families, n = " + units.Others.Count.ToString(CultureInfo.InvariantCulture) + ", pooled" }
                    .Concat(result.Plan.Steps.Select(s => Pm(UnitLeak(result, s.Index, units.Others, pooledOthers: true)[0]))).ToArray());
            if (units.Others.Count > 0)
                rows.Add(new[] { "Other", "Other families, n = " + units.Others.Count.ToString(CultureInfo.InvariantCulture) + ", median [IQR]" }
                    .Concat(band.Select(b => b.Median is double m ? (100 * m).ToString("0.0", CultureInfo.InvariantCulture) + " [" + (100 * b.Lower!.Value).ToString("0.0", CultureInfo.InvariantCulture)
                        + ", " + (100 * b.Upper!.Value).ToString("0.0", CultureInfo.InvariantCulture) + "]" : "n/a")).ToArray());
            text.Append(Table(header, rows));
            text.Append("\r\nC. All families' signal still credited to its family, % of their pooled full-database signal (mean over ").Append(runs)
                .Append(keptNotContained ? " runs; the homology row is the sum of the two indented rows under it)\r\n" : " runs)\r\n");
            var routeRows = new List<IReadOnlyList<string>>
            {
                new[] { "exact containment" }.Concat(routes.Select(r => Whole(r.Exact.Mean))).ToArray(),
                new[] { "homology" }.Concat(routes.Select(r => Whole(r.Homology.Mean))).ToArray(),
            };
            if (keptNotContained)
            {
                routeRows.Add(new[] { "  target kept, not contained" }.Concat(routes.Select(r => Whole(r.KeptNotContained.Mean))).ToArray());
                routeRows.Add(new[] { "  every target withheld" }.Concat(routes.Select(r => Whole(r.AllWithheld.Mean))).ToArray());
            }
            routeRows.Add(new[] { "de novo" }.Concat(routes.Select(r => Whole(r.DeNovo.Mean))).ToArray());
            routeRows.Add(new[] { "not recovered" }.Concat(routes.Select(r => Whole(1 - (r.Exact.Mean ?? 0) - (r.Homology.Mean ?? 0) - (r.DeNovo.Mean ?? 0)))).ToArray());
            text.Append(Table(new[] { "Route" }.Concat(result.Plan.Steps.Select(s => s.Label)).ToArray(), routeRows));
            return text.ToString();
        }

        /// <summary>The leak maps' caption (panel B, one map per withholding step): title, definitions, the columns left
        /// out and why, the named destinations of leaks of 1% or more, and the values with their SD.</summary>
        public static string LeakCaption(WithholdingLadderResult result, WithholdingFigureUnits units, Func<int, IReadOnlyList<int>> shownColumns,
            Func<int, string> familyLabel)
        {
            ArgumentNullException.ThrowIfNull(result);
            ArgumentNullException.ThrowIfNull(units);
            ArgumentNullException.ThrowIfNull(shownColumns);
            ArgumentNullException.ThrowIfNull(familyLabel);
            string runs = result.Runs.Count.ToString(CultureInfo.InvariantCulture);
            var rows = units.Units.Select(u => (Label: u.Abbreviation, Name: u.FullName, Members: u.Members, Pooled: false)).ToList();
            if (units.Others.Count > 0)
                rows.Add(("Other", "Other families, n = " + units.Others.Count.ToString(CultureInfo.InvariantCulture), units.Others, true));
            var steps = result.Plan.Steps.Skip(1).ToList();
            var text = new StringBuilder();
            text.Append("Where each family's ion current goes at each step of the withholding ladder (sample ").Append(SampleText(result)).Append(").\r\n\r\n");
            text.Append("One map per step (").Append(LadderText(result)).Append(" withheld; entries withheld: ").Append(EntriesText(result)).Append("). Rows: the top ")
                .Append(units.Units.Count.ToString(CultureInfo.InvariantCulture)).Append(" of ").Append(units.Basis)
                .Append(", and one row pooling the other ").Append(units.Others.Count.ToString(CultureInfo.InvariantCulture))
                .Append(" families. Cells: mean over ").Append(runs).Append(" runs of the share (%) of the row's full-database family-unique ion current (isotope envelope) ")
                .Append("credited after withholding to the same family, to one other family, or to no family (unattributed). ")
                .Append("Same family and unattributed are on a neutral scale; other families on a warm scale that is full at 25%. Cells are whole percents of the mean, ")
                .Append("halves rounded away from zero, and \"< 1\" is above 0 and below 0.5%; each is rounded on its own, so a row's printed cells may not add up to 100. ");
            string Steps(IEnumerable<WithholdingStep> list) => string.Join(" and ", list.Select(s => s.Label.ToLowerInvariant()));
            var withoutContaminants = steps.Where(s => !shownColumns(s.Index).Contains(4)).ToList();
            var withoutShared = steps.Where(s => !shownColumns(s.Index).Contains(2)).ToList();
            if (withoutContaminants.Count == steps.Count) text.Append("No signal moved to contaminants. ");
            else if (withoutContaminants.Count > 0)
                text.Append("The contaminants column appears only where a cell is above 0; no signal moved to contaminants at the ").Append(Steps(withoutContaminants)).Append(" step").Append(withoutContaminants.Count > 1 ? "s" : "").Append(". ");
            if (withoutShared.Count == steps.Count) text.Append("No signal was shared by two or more families. ");
            else if (withoutShared.Count > 0)
                text.Append("The shared column (two or more families) appears only where a cell is above 0; no signal was shared at the ").Append(Steps(withoutShared))
                    .Append(" step").Append(withoutShared.Count > 1 ? "s" : "").Append(". ");
            var notes = new List<string>();
            foreach (var r in rows.Where(r => !r.Pooled))
                foreach (WithholdingStep s in steps)
                {
                    var destinations = LeakDestinations(result, s.Index, r.Members, .01);
                    if (destinations.Count == 0) continue;
                    notes.Add(((char)('a' + notes.Count)).ToString() + ": " + r.Label + " to " + string.Join(", ", destinations.Select(d => familyLabel(d.Family)
                        + " " + Whole(d.Share.Mean) + "%")) + " at the " + s.Label.ToLowerInvariant() + " step");
                }
            if (notes.Count > 0) text.Append("Leaks of 1% or more to one family, lettered in the cells: ").Append(string.Join("; ", notes)).Append(". ");
            text.Append("Proteins were withheld from attribution only; the PSM route under a reduced database is not tested. ")
                .Append(NotRankedText(result, units)).Append(LineageText(result)).Append("\r\n");
            foreach (WithholdingStep s in steps)
            {
                text.Append("\r\n").Append(s.Label).Append(s.TaxonName.Length > 0 ? " " + s.TaxonName : "").Append(" withheld. Share, % (mean +/- SD over ").Append(runs)
                    .Append(" runs); Measured: the row's share of the measured ion current in the full database\r\n");
                var header = new[] { "Family", "Name" }.Concat(HeatMapColumns).Append("Measured").ToArray();
                text.Append(Table(header, rows.Select(r => (IReadOnlyList<string>)new[] { r.Label, r.Name }
                    .Concat(UnitLeak(result, s.Index, r.Members, r.Pooled).Select(Pm))
                    .Append(ShareText(FullMeasuredShare(result, r.Members))).ToArray())));
            }
            return text.ToString();
        }
    }
}
