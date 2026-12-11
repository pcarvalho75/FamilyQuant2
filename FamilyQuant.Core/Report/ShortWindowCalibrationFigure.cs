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
    /// <summary>Display floor only, in the calibration's accepted peptide-weight units; source counts and selection stay intact.</summary>
    public const decimal MinimumDisplayedAcceptedWeight = 20;
    public const double MaximumDisplayedWrongPercent = 10;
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
    private static double? DisplayRate(ShortWindowEvidenceCurveRecord point, bool error) =>
        error && point.SameFamily + point.OtherFamily < MinimumDisplayedAcceptedWeight ? null : Rate(point, error);

    private static (double Step, double Ceiling) Scale(ShortWindowEvidenceCalibrationRecord source, bool error)
    {
        if (error) return (2, MaximumDisplayedWrongPercent);
        double maximum = source.Curve.Where(p => p.Form.HasValue).Select(p => DisplayRate(p, error) ?? 0).DefaultIfEmpty().Max();
        maximum = Math.Max(maximum, 1);
        double step = NiceStep(maximum / 4);
        return (step, Math.Ceiling(maximum / step) * step);
    }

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
            IEnumerable<double> Round(double min, double max)
            {
                if (min == max) return new[] { min };
                double step = NiceStep((max - min) / 4), first = Math.Ceiling(min / step - 1e-9) * step;
                return Enumerable.Range(0, 12).Select(i => first + i * step).Where(value => value <= max + step * 1e-9);
            }
            if (GapLeft is not double low || GapRight is not double high)
                return Round(Min, Max);
            return Round(Min, low).Concat(Round(high, Max));
        }
    }

    private static double NiceStep(double rough)
    {
        double power = Math.Pow(10, Math.Floor(Math.Log10(Math.Max(rough, .0001))));
        double scaled = rough / power;
        return power * (scaled <= 1 ? 1 : scaled <= 2 ? 2 : scaled <= 2.5 ? 2.5 : scaled <= 4 ? 4 : scaled <= 5 ? 5 : 10);
    }

    public static PublicationFigure Build(ShortWindowEvidenceCalibrationRecord source, PublicationSize size)
    {
        Validate(source);
        bool narrow = size == PublicationSize.SingleColumn;
        double font = narrow ? 6 : 7, width = (narrow ? 85 : 175) * 72 / 25.4;
        int columns = 2;
        double gap = 24, cellWidth = (width - 8 - gap * (columns - 1)) / columns, cellHeight = narrow ? 196 : 190;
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
            figure.Text(left + 15, top + 10, form == Forms[0] ? "PAM30MS" : "Identity", font);
            figure.Text(left + 15, top + 23, population == "all" ? "All known answers" : "Homology needed: selection basis", font);
            foreach (bool error in new[] { false, true })
            {
                double plotTop = top + (error ? 110 : 41), bottom = plotTop + plotHeight;
                var (step, ceiling) = Scale(source, error);
                double X(double value) => plotLeft + axis.Position(value, plotWidth);
                double Y(double value) => bottom - value / ceiling * plotHeight;
                string colour = error ? FamilyColours.PublicationLeakAccent : FamilyColours.PublicationInk;
                figure.Text(plotLeft, plotTop - 6, error ? "Wrong among accepted (%)" : "Same-family recovery (%)", font);
                figure.TagLastAttribute("data-rate-kind", error ? "accepted wrong" : "recovery");
                figure.TagLastAttribute("data-y-ceiling", N(ceiling));
                for (double value = 0; value <= ceiling + step * .01; value += step)
                {
                    double y = Y(value); figure.Line(plotLeft, y, plotLeft + plotWidth, y, PublicationPalette.Grid, .35);
                    figure.Text(plotLeft - 5, y + 2, Tick(value), font, "end", FamilyColours.PublicationMuted);
                }
                if (error && 100 * source.MaximumAcceptedWrongFraction <= ceiling)
                {
                    double limit = 100 * source.MaximumAcceptedWrongFraction, y = Y(limit);
                    for (double x = plotLeft; x < plotLeft + plotWidth; x += 5)
                        figure.Line(x, y, Math.Min(x + 2.5, plotLeft + plotWidth), y, PublicationPalette.Ink, .45);
                }
                var coordinates = points.Select(p => (Point: p, Value: DisplayRate(p, error))).ToArray();
                void TagPoint(ShortWindowEvidenceCurveRecord point, double value, string profile)
                {
                    figure.TagLast("calibration:" + population, error ? "accepted wrong" : "recovery", N(value), profile);
                    figure.TagLastAttribute("data-minimum", N(point.Minimum!.Value));
                    figure.TagLastAttribute("data-accepted-weight", (point.SameFamily + point.OtherFamily).ToString(CultureInfo.InvariantCulture));
                }
                for (int i = 0; i < coordinates.Length; i++)
                {
                    var point = coordinates[i]; if (point.Value is not double value) continue;
                    double minimum = point.Point.Minimum!.Value;
                    bool connectedBefore = i > 0 && coordinates[i - 1].Value.HasValue && axis.Connect(points[i - 1].Minimum!.Value, minimum);
                    bool connectedAfter = i + 1 < points.Length && coordinates[i + 1].Value.HasValue && axis.Connect(minimum, points[i + 1].Minimum!.Value);
                    if (connectedBefore)
                    {
                        double previous = coordinates[i - 1].Value!.Value;
                        // Clip segments at the display ceiling, without changing either recorded rate.
                        if (previous <= ceiling || value <= ceiling)
                        {
                            double x1 = X(points[i - 1].Minimum!.Value), x2 = X(minimum);
                            double y1 = Y(previous), y2 = Y(value);
                            if (previous > ceiling) { x1 += (x2 - x1) * (previous - ceiling) / (previous - value); y1 = plotTop; }
                            else if (value > ceiling) { x2 = x1 + (x2 - x1) * (ceiling - previous) / (value - previous); y2 = plotTop; }
                            figure.Line(x1, y1, x2, y2, colour, 1.1);
                            TagPoint(point.Point, value, "curve");
                        }
                    }
                    if (Selected(source, point.Point))
                    {
                        for (double y = plotTop; y < bottom; y += 5) figure.Line(X(minimum), y, X(minimum), Math.Min(y + 2.5, bottom), PublicationPalette.Ink, .45);
                        if (value <= ceiling)
                        {
                            figure.Circle(X(minimum), Y(value), 2, PublicationPalette.Ink, PublicationPalette.Paper, .4);
                            TagPoint(point.Point, value, "selected");
                        }
                    }
                    else if (value <= ceiling && !connectedBefore && !connectedAfter)
                    {
                        figure.Circle(X(minimum), Y(value), 1.5, colour);
                        TagPoint(point.Point, value, "curve");
                    }
                    if (value > ceiling)
                    {
                        string markerColour = Selected(source, point.Point) ? PublicationPalette.Ink : colour;
                        figure.Line(X(minimum) - 2, plotTop + 3, X(minimum), plotTop, markerColour, 1.1);
                        TagPoint(point.Point, value, "above-range");
                        figure.Line(X(minimum), plotTop, X(minimum) + 2, plotTop + 3, markerColour, 1.1);
                        TagPoint(point.Point, value, "above-range");
                    }
                }
                foreach (double tick in axis.Ticks())
                {
                    double x = X(tick); figure.Line(x, bottom, x, bottom + 2, PublicationPalette.Ink, .4);
                    if (error)
                    {
                        figure.Text(x, bottom + 12, form == Forms[0] && tick == 100 ? "exact-only" : Tick(tick), font, "middle");
                        figure.TagLastAttribute("data-axis", "x"); figure.TagLastAttribute("data-value", N(tick));
                        figure.TagLastAttribute("data-axis-form", form.ToString());
                    }
                }
                if (axis.GapLeft is double low && axis.GapRight is double high)
                {
                    double x = (X(low) + X(high)) / 2;
                    figure.Text(x, bottom + 2, "//", font, "middle");
                }
            }
            double centre = plotLeft + plotWidth / 2;
            if (narrow && form == Forms[0])
            {
                figure.Text(centre, top + 178, "PAM30MS score per", font, "middle");
                figure.Text(centre, top + 187, "aligned residue", font, "middle");
            }
            else figure.Text(centre, top + 182, form == Forms[0] ? "PAM30MS score per aligned residue" : "Identity fraction", font, "middle");
        }
        double footer = height - 14;
        figure.Circle(7, footer - 2, 2, PublicationPalette.Ink);
        figure.Text(14, footer, "Recorded selected minimum: " + Tick(source.Minimum)
            + (source.Form == Forms[0] ? " (PAM/residue)" : " (identity)"), font);
        figure.Line(4, footer + 9, 6.5, footer + 9, PublicationPalette.Ink, .45);
        figure.Line(8.5, footer + 9, 11, footer + 9, PublicationPalette.Ink, .45);
        figure.Text(14, footer + 11, "Horizontal limit: " + Tick(100 * source.MaximumAcceptedWrongFraction) + "% accepted error", font);
        figure.Caption = Caption(source, size);
        return figure;
    }

    public static string SourceDataCsv(ShortWindowEvidenceCalibrationRecord source)
    {
        Validate(source);
        var csv = new StringBuilder("population,form,minimum,peptides,genus_pairs,same_family,other_family,shared,unattributed,recovery_percent,accepted_wrong_percent,wrong_all_percent,selected,measured_scope,accepted_weight,accepted_error_displayed\n");
        foreach (var p in source.Curve)
            csv.AppendLine(string.Join(",", p.Population, p.Form?.ToString() ?? "Off", p.Minimum?.ToString("R", CultureInfo.InvariantCulture) ?? "",
                p.Peptides.ToString(CultureInfo.InvariantCulture), p.GenusPairs.ToString(CultureInfo.InvariantCulture),
                p.SameFamily.ToString(CultureInfo.InvariantCulture), p.OtherFamily.ToString(CultureInfo.InvariantCulture), p.Shared.ToString(CultureInfo.InvariantCulture),
                p.Unattributed.ToString(CultureInfo.InvariantCulture), Rate(p, false)?.ToString("R", CultureInfo.InvariantCulture) ?? "",
                Rate(p, true)?.ToString("R", CultureInfo.InvariantCulture) ?? "", N(100 * (double)(p.OtherFamily / p.Peptides)),
                Selected(source, p) ? "true" : "false", HomologyShortWindowEvidenceScopes.Label(source.Scope),
                (p.SameFamily + p.OtherFamily).ToString(CultureInfo.InvariantCulture), p.Form.HasValue && DisplayRate(p, true).HasValue ? "true" : "false"));
        return csv.ToString();
    }

    public static string Caption(ShortWindowEvidenceCalibrationRecord source) => Caption(source, PublicationSize.DoubleColumn);

    public static string Caption(ShortWindowEvidenceCalibrationRecord source, PublicationSize size)
    {
        Validate(source);
        static string ScopeWords(HomologyShortWindowEvidenceScope scope) => scope switch
        {
            HomologyShortWindowEvidenceScope.AllRoutes => "all routes",
            HomologyShortWindowEvidenceScope.IdentifiedOnly => "identified peptides only",
            _ => throw new ArgumentOutOfRangeException(nameof(scope)),
        };
        return "Rule B known-answer calibration (" + (size == PublicationSize.SingleColumn ? "85" : "175") + " mm). A-D: columns show PAM30MS score per aligned residue and identity fraction; rows show all known answers and homology needed after genus withholding. C/D are the selection basis. "
            + "Recovery is same-family weight / known-answer peptide weight. Accepted error is other-family / (same-family + other-family) weight, excluding shared/unattributed outcomes. "
            + "Error points below " + MinimumDisplayedAcceptedWeight.ToString(CultureInfo.InvariantCulture) + " accepted peptide-weight units are undrawn; undefined rates remain gaps. Wrong axes span 0-10%; top-edge chevrons mark rates above 10%, with connecting lines clipped. Recovery axes share a range. "
            + "The recorded error limit is " + Tick(100 * source.MaximumAcceptedWrongFraction) + "% (horizontal line when in range); black marks/guides show the recorded "
            + (source.Form == HomologyShortWindowEvidenceForm.Pam30MsPerResidue ? "PAM30MS" : "identity") + " minimum " + Tick(source.Minimum)
            + ". No new minimum is selected. // precedes the PAM100 exact-only feasibility control; OFF is a separate baseline. All counts/rates remain in source_data.csv; source, release, units and selection rule remain in calibration_record.json/provenance.json. Calibration measured on "
            + ScopeWords(source.Scope) + "; the frozen rule is applied to " + ScopeWords(HomologyShortWindowEvidenceDefaults.DefaultScope) + ".\n";
    }
}
