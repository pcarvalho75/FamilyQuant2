using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace FamilyQuant.Report;

/// <summary>
/// The withholding ladder's publication figures, graphics and a compact key only: titles, definitions and the
/// values go to the captions (<see cref="WithholdingLadder.RecoveryCaption"/>, <see cref="WithholdingLadder.LeakCaption"/>).
/// Family, neutral and leak colours come from <see cref="FamilyColours"/>: the families' stored colours, its neutral greys
/// for the other families, secondary text, rules and the neutral scale, and one warm palette accent for signal that moved
/// to another family. Panel C's route colours are figure route colours, not family colours (<see cref="LadderRouteColours"/>),
/// with a hatch on the homology route.
/// Text is the writer's default ink, regular weight except the panel letters, never below 7 pt.
/// </summary>
public static partial class WithholdingLadderFigures
{
    private const double Points = 7, LabelPoints = 8;
    private static readonly string Secondary = FamilyColours.Neutral("contaminants");
    private static readonly string Other = FamilyColours.Neutral("others");
    private static readonly string Paper = Rgb(255, 255, 255);
    private static readonly string RuleColour = Mix(FamilyColours.Neutral("unattributed"), .5);
    // The neutral sequential scale runs from the paper to the darkest neutral; leakage uses the palette's warm accent.
    private static readonly string NeutralEnd = FamilyColours.Neutral("contaminants");
    private static readonly string WarmAccent = FamilyColours.Palette[1];
    private const string Minus = "−", Arrow = "→";

    // KO1's one colour seam for panel C: figure route colours, not family colours (see LadderRouteColours).
    public static IReadOnlyList<string> RouteColours { get; } = new[] { LadderRouteColours.Exact, LadderRouteColours.Homology, LadderRouteColours.DeNovo };
    private static readonly string RouteExact = RouteColours[0], RouteHomology = RouteColours[1], RouteDeNovo = RouteColours[2];

    private static System.Windows.Media.SolidColorBrush BrushOf(string hex) => new(System.Windows.Media.Color.FromRgb(
        byte.Parse(hex.Substring(1, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture),
        byte.Parse(hex.Substring(3, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture),
        byte.Parse(hex.Substring(5, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture)));

    /// <summary>Panel C's route names, in the order of <see cref="RouteColours"/>, then the outlined rest of the bar.</summary>
    public static IReadOnlyList<string> RouteLabels { get; } = new[] { "identified, target kept", "homology", "de novo", "not recovered" };

    private const double HatchStep = 3, HatchWidth = .4;

    /// <summary>The homology route's fine diagonal hatch over a filled box: lines rising to the right, clipped to it.</summary>
    private static void Hatch(PublicationFigure figure, double x, double y, double width, double height)
    {
        for (double c = -height + HatchStep / 2; c < width; c += HatchStep)
        {
            double from = Math.Max(0, c), to = Math.Min(width, height + c);
            if (to > from) figure.Line(x + from, y + height - (from - c), x + to, y + height - (to - c), LadderRouteColours.HomologyHatch, HatchWidth);
        }
    }

    /// <summary>The colour of a number printed on a route fill: white where it keeps 4.5:1, else the ink.</summary>
    public static string RouteNumberColour(string fill) =>
        ChartPalette.ContrastRatio(BrushOf(fill), BrushOf(Paper)) >= 4.5 ? Paper : FamilyColours.PublicationInk;

    private static string HeatNumberColour(string fill) =>
        ChartPalette.ContrastRatio(BrushOf(fill), BrushOf(Paper)) >= 4.5 ? Paper
        : ChartPalette.ContrastRatio(BrushOf(fill), BrushOf(FamilyColours.PublicationInk)) >= 4.5
            ? FamilyColours.PublicationInk : PublicationPalette.FallbackInk;

    /// <summary>A dashed line, drawn as dashes because the writer has no dash pattern.</summary>
    private static void Dashed(PublicationFigure figure, double x1, double y1, double x2, double y2, string colour, double width)
    {
        double dx = x2 - x1, dy = y2 - y1, length = Math.Sqrt(dx * dx + dy * dy);
        const double dash = 3, gap = 2;
        for (double t = 0; t < length; t += dash + gap)
        {
            double a = t / length, b = Math.Min(t + dash, length) / length;
            figure.Line(x1 + dx * a, y1 + dy * a, x1 + dx * b, y1 + dy * b, colour, width);
        }
    }

    private static string Rgb(int r, int g, int b) => string.Format(CultureInfo.InvariantCulture, "#{0:X2}{1:X2}{2:X2}", r, g, b);

    /// <summary>A colour laid over the paper at the given strength (0 is the paper, 1 the colour).</summary>
    private static string Mix(string colour, double strength)
    {
        double f = Math.Clamp(strength, 0, 1);
        int Channel(int at) => (int)Math.Round(255 + (int.Parse(colour.Substring(at, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture) - 255) * f);
        return Rgb(Channel(1), Channel(3), Channel(5));
    }

    private static string N(double value) => value.ToString("R", CultureInfo.InvariantCulture);
    private static string Count(int value) => value.ToString("N0", CultureInfo.InvariantCulture);

    private static string Rect(double x, double y, double width, double height) =>
        "M" + N(x) + " " + N(y) + "h" + N(width) + "v" + N(height) + "h" + N(-width) + "z";

    /// <summary>Text in the given colour, or in the writer's default ink when <paramref name="fill"/> is null.</summary>
    private static void Write(PublicationFigure figure, double x, double y, string text, string anchor, string? fill)
    {
        if (fill == null) figure.Text(x, y, text, Points, anchor);
        else figure.Text(x, y, text, Points, anchor, fill);
    }

    // Arial advance widths per 1000 units of the em, for layout; other characters count as a lowercase letter.
    private const string Narrow = " !,./:;IJfijlt[]\\|'";
    private static double Width(string text, double points = Points) => text.Sum(c =>
        c is 'i' or 'j' or 'l' or '\'' ? 222 : Narrow.Contains(c) ? 278 : c is 'r' or '-' or '(' or ')' ? 333
        : c is 'm' or 'M' ? 833 : c is 'w' ? 722 : c is 'W' ? 944 : c is '%' ? 889 : c == '−' || c == '→' ? 584
        : c is 'c' or 'k' or 's' or 'v' or 'x' or 'y' or 'z' or 'J' ? 500
        : char.IsUpper(c) ? (c is 'C' or 'D' or 'H' or 'N' or 'R' or 'U' ? 722 : c is 'G' or 'O' or 'Q' ? 778 : c is 'F' or 'T' or 'Z' ? 611 : c is 'L' ? 556 : 667)
        : 556) * points / 1000;

    /// <summary>The text, shortened with "..." until it fits the room.</summary>
    private static string Fit(string text, double room, double points = Points)
    {
        if (Width(text, points) <= room) return text;
        for (int length = text.Length - 1; length > 1; length--)
            if (Width(text.Substring(0, length).TrimEnd() + "...", points) <= room) return text.Substring(0, length).TrimEnd() + "...";
        return text.Substring(0, 1);
    }

    /// <summary>"Genus species" as "G. species" when the full name does not fit.</summary>
    private static string Taxon(string name, double room)
    {
        if (Width(name) <= room) return name;
        string[] words = name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return words.Length >= 2 ? words[0][0] + ". " + string.Join(" ", words.Skip(1)) : name;
    }

    private static double WidthPoints(PublicationSize size) => (size == PublicationSize.SingleColumn ? 85 : 175) * 72 / 25.4;

    /// <summary>The recovery plot's horizontal extent, shared by the leak maps so they sit under its steps.</summary>
    private static (double Left, double Right) Plot(WithholdingFigureUnits units, PublicationSize size)
    {
        bool narrow = size == PublicationSize.SingleColumn;
        double labelRoom = units.Units.Count == 0 ? 0 : units.Units.Max(u => Width(u.Abbreviation + " 100%", narrow ? Points : LabelPoints)) + 14;
        return (26, WidthPoints(size) - Math.Max(narrow ? 44 : 56, labelRoom) - 4);
    }

    /// <summary>Entries withheld at a step, under its label: the first with its unit, the last with the database size.</summary>
    private static string Withheld(WithholdingLadderResult result, int index)
    {
        if (index == 0) return string.Empty;
        WithholdingStep step = result.Plan.Steps[index];
        string text = Minus + Count(step.WithheldTargets);
        if (index == 1) text += " entries";
        if (index == result.Plan.Steps.Count - 1 && index > 1) text += " of " + Count(result.Plan.Steps[0].RemainingTargets);
        return text;
    }

    /// <summary>
    /// Panel A, recovery per family against the ladder step: the other families' interquartile band and median drawn
    /// first, then one line per drawn family in its colour (run means, SD whiskers), labelled at its end with its
    /// abbreviation and last-step value (stacked with leader lines). Panel C, under the same steps: all families' pooled
    /// signal still credited to the same family, split into identified with a target kept, homology and de novo.
    /// </summary>
    public static PublicationFigure Recovery(WithholdingLadderResult result, WithholdingFigureUnits units, PublicationSize size,
        string? panel = "A", string? routePanel = "C")
    {
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(units);
        bool narrow = size == PublicationSize.SingleColumn;
        IReadOnlyList<WithholdingStep> steps = result.Plan.Steps;
        var (left, right) = Plot(units, size);
        double top = 30, bottom = top + (narrow ? 150 : 170);
        double routeTop = bottom + 54, routeBottom = routeTop + (narrow ? 72 : 90);
        // Panel C's key: swatches in a row from the plot's left edge, wrapped when the row is wider than the figure.
        var keys = new List<(double X, int Row)>();
        double keyAt = left - 18;
        foreach (string label in RouteLabels)
        {
            int row = keys.Count == 0 ? 0 : keys[^1].Row;
            if (keys.Count > 0 && keyAt + 11 + Width(label) > WidthPoints(size) - 4) { row++; keyAt = left - 18; }
            keys.Add((keyAt, row));
            keyAt += 11 + Width(label) + 10;
        }
        double keyRows = routePanel == null ? 0 : (keys[^1].Row + 1) * 11;
        double heightMm = ((routePanel == null ? bottom + 30 : routeBottom + keyRows - 11) + 44) * 25.4 / 72;
        var figure = new PublicationFigure(size, heightMm, "Recovery per family across the withholding ladder");
        figure.RegisterStudy("study", result);
        figure.RegisterStudy("units", units);
        figure.RegisterStudy("axis", new { Maximum = 100, TickStep = 25 });
        foreach (var unit in units.Units) _ = figure.FamilyLabel(unit.FullName, unit.Abbreviation, 50, LabelPoints, tight: true);
        double markerRadius = narrow ? 1.5 : 1.8;
        double seriesPitch = markerRadius * 2 + 1.2;
        double halfSeries = Math.Max(0, units.Units.Count - 1) * seriesPitch / 2;
        var seriesOffsets = units.Units.Select((unit, index) => (unit.Key, Offset: index * seriesPitch - halfSeries))
            .ToDictionary(p => p.Key, p => p.Offset, StringComparer.Ordinal);
        // Categorical steps share one centre. Deterministic within-step offsets keep equal
        // recoveries readable without changing their y values or the strict geometry gate.
        double X(int i) => steps.Count == 1 ? (left + right) / 2 : left + (right - left) * i / (steps.Count - 1);
        double SeriesX(int i, double offset) => X(i) + offset
            + (steps.Count == 1 ? 0 : i == 0 ? halfSeries : i == steps.Count - 1 ? -halfSeries : 0);
        double Y(double fraction) => bottom - (bottom - top) * Math.Clamp(fraction, 0, 1);
        double spacing = steps.Count > 1 ? (right - left) / (steps.Count - 1) : right - left;

        if (panel != null) figure.Text(4, 11, panel, 9, bold: true);
        figure.Text(left - 18, 21, "Recovered share of the family's full-database signal (%)", Points);
        for (int i = 0; i <= 4; i++)
        {
            double y = Y(i / 4.0);
            figure.Line(left, y, right, y, RuleColour, .35);
            figure.Text(left - 4, y + 2.5, (25 * i).ToString(CultureInfo.InvariantCulture), Points, "end", Secondary);
            figure.SourceLast(new(panel ?? "A", "axis", "tick", 25 * i, "%", "axis", "TickStep * " + i));
        }

        // The other families first, as their pooled recovery in one dashed grey line, on the same base as panel B's
        // other-families row and panel C. Their median and interquartile range stay in the caption table: the median of
        // many small families is not their signal, and on a dataset where most sit at 100% or 0% the band is a line.
        var pooledStatistics = units.Others.Count == 0 ? Array.Empty<WithholdingStatistic>()
            : steps.Select(s => WithholdingLadder.UnitLeak(result, s.Index, units.Others, pooledOthers: true)[0]).ToArray();
        double?[] pooled = pooledStatistics.Select(statistic => statistic.Mean).ToArray();
        figure.RegisterStudy("pooled_recovery", pooledStatistics);
        for (int i = 1; i < pooled.Length; i++)
            if (pooled[i - 1] is double from && pooled[i] is double to)
                using (figure.Source(new(panel ?? "A", "other", steps[i].Label, 100 * to, "%", "pooled_recovery", "[" + i + "].Mean * 100",
                    N: pooledStatistics[i].RunCount, Values: new Dictionary<string, double?> { ["previous_percent"] = 100 * from })))
                    Dashed(figure, X(i - 1), Y(from), X(i), Y(to), Other, 1);

        var lines = units.Units.Select(u => (Unit: u, Points: steps.Select(s => WithholdingLadder.UnitRecovery(result, s.Index, u.Members)).ToArray())).ToList();
        figure.RegisterStudy("recovery", lines.Select(line => new { line.Unit, line.Points }).ToArray());
        foreach (var (unit, values) in lines.AsEnumerable().Reverse())
            for (int i = 0; i < values.Length; i++)
            {
                if (values[i].Mean is not double mean) continue;
                double? sourceSd = values[i].StandardDeviation;
                using var source = figure.Source(new(panel ?? "A", unit.FullName, steps[i].Label, 100 * mean, "%", "recovery",
                    "[Unit.Key=" + unit.Key + "].Points[" + i + "].Mean * 100", 100 * sourceSd, values[i].RunCount, "sample SD",
                    ErrorLow: sourceSd.HasValue ? 100 * Math.Clamp(mean - sourceSd.GetValueOrDefault(), 0, 1) : null,
                    ErrorHigh: sourceSd.HasValue ? 100 * Math.Clamp(mean + sourceSd.GetValueOrDefault(), 0, 1) : null,
                    Values: new Dictionary<string, double?> { ["previous_percent"] = i > 0 ? 100 * values[i - 1].Mean : null }));
                double offset = seriesOffsets[unit.Key];
                if (i > 0 && values[i - 1].Mean is double previous) figure.Line(SeriesX(i - 1, offset), Y(previous), SeriesX(i, offset), Y(mean), unit.Colour, narrow ? 1.1 : 1.3);
                if (values[i].StandardDeviation is double sd && sd > 0) figure.Line(SeriesX(i, offset), Y(mean - sd), SeriesX(i, offset), Y(mean + sd), unit.Colour, .55);
                figure.Circle(SeriesX(i, offset), Y(mean), markerRadius, unit.Colour);
            }

        // End labels, larger than the ticks: stacked with leader lines, whole percents unless two would read the same.
        var ends = lines.Select(l => (Label: l.Unit.Abbreviation, Colour: l.Unit.Colour,
                TextColour: FamilyColours.TextVariant(l.Unit.Colour), Value: l.Points.LastOrDefault(p => p.Mean.HasValue)?.Mean,
                Offset: seriesOffsets[l.Unit.Key], Pooled: false))
            .Concat(pooled.Length > 0 ? new[] { (Label: "other", Colour: Other, TextColour: FamilyColours.PublicationMuted,
                Value: pooled.LastOrDefault(v => v.HasValue), Offset: 0.0, Pooled: true) }
                : Array.Empty<(string Label, string Colour, string TextColour, double? Value, double Offset, bool Pooled)>())
            .Where(e => e.Value.HasValue).Select(e => (e.Label, e.Colour, e.TextColour, Value: e.Value!.Value, e.Offset, e.Pooled))
            .OrderBy(e => Y(e.Value)).ThenBy(e => e.Label, StringComparer.Ordinal).ToList();
        string[] texts = WholeUnlessAmbiguous(ends.Select(e => e.Value).ToArray());
        double[] at = ends.Select(e => Y(e.Value)).ToArray();
        double endLabelPoints = narrow ? Points : LabelPoints;
        double gap = endLabelPoints + 1.6;
        for (int i = 1; i < at.Length; i++) at[i] = Math.Max(at[i], at[i - 1] + gap);
        if (at.Length > 0) at[^1] = Math.Min(at[^1], bottom - 4);
        for (int i = at.Length - 2; i >= 0; i--) at[i] = Math.Min(at[i], at[i + 1] - gap);
        int lastStep = steps.Count - 1;
        for (int i = 0; i < ends.Count; i++)
        {
            double y = Y(ends[i].Value), labelX = right + 10;
            double endX = ends[i].Pooled ? X(lastStep) : SeriesX(lastStep, ends[i].Offset);
            figure.Line(endX + 2.5, y, labelX - 2, at[i], ends[i].Colour, .4);
            figure.Text(labelX, at[i] + 3, ends[i].Label + " " + texts[i] + "%", endLabelPoints, fill: ends[i].TextColour);
            bool pooledEnd = ends[i].Pooled;
            var sourcePoints = pooledEnd ? pooledStatistics : lines.First(line => line.Unit.Abbreviation == ends[i].Label).Points;
            figure.SourceLast(new(panel ?? "A", ends[i].Label, "last available step", 100 * ends[i].Value, "%",
                pooledEnd ? "pooled_recovery" : "recovery", pooledEnd ? "[last available].Mean * 100"
                    : "[Unit.Abbreviation=" + ends[i].Label + "].Points[last available].Mean * 100",
                N: sourcePoints.LastOrDefault(point => point.Mean.HasValue)?.RunCount));
        }

        // Step labels: the step, its taxon, and how many entries it withholds.
        for (int i = 0; i < steps.Count; i++)
        {
            using var source = figure.Source(new(panel ?? "A", "withholding step", steps[i].Label, null, "entries", "study", "Plan.Steps[" + i + "]",
                Values: new Dictionary<string, double?> { ["WithheldTargets"] = steps[i].WithheldTargets,
                    ["DatabaseTargets"] = result.Plan.Steps[0].RemainingTargets }));
            string[] words = steps[i].Label.Split(' ', 2);
            bool split = Width(steps[i].Label) > spacing - 8 && words.Length == 2 && steps[i].TaxonName.Length == 0;
            figure.Text(X(i), bottom + 11, split ? words[0] : steps[i].Label, Points, "middle");
            if (split) figure.Text(X(i), bottom + 20, words[1], Points, "middle");
            if (steps[i].TaxonName.Length > 0) figure.Text(X(i), bottom + 20, Taxon(steps[i].TaxonName, spacing - 4), Points, "middle", Secondary);
            // Entries withheld; "-29,875 of 31,777" goes on two lines when it is wider than its step.
            string withheld = Withheld(result, i);
            int of = withheld.IndexOf(" of ", StringComparison.Ordinal);
            if (withheld.Length > 0 && Width(withheld) > spacing - 4 && of > 0)
            {
                figure.Text(X(i), bottom + 29, withheld.Substring(0, of), Points, "middle", Secondary);
                figure.Text(X(i), bottom + 38, withheld.Substring(of + 1), Points, "middle", Secondary);
            }
            else if (withheld.Length > 0) figure.Text(X(i), bottom + 29, Fit(withheld, spacing - 4), Points, "middle", Secondary);
        }

        // Panel C: all families' pooled signal kept by each route at each step.
        if (routePanel != null)
        {
            var routeSources = new List<object>();
            var families = result.Families.Select(f => f.FamilyUserId).ToHashSet();
            figure.Text(4, routeTop - 4, routePanel, 9, bold: true);
            // No axis and no title (the caption defines it): every bar is 100% of the families' signal, under its step in
            // panel A, and its parts are printed, inside when they fit, else beside the bar.
            double barWidth = Math.Min(narrow ? 22 : 30, spacing * .45);
            double R(double fraction) => routeBottom - (routeBottom - routeTop) * Math.Clamp(fraction, 0, 1);
            string[] shades = { RouteExact, RouteHomology, RouteDeNovo };
            for (int i = 0; i < steps.Count; i++)
            {
                var split = WithholdingLadder.RouteSplit(result, steps[i].Index, families);
                routeSources.Add(new { Step = steps[i], Split = new { split.Kept, split.Homology, split.DeNovo } });
                double[] parts = { split.Kept.Mean ?? 0, split.Homology.Mean ?? 0, split.DeNovo.Mean ?? 0 };
                var routeStatistics = new[] { split.Kept, split.Homology, split.DeNovo };
                double from = 0, beside = double.PositiveInfinity;
                double barLeft = X(i) - barWidth / 2;
                figure.Path(Rect(barLeft, R(1), barWidth, R(0) - R(1)), Paper, RuleColour, .35);
                for (int k = 0; k < parts.Length; k++)
                {
                    if (parts[k] <= 0) continue;
                    using var source = figure.Source(new(routePanel, RouteLabels[k], steps[i].Label, 100 * parts[k], "%", "route_splits",
                        "[" + i + "].Split." + new[] { "Kept", "Homology", "DeNovo" }[k] + ".Mean * 100", N: routeStatistics[k].RunCount));
                    double low = R(from), high = R(from + parts[k]);
                    figure.Path(Rect(barLeft, high, barWidth, low - high), shades[k]);
                    if (shades[k] == RouteHomology) Hatch(figure, barLeft, high, barWidth, low - high);
                    string value = WithholdingLadder.CellPercent(parts[k]);
                    if (low - high >= Points + 1)
                    {
                        // On the hatch the number sits on a paper knockout for readable ink.
                        if (shades[k] == RouteHomology)
                            figure.Path(Rect(barLeft + barWidth / 2 - Width(value) / 2 - 1.5, (low + high) / 2 + 2.5 - Points * .8, Width(value) + 3, Points), Paper);
                        Write(figure, barLeft + barWidth / 2, (low + high) / 2 + 2.5, value, "middle", RouteNumberColour(shades[k]));
                    }
                    else
                    {
                        double y = Math.Min((low + high) / 2 + 2.5, beside - Points - 1);
                        figure.Text(barLeft + barWidth + 3, y, value, Points, fill: Secondary);
                        beside = y;
                    }
                    from += parts[k];
                }
            }
            figure.RegisterStudy("route_splits", routeSources);
            string[] keyShades = { shades[0], shades[1], shades[2], Paper };
            for (int k = 0; k < keys.Count; k++)
            {
                double keyX = keys[k].X, keyY = routeBottom + 14 + 11 * keys[k].Row;
                figure.Path(Rect(keyX, keyY - 6, 8, 7), keyShades[k], RuleColour, .35);
                if (keyShades[k] == RouteHomology) Hatch(figure, keyX, keyY - 6, 8, 7);
                figure.Text(keyX + 11, keyY, RouteLabels[k], Points, fill: Secondary);
            }
        }

        if (units.Others.Count > 0)
        {
            double y = routePanel == null ? bottom + 42 : routeBottom + 16 + keyRows;
            Dashed(figure, left - 18, y - 2.5, left - 4, y - 2.5, Other, 1);
            figure.Text(left, y, Fit("other families (n = " + Count(units.Others.Count) + "), pooled", WidthPoints(size) - left - 4), Points, fill: Secondary);
            figure.SourceLast(new(panel ?? "A", "other families", "pool size", units.Others.Count, "families", "units", "Others.Count", N: units.Others.Count));
        }
        figure.Caption = WithholdingLadder.RecoveryCaption(result, units);
        return figure;
    }

    /// <summary>Whole percents; one decimal for values whose whole percents would read the same while they differ.</summary>
    private static string[] WholeUnlessAmbiguous(double[] values)
    {
        string Whole(double v) => Math.Round(100 * v, MidpointRounding.AwayFromZero).ToString("0", CultureInfo.InvariantCulture);
        var ambiguous = values.Select((v, i) => (v, i)).GroupBy(p => Whole(p.v))
            .Where(g => g.Select(p => Math.Round(1000 * p.v)).Distinct().Count() > 1).SelectMany(g => g.Select(p => p.i)).ToHashSet();
        return values.Select((v, i) => ambiguous.Contains(i) ? (100 * v).ToString("0.0", CultureInfo.InvariantCulture) : Whole(v)).ToArray();
    }

    /// <summary>The columns one step's map shows (indexes into <see cref="WithholdingLadder.HeatMapColumns"/>): same, other
    /// and unattributed always; shared and contaminants unless every cell of that map is exactly 0.</summary>
    public static IReadOnlyList<int> LeakColumns(WithholdingLadderResult result, WithholdingFigureUnits units, int step)
    {
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(units);
        var rows = units.Units.Select(u => (u.Members, Pooled: false)).ToList();
        if (units.Others.Count > 0) rows.Add((units.Others, true));
        bool Needed(int column) => rows.Any(r => (WithholdingLadder.UnitLeak(result, step, r.Members, r.Pooled)[column].Mean ?? 0) > 0);
        return new[] { 0, 1, 2, 3, 4 }.Where(c => c is 0 or 1 or 3 || Needed(c)).ToArray();
    }

    /// <summary>
    /// Panel B, one small leak map per withholding step, side by side under panel A's steps: rows are the drawn families
    /// and one pooled row of the others; columns same family, other families, unattributed (shared and contaminants
    /// only when they hold signal). Same family and unattributed on a neutral scale, other families in the warm accent;
    /// whole percents and "&lt; 1" printed; a leak of 1% or more to one family is lettered and named under the maps.
    /// </summary>
    public static PublicationFigure LeakSteps(WithholdingLadderResult result, WithholdingFigureUnits units, PublicationSize size,
        Func<int, string> familyLabel, string? panel = "B")
    {
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(units);
        ArgumentNullException.ThrowIfNull(familyLabel);
        bool narrow = size == PublicationSize.SingleColumn;
        double width = WidthPoints(size), rowHeight = narrow ? 11.5 : 13;
        IReadOnlyList<WithholdingStep> steps = result.Plan.Steps.Skip(1).ToArray();
        IReadOnlyList<IReadOnlyList<int>> columnsByMap = steps.Select(s => LeakColumns(result, units, s.Index)).ToArray();
        IReadOnlyList<int> columns = columnsByMap.SelectMany(c => c).Distinct().OrderBy(c => c).ToArray();
        int widest = columnsByMap.Max(c => c.Count);
        string[] names = { "Same family", "Other families", "Shared", "Unattributed", "Contaminants" };
        var rows = units.Units.Select(u => (Label: u.Abbreviation, Colour: u.Colour, Members: u.Members, Pooled: false)).ToList();
        if (units.Others.Count > 0) rows.Add(("other (n = " + Count(units.Others.Count) + ")", Other, units.Others, true));

        // At 175 mm the maps sit side by side after one column of row labels, in the order of panel A's steps; at 85 mm
        // they are stacked, each at the full width with its own row labels, so every value stays legible.
        double labelWidth = rows.Max(r => Width(r.Label)) + 14;
        double start = labelWidth + 4, room = width - start - 4;
        // Every map keeps the same cell width, set by the map with the most columns; a map with fewer is narrower.
        double mapWidth = narrow ? Math.Min(room - 2, widest * 48) : Math.Min(room / Math.Max(1, steps.Count) - 8, widest * 48);
        double cell = mapWidth / widest;
        bool shortNames = columns.Any(c => names[c].Split(' ').Max(word => Width(word)) > cell - 2);
        if (shortNames) names = new[] { "Same", "Other", "Shared", "Unattr.", "Contam." };
        bool twoLineHeaders = columns.Any(c => Width(names[c]) > cell - 3);
        double headerHeight = 2 * (Points + 2) + 4, columnHeight = (twoLineHeaders ? 2 : 1) * (Points + 2) + 2;
        double blockHeight = headerHeight + columnHeight + rows.Count * rowHeight + 8;

        // Footnotes for leaks of 1% or more to one family, lettered in reading order.
        var notes = new List<string>();
        var marks = new Dictionary<(int Step, int Row), string>();
        for (int r = 0; r < rows.Count; r++)
            for (int k = 0; k < steps.Count; k++)
            {
                if (rows[r].Pooled) continue;
                var destinations = WithholdingLadder.LeakDestinations(result, steps[k].Index, rows[r].Members, .01);
                if (destinations.Count == 0) continue;
                string letter = ((char)('a' + notes.Count)).ToString();
                marks[(k, r)] = letter;
                notes.Add(letter + "  " + rows[r].Label + " " + Arrow + " " + string.Join(", ", destinations.Select(d =>
                    familyLabel(d.Family) + " " + WithholdingLadder.CellPercent(d.Share.Mean) + "%")) + " (" + steps[k].Label.ToLowerInvariant() + ")");
            }
        var key = new List<string>();
        if (shortNames)
        {
            key.AddRange(new[] { "Same: same family", "Other: one other family" });
            if (columns.Contains(2)) key.Add("Shared: two or more families");
            key.Add("Unattr.: no family");
            if (columns.Contains(4)) key.Add("Contam.: contaminants");
        }
        List<string> keyLines = Wrap(key, "; ", width - 8), noteLines = notes.SelectMany(n => Wrap(n.Split(", ").ToList(), ", ", width - 8)).ToList();
        double mapsTop = 16, mapsBottom = mapsTop + (narrow ? steps.Count * blockHeight : blockHeight);
        double keyTop = mapsBottom + 10;
        bool scalesOnTwoLines = narrow;
        double textTop = keyTop + (scalesOnTwoLines ? 23 : 12);
        double heightMm = (textTop + (keyLines.Count + noteLines.Count) * (Points + 3) + 8) * 25.4 / 72;
        var figure = new PublicationFigure(size, heightMm, "Leak maps");
        figure.RegisterStudy("study", result);
        figure.RegisterStudy("units", units);
        foreach (var unit in units.Units) _ = figure.FamilyLabel(unit.FullName, unit.Abbreviation, labelWidth, Points, tight: true);
        var cellSources = new List<object>();
        if (panel != null) figure.Text(4, 11, panel, 9, bold: true);

        for (int k = 0; k < steps.Count; k++)
        {
            double blockTop = narrow ? mapsTop + k * blockHeight : mapsTop;
            IReadOnlyList<int> mapColumns = columnsByMap[k];
            double centre = narrow ? start + mapWidth / 2 : start + room / steps.Count * (k + .5);
            double mapLeft = narrow ? start : centre - cell * mapColumns.Count / 2;
            centre = mapLeft + cell * mapColumns.Count / 2;
            // "Genus withheld" when it fits the map, else the step alone (the caption says each map is a step withheld).
            string heading = Width(steps[k].Label + " withheld") <= mapWidth ? steps[k].Label + " withheld" : Fit(steps[k].Label, mapWidth);
            figure.Text(centre, blockTop + 8, heading, Points, "middle");
            if (steps[k].TaxonName.Length > 0) figure.Text(centre, blockTop + 8 + Points + 2, Taxon(steps[k].TaxonName, mapWidth), Points, "middle", Secondary);
            double columnTop = blockTop + headerHeight + 6, top = blockTop + headerHeight + columnHeight + 4;
            for (int c = 0; c < mapColumns.Count; c++)
            {
                string[] header = twoLineHeaders && names[mapColumns[c]].Contains(' ') ? names[mapColumns[c]].Split(' ', 2) : new[] { names[mapColumns[c]] };
                for (int l = 0; l < header.Length; l++)
                    figure.Text(mapLeft + cell * (c + .5), columnTop + (l + (twoLineHeaders && header.Length == 1 ? 1 : 0)) * (Points + 2),
                        header[l], Points, "middle", Secondary);
            }
            for (int r = 0; r < rows.Count; r++)
            {
                double y = top + r * rowHeight;
                IReadOnlyList<WithholdingStatistic> shares = WithholdingLadder.UnitLeak(result, steps[k].Index, rows[r].Members, rows[r].Pooled);
                int sourceRow = cellSources.Count;
                cellSources.Add(new { Step = steps[k], Family = rows[r].Label, Members = rows[r].Members, Shares = shares });
                for (int c = 0; c < mapColumns.Count; c++)
                {
                    double? mean = shares[mapColumns[c]].Mean;
                    using var source = figure.Source(new(panel ?? "B", rows[r].Label, steps[k].Label + " / " + names[mapColumns[c]],
                        100 * mean, "%", "leak_cells", "[" + sourceRow + "].Shares[" + mapColumns[c] + "].Mean * 100",
                        N: shares[mapColumns[c]].RunCount, Cell: k + "/" + r + "/" + c));
                    double value = mean ?? 0;
                    bool leak = mapColumns[c] == 1;
                    double strength = leak ? (value > 0 ? .18 + .82 * Math.Min(1, value / .25) : 0) : value;
                    string fill = Mix(leak ? WarmAccent : NeutralEnd, strength);
                    figure.Path(Rect(mapLeft + cell * c + .4, y + .4, cell - .8, rowHeight - .8), fill);
                    string text = WithholdingLadder.CellPercent(mean) + (leak && marks.TryGetValue((k, r), out string? letter) ? " " + letter : "");
                    Write(figure, mapLeft + cell * (c + .5), y + rowHeight / 2 + 2.5, text, "middle", HeatNumberColour(fill));
                }
                if (narrow || k == 0)
                {
                    figure.Path(Rect(4, y + rowHeight / 2 - 3, 6, 6), rows[r].Colour);
                    // The label-width rule already selected approved abbreviations. Do not
                    // truncate them again because of sub-point subtraction roundoff.
                    figure.Text(14, y + rowHeight / 2 + 2.5, rows[r].Pooled ? Fit(rows[r].Label, labelWidth - 14) : rows[r].Label, Points);
                }
            }
        }
        figure.RegisterStudy("leak_cells", cellSources);

        // Compact key: the two scales, then the column names and the lettered leaks.
        double x = 4, scaleTop = keyTop;
        foreach (var (end, from, to, label) in new[] { (NeutralEnd, 0.0, 1.0, "same family, unattributed: 0 to 100%"), (WarmAccent, .18, 1.0, "other families: above 0 to 25% or more") })
        {
            for (int s = 0; s < 4; s++) figure.Path(Rect(x + s * 8, scaleTop - 6, 8, 7), Mix(end, from + (to - from) * s / 3), RuleColour, .3);
            figure.Text(x + 36, scaleTop, label, Points, fill: Secondary);
            if (scalesOnTwoLines) scaleTop += 11;
            else x += 36 + Width(label) + 14;
        }
        double line = textTop;
        foreach (string text in keyLines.Concat(noteLines))
        {
            figure.Text(4, line, text, Points, fill: Secondary);
            line += Points + 3;
        }
        figure.Caption = WithholdingLadder.LeakCaption(result, units, step => LeakColumns(result, units, step), familyLabel);
        return figure;
    }

    /// <summary>Parts joined by the separator on as many lines as the width needs, broken between parts.</summary>
    private static List<string> Wrap(IReadOnlyList<string> parts, string separator, double width)
    {
        var lines = new List<string>();
        string current = string.Empty;
        foreach (string part in parts)
        {
            string next = current.Length == 0 ? part : current + separator + part;
            if (current.Length > 0 && Width(next) > width)
            {
                lines.Add(current + separator.TrimEnd());
                next = part;
            }
            current = next;
        }
        if (current.Length > 0) lines.Add(current);
        return lines.Select(l => Fit(l, width)).ToList();
    }
}
