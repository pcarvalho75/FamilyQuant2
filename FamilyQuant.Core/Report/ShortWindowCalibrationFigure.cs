using FamilyQuant.Homology;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace FamilyQuant.Report;

/// <summary>S3: plots the retained known-answer curve, without choosing or recalibrating a minimum.</summary>
public static class ShortWindowCalibrationFigure
{
    private static readonly string[] Populations = { "all", "homology_needed" };
    private static readonly HomologyShortWindowEvidenceForm[] Forms =
        { HomologyShortWindowEvidenceForm.Pam30MsPerResidue, HomologyShortWindowEvidenceForm.ShortWindowIdentity };
    private static string N(double value) => value.ToString("R", CultureInfo.InvariantCulture);
    private static string Tick(double value) => value.ToString("0.##", CultureInfo.InvariantCulture);
    private static double? Rate(ShortWindowEvidenceCurveRecord point, bool acceptedWrong) => acceptedWrong
        ? point.SameFamily + point.OtherFamily > 0 ? 100 * (double)(point.OtherFamily / (point.SameFamily + point.OtherFamily)) : null
        : point.Peptides > 0 ? 100 * (double)(point.SameFamily / point.Peptides) : null;
    private static bool Selected(ShortWindowEvidenceCalibrationRecord source, ShortWindowEvidenceCurveRecord point) =>
        point.Form == source.Form && point.Minimum == source.Minimum;

    public static void Validate(ShortWindowEvidenceCalibrationRecord source)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (!Enum.IsDefined(source.Form) || !Enum.IsDefined(source.Scope) || !double.IsFinite(source.Minimum)
            || !double.IsFinite(source.MaximumAcceptedWrongFraction) || source.MaximumAcceptedWrongFraction is <= 0 or > 1)
            throw new ArgumentException("The calibration selection or error criterion is invalid.");
        foreach (var point in source.Curve)
        {
            if (!Populations.Contains(point.Population, StringComparer.Ordinal) || point.Peptides <= 0
                || point.SameFamily < 0 || point.OtherFamily < 0 || point.Shared < 0 || point.Unattributed < 0
                || Math.Abs(point.SameFamily + point.OtherFamily + point.Shared + point.Unattributed - point.Peptides) > point.Peptides * 0.000000000001m
                || point.Form.HasValue != point.Minimum.HasValue
                || point.Form is { } form && !Enum.IsDefined(form)
                || point.Minimum is { } minimum && !double.IsFinite(minimum))
                throw new ArgumentException("The calibration curve contains an invalid known-answer row.");
        }
        foreach (string population in Populations)
        {
            foreach (var form in Forms)
            {
                var rows = source.Curve.Where(p => p.Population == population && p.Form == form).ToArray();
                if (rows.Length == 0 || rows.GroupBy(p => p.Minimum).Any(g => g.Count() != 1))
                    throw new ArgumentException("Both populations and both evidence forms need unambiguous curve rows.");
            }
            if (source.Curve.Count(p => p.Population == population && !p.Form.HasValue) != 1
                || source.Curve.Count(p => p.Population == population && Selected(source, p)) != 1)
                throw new ArgumentException("Each population needs its OFF baseline and the recorded selected point.");
        }
        var selection = source.Curve.Single(p => p.Population == "homology_needed" && Selected(source, p));
        if (selection.SameFamily <= 0 || Rate(selection, true) > 100 * source.MaximumAcceptedWrongFraction + 1e-12)
            throw new ArgumentException("The selected known-answer point must recover true credits within its recorded accepted-error limit.");
    }

    private sealed class MinimumAxis
    {
        internal double Min, Max;
        internal double? GapLeft, GapRight;
        internal static MinimumAxis For(IEnumerable<double> values)
        {
            var x = values.Distinct().Order().ToArray();
            var axis = new MinimumAxis { Min = x[0], Max = x[^1] };
            if (axis.Min == axis.Max) { axis.Min -= .5; axis.Max += .5; }
            if (x.Length >= 4)
            {
                var gaps = x.Zip(x.Skip(1), (a, b) => b - a).ToArray();
                double median = gaps.Order().ElementAt(gaps.Length / 2), largest = gaps.Max();
                int at = Array.IndexOf(gaps, largest);
                // Prespecified extreme sentinels are retained, with an explicit axis break.
                if (largest > 5 * median && largest > 2 * (x[^1] - x[0] - largest))
                { axis.GapLeft = x[at]; axis.GapRight = x[at + 1]; }
            }
            return axis;
        }
        internal double Position(double value, double width)
        {
            if (GapLeft is not double low || GapRight is not double high) return width * (value - Min) / (Max - Min);
            double leftSpan = low - Min, rightSpan = Max - high, available = width - 24;
            double leftWidth = available * leftSpan / (leftSpan + rightSpan);
            return value <= low ? leftSpan > 0 ? leftWidth * (value - Min) / leftSpan : 0
                : leftWidth + 24 + (rightSpan > 0 ? (available - leftWidth) * (value - high) / rightSpan : 0);
        }
        internal bool Connect(double a, double b) => GapLeft is not double low || GapRight is not double high || !(a <= low && b >= high);
        internal IEnumerable<double> Ticks()
        {
            if (GapLeft is not double low || GapRight is not double high)
                return Enumerable.Range(0, 5).Select(i => Min + (Max - Min) * i / 4);
            return (low > Min ? Enumerable.Range(0, 5).Select(i => Min + (low - Min) * i / 4) : new[] { Min })
                .Concat(high < Max ? Enumerable.Range(0, 3).Select(i => high + (Max - high) * i / 2) : new[] { Max });
        }
    }

    private static double NiceStep(double rough)
    {
        double power = Math.Pow(10, Math.Floor(Math.Log10(Math.Max(rough, .0001))));
        double scaled = rough / power;
        return power * (scaled <= 1 ? 1 : scaled <= 2 ? 2 : scaled <= 5 ? 5 : 10);
    }

    public static PublicationFigure Build(ShortWindowEvidenceCalibrationRecord source, PublicationSize size)
    {
        Validate(source);
        bool narrow = size == PublicationSize.SingleColumn;
        double font = narrow ? 6 : 7, width = (narrow ? 85 : 175) * 72 / 25.4;
        int columns = narrow ? 1 : 2;
        double gap = 24, cellWidth = (width - 8 - gap * (columns - 1)) / columns, cellHeight = 190;
        double height = 4 / columns * cellHeight + 27;
        var figure = new PublicationFigure(size, height * 25.4 / 72, "Rule B known-answer calibration");
        for (int panel = 0; panel < 4; panel++)
        {
            string population = Populations[panel / 2]; var form = Forms[panel % 2];
            double left = 4 + panel % columns * (cellWidth + gap), top = panel / columns * cellHeight;
            double plotLeft = left + 27, plotWidth = cellWidth - 33, plotHeight = 44;
            var points = source.Curve.Where(p => p.Population == population && p.Form == form).OrderBy(p => p.Minimum).ToArray();
            var axis = MinimumAxis.For(source.Curve.Where(p => p.Form == form).Select(p => p.Minimum!.Value));
            figure.Text(left, top + 10, ((char)('A' + panel)).ToString(), 9, bold: true);
            figure.Text(left + 15, top + 10, form == Forms[0] ? "PAM30MS / aligned residue" : "Identity through ten residues", font);
            figure.Text(left + 15, top + 23, population == "all" ? "All known answers" : "Homology needed", font);
            foreach (bool error in new[] { false, true })
            {
                double plotTop = top + (error ? 110 : 41), bottom = plotTop + plotHeight;
                double maximum = source.Curve.Where(p => p.Form.HasValue && (!error || p.Form == form))
                    .Select(p => Rate(p, error) ?? 0).DefaultIfEmpty().Max();
                maximum = Math.Max(maximum, error ? 100 * source.MaximumAcceptedWrongFraction : 1);
                double step = NiceStep(maximum / 4), ceiling = Math.Ceiling(maximum / step) * step;
                double X(double value) => plotLeft + axis.Position(value, plotWidth);
                double Y(double value) => bottom - value / ceiling * plotHeight;
                string colour = error ? FamilyColours.Palette[1] : FamilyColours.Palette[0];
                figure.Text(plotLeft, plotTop - 6, error ? "Wrong among accepted (%)" : "Same-family recovery (%)", font);
                for (double value = 0; value <= ceiling + step * .01; value += step)
                {
                    double y = Y(value); figure.Line(plotLeft, y, plotLeft + plotWidth, y, PublicationPalette.Grid, .35);
                    figure.Text(plotLeft - 5, y + 2, Tick(value), font, "end", FamilyColours.PublicationMuted);
                }
                if (error)
                {
                    double limit = 100 * source.MaximumAcceptedWrongFraction, y = Y(limit);
                    for (double x = plotLeft; x < plotLeft + plotWidth; x += 5)
                        figure.Line(x, y, Math.Min(x + 2.5, plotLeft + plotWidth), y, PublicationPalette.Ink, .45);
                }
                var coordinates = points.Select(p => (Point: p, Value: Rate(p, error))).ToArray();
                for (int i = 0; i < coordinates.Length; i++)
                {
                    var point = coordinates[i]; if (point.Value is not double value) continue;
                    double minimum = point.Point.Minimum!.Value;
                    bool connectedBefore = i > 0 && coordinates[i - 1].Value.HasValue && axis.Connect(points[i - 1].Minimum!.Value, minimum);
                    bool connectedAfter = i + 1 < points.Length && coordinates[i + 1].Value.HasValue && axis.Connect(minimum, points[i + 1].Minimum!.Value);
                    if (connectedBefore) figure.Line(X(points[i - 1].Minimum!.Value), Y(coordinates[i - 1].Value!.Value), X(minimum), Y(value), colour, 1.1);
                    if (Selected(source, point.Point))
                    {
                        for (double y = plotTop; y < bottom; y += 5) figure.Line(X(minimum), y, X(minimum), Math.Min(y + 2.5, bottom), PublicationPalette.Ink, .45);
                        figure.Circle(X(minimum), Y(value), 2, PublicationPalette.Ink, PublicationPalette.Paper, .4);
                        figure.TagLast("calibration:" + population, error ? "accepted wrong" : "recovery", N(value), "selected");
                        figure.TagLastAttribute("data-minimum", N(minimum));
                    }
                    else if (!connectedBefore && !connectedAfter) figure.Circle(X(minimum), Y(value), 1.5, colour);
                }
                foreach (double tick in axis.Ticks())
                {
                    double x = X(tick); figure.Line(x, bottom, x, bottom + 2, PublicationPalette.Ink, .4);
                    if (error) figure.Text(x, bottom + 12, Tick(tick), font, "middle");
                }
                if (axis.GapLeft is double low && axis.GapRight is double high)
                {
                    double x = (X(low) + X(high)) / 2;
                    figure.Text(x, bottom + 2, "//", font, "middle");
                }
            }
            figure.Text(plotLeft + plotWidth / 2, top + 182, "Evidence minimum", font, "middle");
        }
        double footer = height - 14;
        figure.Circle(7, footer - 2, 2, PublicationPalette.Ink);
        figure.Text(14, footer, "Recorded selected minimum: " + Tick(source.Minimum)
            + (source.Form == Forms[0] ? " (PAM/residue)" : " (identity)"), font);
        figure.Line(4, footer + 9, 6.5, footer + 9, PublicationPalette.Ink, .45);
        figure.Line(8.5, footer + 9, 11, footer + 9, PublicationPalette.Ink, .45);
        figure.Text(14, footer + 11, "Horizontal limit: " + Tick(100 * source.MaximumAcceptedWrongFraction) + "% accepted error", font);
        return figure;
    }

    public static string SourceDataCsv(ShortWindowEvidenceCalibrationRecord source)
    {
        Validate(source);
        var csv = new StringBuilder("population,form,minimum,peptides,genus_pairs,same_family,other_family,shared,unattributed,recovery_percent,accepted_wrong_percent,wrong_all_percent,selected,measured_scope\n");
        foreach (var p in source.Curve)
            csv.AppendLine(string.Join(",", p.Population, p.Form?.ToString() ?? "Off", p.Minimum?.ToString("R", CultureInfo.InvariantCulture) ?? "",
                p.Peptides.ToString(CultureInfo.InvariantCulture), p.GenusPairs.ToString(CultureInfo.InvariantCulture),
                p.SameFamily.ToString(CultureInfo.InvariantCulture), p.OtherFamily.ToString(CultureInfo.InvariantCulture), p.Shared.ToString(CultureInfo.InvariantCulture),
                p.Unattributed.ToString(CultureInfo.InvariantCulture), Rate(p, false)?.ToString("R", CultureInfo.InvariantCulture) ?? "",
                Rate(p, true)?.ToString("R", CultureInfo.InvariantCulture) ?? "", N(100 * (double)(p.OtherFamily / p.Peptides)),
                Selected(source, p) ? "true" : "false", HomologyShortWindowEvidenceScopes.Label(source.Scope)));
        return csv.ToString();
    }

    public static string Caption(ShortWindowEvidenceCalibrationRecord source)
    {
        Validate(source);
        return "Rule B known-answer calibration. At 175 mm, columns compare PAM30MS score per aligned residue and the identity floor through ten residues; rows compare all known answers and those needing homology after genus withholding. At 85 mm, panels stack in A-D order. "
            + "Recovery divides same-family weight by known-answer peptides. Accepted error divides other-family weight by same-family plus other-family weight, excluding shared/unattributed outcomes. "
            + "An undefined accepted denominator is a gap, not zero. Recovery axes share one range; error axes share a range within each evidence form. "
            + "The dashed horizontal line is the recorded " + Tick(100 * source.MaximumAcceptedWrongFraction) + "% accepted-error limit. Black points/vertical guides mark the recorded global selection "
            + source.Form + " " + Tick(source.Minimum) + "; no new value is selected. OFF baselines remain in source_data.csv. Extreme prespecified threshold sentinels use an explicit // axis break and remain in the data and plot. "
            + "Selection uses " + source.SelectionBasis + ". Source: " + source.Source + ", release " + source.Release + "; unit: " + source.PeptideUnit
            + "; input SHA-256 " + source.InputSha256 + ". Measured scope: " + HomologyShortWindowEvidenceScopes.Label(source.Scope)
            + "; current production default: " + HomologyShortWindowEvidenceScopes.Label(HomologyShortWindowEvidenceDefaults.DefaultScope) + ". Applied scope does not relabel the measured calibration.\n";
    }
}
