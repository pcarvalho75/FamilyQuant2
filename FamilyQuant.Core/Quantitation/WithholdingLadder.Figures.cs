using FamilyQuant.Report;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace FamilyQuant
{
    public static partial class WithholdingLadder
    {
        /// <summary>Families drawn in their own colours and labelled; the rest are pooled or drawn in the neutral grey.</summary>
        public const int FigureFamilies = 8;
        private const string Ink = "#222222", Muted = "#666666", Rule = "#D9D9D9";

        private static string Percent(double? fraction) => fraction is double f
            ? (100 * f).ToString(Math.Abs(100 * f - Math.Round(100 * f)) < .05 ? "0" : "0.0", CultureInfo.InvariantCulture) + "%" : "n/a";

        private static string Short(string text, int characters) =>
            text.Length <= characters ? text : text.Substring(0, Math.Max(1, characters - 3)).TrimEnd() + "...";

        private static string Sample(WithholdingLadderResult result) => result.Plan.SampleName.Length > 0 ? result.Plan.SampleName
            : "taxon " + result.Plan.SampleTaxonId.ToString(CultureInfo.InvariantCulture);

        /// <summary>A family colour mixed with white, for a cell whose value is the given fraction.</summary>
        private static string Tint(string colour, double fraction)
        {
            double f = Math.Clamp(fraction, 0, 1);
            int Channel(int at) => (int)Math.Round(255 - (255 - int.Parse(colour.Substring(at, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture)) * f);
            return "#" + string.Concat(new[] { 1, 3, 5 }.Select(at => Channel(at).ToString("X2", CultureInfo.InvariantCulture)));
        }

        /// <summary>Recovery per family against the ladder step: one line per family joining the run means, with SD
        /// whiskers. The largest families by full-database signal are drawn in their colours and labelled at the line
        /// ends; the others are thin neutral lines.</summary>
        public static PublicationFigure RecoveryFigure(WithholdingLadderResult result, Func<int, string> label, Func<int, string?> colour)
        {
            ArgumentNullException.ThrowIfNull(result);
            IReadOnlyList<WithholdingRecoverySeries> series = RecoverySeries(result);
            var shown = series.Take(FigureFamilies).Where(s => colour(s.FamilyUserId) != null).ToList();
            var others = series.Except(shown).ToList();
            var figure = new PublicationFigure(PublicationSize.DoubleColumn, 112, "Recovery per family across the withholding ladder");
            double left = 44, right = 330, top = 56, bottom = 262;
            int steps = result.Plan.Steps.Count;
            double X(int i) => steps == 1 ? (left + right) / 2 : left + (right - left) * i / (steps - 1);
            double Y(double fraction) => bottom - (bottom - top) * Math.Clamp(fraction, 0, 1);

            figure.Text(14, 18, "Recovery per family across the withholding ladder", 10, bold: true);
            figure.Text(14, 31, "Sample " + Sample(result) + ". Share of each family's full-database ion current still credited to it, mean of "
                + result.Runs.Count.ToString(CultureInfo.InvariantCulture) + " runs (whiskers: SD).", 7.5, fill: Muted);
            figure.Text(14, 41, "Taxa withheld from attribution only; the peptide features and the families are those of the full database.", 7.5, fill: Muted);
            for (int i = 0; i <= 4; i++)
            {
                double y = Y(i / 4.0);
                figure.Line(left, y, right, y, Rule, .4);
                figure.Text(left - 5, y + 2.5, (25 * i).ToString(CultureInfo.InvariantCulture) + "%", 7, "end", Muted);
            }
            for (int i = 0; i < steps; i++)
            {
                WithholdingStep step = result.Plan.Steps[i];
                figure.Text(X(i), bottom + 13, step.Label, 7.5, "middle", Ink, true);
                if (step.TaxonName.Length > 0) figure.Text(X(i), bottom + 23, Short(step.TaxonName, 26), 7, "middle", Muted);
            }

            void Draw(WithholdingRecoverySeries line, string stroke, double width, bool marks)
            {
                for (int i = 0; i < line.Points.Count; i++)
                {
                    if (line.Points[i].Mean is not double mean) continue;
                    if (i > 0 && line.Points[i - 1].Mean is double previous) figure.Line(X(i - 1), Y(previous), X(i), Y(mean), stroke, width);
                    if (!marks) continue;
                    if (line.Points[i].StandardDeviation is double sd && sd > 0)
                        figure.Line(X(i), Y(mean - sd), X(i), Y(mean + sd), stroke, .6);
                    figure.Circle(X(i), Y(mean), 1.9, stroke);
                }
            }
            string grey = FamilyColours.Neutral("others");
            foreach (WithholdingRecoverySeries line in others) Draw(line, grey, .35, false);
            foreach (WithholdingRecoverySeries line in shown.AsEnumerable().Reverse()) Draw(line, colour(line.FamilyUserId)!, 1.3, true);

            // Direct labels at the line ends, nudged apart so none overlaps and none leaves the plot.
            var ends = shown.Select(s => (Y: Y(s.Points.LastOrDefault(p => p.Mean.HasValue)?.Mean ?? 0), Series: s)).OrderBy(e => e.Y).ToList();
            double[] at = ends.Select(e => e.Y).ToArray();
            for (int i = 1; i < at.Length; i++) at[i] = Math.Max(at[i], at[i - 1] + 9);
            if (at.Length > 0) at[^1] = Math.Min(at[^1], bottom + 2);
            for (int i = at.Length - 2; i >= 0; i--) at[i] = Math.Min(at[i], at[i + 1] - 9);
            for (int i = 0; i < ends.Count; i++)
            {
                WithholdingRecoverySeries s = ends[i].Series;
                string text = Short(label(s.FamilyUserId), 34) + "  " + Percent(s.Points.LastOrDefault(p => p.Mean.HasValue)?.Mean);
                figure.Text(right + 8, at[i] + 2.5, text, 7, fill: colour(s.FamilyUserId)!);
            }
            if (others.Count > 0)
                figure.Text(14, 302, "Thin grey lines: " + others.Count.ToString(CultureInfo.InvariantCulture)
                    + " smaller families. Every family's values are in recovery.csv.", 7, fill: Muted);
            return figure;
        }

        /// <summary>The leak matrix of one step as a heat map: rows are the largest full-database families and one pooled
        /// row for the rest, columns the destinations, cells the mean share of the row's full-database ion current, tinted
        /// in the row family's colour. The right column gives the row's full-database share of the measured ion current.</summary>
        public static PublicationFigure LeakHeatMapFigure(WithholdingLadderResult result, int step, Func<int, string> label, Func<int, string?> colour)
        {
            ArgumentNullException.ThrowIfNull(result);
            WithholdingStep s = result.Plan.Steps.Single(x => x.Index == step);
            var shown = result.Families.Take(FigureFamilies).Where(f => colour(f.FamilyUserId) != null).Select(f => f.FamilyUserId).ToList();
            var pooled = result.Families.Select(f => f.FamilyUserId).Except(shown).ToHashSet();
            var rows = shown.Select(id => (Label: label(id), Colour: colour(id)!, Families: (IReadOnlySet<int>)new HashSet<int> { id })).ToList();
            if (pooled.Count > 0)
                rows.Add(("Other " + pooled.Count.ToString(CultureInfo.InvariantCulture) + " families, pooled", FamilyColours.Neutral("others"), pooled));

            double rowHeight = 15, top = 66;
            var figure = new PublicationFigure(PublicationSize.DoubleColumn, Math.Max(70, (top + rows.Count * rowHeight + 34) * 25.4 / 72),
                "Leak matrix, " + s.Label + " withheld");
            figure.Text(14, 18, "Where each family's ion current went with " + s.Label.ToLowerInvariant()
                + (s.TaxonName.Length > 0 ? " " + s.TaxonName : "") + " withheld", 10, bold: true);
            figure.Text(14, 31, "Rows: families credited family-unique ion current (isotope envelope) in the full database. Cells: mean share of the row's", 7.5, fill: Muted);
            figure.Text(14, 41, "full-database ion current over " + result.Runs.Count.ToString(CultureInfo.InvariantCulture)
                + " runs; each row adds up to 100%. Right: the row's share of the measured ion current.", 7.5, fill: Muted);
            double labelRight = 178, cell = 50, shareLeft = labelRight + HeatMapColumns.Count * cell + 8;
            for (int c = 0; c < HeatMapColumns.Count; c++)
                figure.Text(labelRight + c * cell + cell / 2, top - 6, HeatMapColumns[c], 7, "middle", Ink, true);
            figure.Text(shareLeft + 22, top - 6, "Measured", 7, "middle", Ink, true);
            for (int r = 0; r < rows.Count; r++)
            {
                double y = top + r * rowHeight;
                var (name, rowColour, families) = rows[r];
                figure.Path(Rect(14, y + 4, 7, 7), rowColour);
                figure.Text(25, y + 10.5, Short(name, 36), 7, fill: Ink);
                IReadOnlyList<double?> means = HeatMapMeans(result, step, families);
                for (int c = 0; c < HeatMapColumns.Count; c++)
                {
                    double x = labelRight + c * cell;
                    double value = means[c] ?? 0;
                    figure.Path(Rect(x + .5, y + .5, cell - 1, rowHeight - 1), means[c] == null ? "#F2F2F2" : Tint(rowColour, value));
                    figure.Text(x + cell / 2, y + 10, Percent(means[c]), 7, "middle", value > .55 ? "#FFFFFF" : Ink, value > .55);
                }
                double? share = WithholdingStatistic.Of(result.Composition.Where(c => c.Step == 0 && c.MeasuredSignal > 0)
                    .GroupBy(c => c.Run, StringComparer.Ordinal)
                    .Select(g => g.Where(c => c.FamilyUserId is int id && families.Contains(id)).Sum(c => c.FullSignal) / g.First().MeasuredSignal)).Mean;
                figure.Text(shareLeft + 22, y + 10, Percent(share), 7, "middle", Muted);
            }
            figure.Text(14, top + rows.Count * rowHeight + 16, "Other families: credited to one other family. Shared: reaches two or more families. "
                + "Every family's row is in leak_matrix.csv.", 7, fill: Muted);
            return figure;
        }

        private static string Rect(double x, double y, double width, double height) =>
            "M" + PublicationFigure.N(x) + " " + PublicationFigure.N(y) + "h" + PublicationFigure.N(width) + "v" + PublicationFigure.N(height)
            + "h" + PublicationFigure.N(-width) + "z";

        /// <summary>Mean over runs of the destination shares of a set of row families pooled per run.</summary>
        private static IReadOnlyList<double?> HeatMapMeans(WithholdingLadderResult result, int step, IReadOnlySet<int> families)
        {
            var runs = result.Leak.Where(c => c.Step == step && families.Contains(c.FromFamily) && c.BaseSignal > 0)
                .GroupBy(c => c.Run, StringComparer.Ordinal).ToList();
            return HeatMapColumns.Select((_, column) => WithholdingStatistic.Of(runs.Select(run =>
                run.Where(c => HeatMapColumn(c) == column).Sum(c => c.Signal)
                / run.GroupBy(c => c.FromFamily).Sum(g => g.First().BaseSignal))).Mean).ToArray();
        }
    }
}
