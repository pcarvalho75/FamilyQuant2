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
        /// <summary>Families drawn when the project stores no report ranking: the largest by full-database signal.</summary>
        public const int UnrankedFigureFamilies = 8;

        /// <summary>
        /// The families the report ranks (its listed families above the threshold), each with the panel abbreviation
        /// (the panel family key) or a short family name, the report's full name and the colour stored in
        /// <see cref="FamilyClusterFile.FamilyColours"/>. Several source User IDs of one panel family form one unit.
        /// Without a stored ranking the largest families by full-database signal are used, and <c>Basis</c> says so.
        /// </summary>
        public static WithholdingFigureUnits FigureUnits(WithholdingLadderResult result, FamilyClusterFile project, QuantManifest manifest)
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
                    if (units.Count == UnrankedFigureFamilies) break;
                    string? panel = PanelKey(family.FamilyUserId);
                    string key = panel != null ? FamilyColours.PanelKey(panel) : FamilyColours.UserKey(family.FamilyUserId);
                    if (Colour(key) is not string colour) continue;
                    string name = Label(result, family.FamilyUserId);
                    units.Add(new WithholdingFigureUnit(key, panel ?? Short(name, 16), name, colour, new HashSet<int> { family.FamilyUserId }));
                }
                basisNote = "the " + units.Count.ToString(CultureInfo.InvariantCulture)
                    + " largest families by full-database signal (the project stores no report ranking)";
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

        /// <summary>The recovery figure's caption: title, definitions and the per-step table.</summary>
        public static string RecoveryCaption(WithholdingLadderResult result, WithholdingFigureUnits units)
        {
            ArgumentNullException.ThrowIfNull(result);
            ArgumentNullException.ThrowIfNull(units);
            string runs = result.Runs.Count.ToString(CultureInfo.InvariantCulture);
            var text = new StringBuilder();
            text.Append("Recovery per protein family across the withholding ladder (sample ").Append(SampleText(result)).Append(").\r\n\r\n");
            text.Append("Proteins of the sample's ").Append(LadderText(result)).Append(" were withheld in turn from attribution only: every peptide feature, ")
                .Append("its ion current and the families of the full database were kept. The PSM route under a reduced database is not tested; it needs a new database search. ")
                .Append("Recovery is the share of a family's full-database family-unique ion current (isotope envelope) still credited to the same family at a step. ")
                .Append("Points are the mean of ").Append(runs).Append(" runs; whiskers are one sample SD. Lines: ").Append(units.Basis)
                .Append(", in their project colours, labelled with the panel abbreviation and the value at the last step. Grey: the other ")
                .Append(units.Others.Count.ToString(CultureInfo.InvariantCulture))
                .Append(" families, median (line) and interquartile range (band) of their per-family mean recovery. ").Append(NotRankedText(result, units))
                .Append(LineageText(result)).Append("\r\n\r\n");
            text.Append("Recovery, % (mean +/- SD over ").Append(runs).Append(" runs)\r\n");
            var header = new[] { "Family", "Name" }.Concat(result.Plan.Steps.Select(s => s.Label)).ToArray();
            var rows = units.Units.Select(u => (IReadOnlyList<string>)new[] { u.Abbreviation, u.FullName }
                .Concat(result.Plan.Steps.Select(s => Pm(UnitRecovery(result, s.Index, u.Members)))).ToArray()).ToList();
            IReadOnlyList<WithholdingBand> band = OthersBand(result, units.Others);
            if (units.Others.Count > 0)
                rows.Add(new[] { "Other", "Other families, n = " + units.Others.Count.ToString(CultureInfo.InvariantCulture) + ", median [IQR]" }
                    .Concat(band.Select(b => b.Median is double m ? (100 * m).ToString("0.0", CultureInfo.InvariantCulture) + " [" + (100 * b.Lower!.Value).ToString("0.0", CultureInfo.InvariantCulture)
                        + ", " + (100 * b.Upper!.Value).ToString("0.0", CultureInfo.InvariantCulture) + "]" : "n/a")).ToArray());
            text.Append(Table(header, rows));
            return text.ToString();
        }

        /// <summary>The leak heat map's caption: title, definitions and the values with their SD.</summary>
        public static string LeakCaption(WithholdingLadderResult result, WithholdingFigureUnits units, int step)
        {
            ArgumentNullException.ThrowIfNull(result);
            ArgumentNullException.ThrowIfNull(units);
            WithholdingStep s = result.Plan.Steps.Single(x => x.Index == step);
            string runs = result.Runs.Count.ToString(CultureInfo.InvariantCulture);
            var text = new StringBuilder();
            text.Append("Where each family's ion current goes with the sample's ").Append(s.Rank).Append(s.TaxonName.Length > 0 ? " (" + s.TaxonName + ")" : "")
                .Append(" withheld (sample ").Append(SampleText(result)).Append(").\r\n\r\n");
            text.Append("Rows: ").Append(units.Basis).Append(", and one row pooling the other ").Append(units.Others.Count.ToString(CultureInfo.InvariantCulture))
                .Append(" families. Cells: mean over ").Append(runs).Append(" runs of the share (%) of the row's full-database family-unique ion current (isotope envelope) ")
                .Append("credited after withholding to the same family, to one other family, to two or more families (shared), to no family (unattributed) or to a family of contaminants. ")
                .Append("Each row adds up to 100% before rounding; \"< 1\" is above 0 and below 0.5%. Proteins were withheld from attribution only; the PSM route under a reduced database is not tested. ")
                .Append(NotRankedText(result, units)).Append(LineageText(result)).Append("\r\n\r\n");
            text.Append("Share, % (mean +/- SD over ").Append(runs).Append(" runs); Measured: the row's share of the measured ion current in the full database\r\n");
            var header = new[] { "Family", "Name" }.Concat(HeatMapColumns).Append("Measured").ToArray();
            var rows = units.Units.Select(u => (Label: u.Abbreviation, Name: u.FullName, Members: u.Members, Pooled: false)).ToList();
            if (units.Others.Count > 0)
                rows.Add(("Other", "Other families, n = " + units.Others.Count.ToString(CultureInfo.InvariantCulture), units.Others, true));
            text.Append(Table(header, rows.Select(r => (IReadOnlyList<string>)new[] { r.Label, r.Name }
                .Concat(UnitLeak(result, step, r.Members, r.Pooled).Select(Pm))
                .Append(ShareText(FullMeasuredShare(result, r.Members))).ToArray())));
            return text.ToString();
        }
    }
}
