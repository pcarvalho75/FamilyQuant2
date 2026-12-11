using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace FamilyQuant.Report;

/// <summary>
/// The withholding ladder's two publication figures, graphics and a compact key only: titles, definitions and the
/// values table go to the caption (<see cref="WithholdingLadder.RecoveryCaption"/>, <see cref="WithholdingLadder.LeakCaption"/>).
/// Every colour comes from <see cref="FamilyColours"/>: the families' stored colours, and its neutral greys for the other
/// families, secondary text, rules and the heat-map scale. Text is the writer's default ink, regular weight except the
/// panel letter, never below 7 pt.
/// </summary>
public static class WithholdingLadderFigures
{
    private const double Points = 7;
    private static readonly string Secondary = FamilyColours.Neutral("contaminants");
    private static readonly string Other = FamilyColours.Neutral("others");
    private static readonly string Paper = Rgb(255, 255, 255);
    private static readonly string RuleColour = Mix(FamilyColours.Neutral("unattributed"), .5);
    // The heat map's single-hue sequential scale runs from the paper to the darkest neutral.
    private static readonly string ScaleEnd = FamilyColours.Neutral("contaminants");

    private static string Rgb(int r, int g, int b) => string.Format(CultureInfo.InvariantCulture, "#{0:X2}{1:X2}{2:X2}", r, g, b);

    /// <summary>A colour laid over the paper at the given strength (0 is the paper, 1 the colour).</summary>
    private static string Mix(string colour, double strength)
    {
        double f = Math.Clamp(strength, 0, 1);
        int Channel(int at) => (int)Math.Round(255 + (int.Parse(colour.Substring(at, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture) - 255) * f);
        return Rgb(Channel(1), Channel(3), Channel(5));
    }

    private static string N(double value) => value.ToString("R", CultureInfo.InvariantCulture);

    private static string Rect(double x, double y, double width, double height) =>
        "M" + N(x) + " " + N(y) + "h" + N(width) + "v" + N(height) + "h" + N(-width) + "z";

    // Arial advance widths per 1000 units of the em, for layout; other characters count as a lowercase letter.
    private const string Narrow = " !,./:;IJfijlt[]\\|'";
    private static double Width(string text, double points = Points) => text.Sum(c =>
        c is 'i' or 'j' or 'l' or '\'' ? 222 : Narrow.Contains(c) ? 278 : c is 'r' or '-' or '(' or ')' ? 333
        : c is 'm' or 'M' ? 833 : c is 'w' ? 722 : c is 'W' ? 944 : c is '%' ? 889
        : c is 'c' or 'k' or 's' or 'v' or 'x' or 'y' or 'z' or 'J' ? 500
        : char.IsUpper(c) ? (c is 'C' or 'D' or 'H' or 'N' or 'R' or 'U' ? 722 : c is 'G' or 'O' or 'Q' ? 778 : c is 'F' or 'T' or 'Z' ? 611 : c is 'L' ? 556 : 667)
        : 556) * points / 1000;

    /// <summary>The text, shortened with "..." until it fits the room.</summary>
    private static string Fit(string text, double room)
    {
        if (Width(text) <= room) return text;
        for (int length = text.Length - 1; length > 1; length--)
            if (Width(text.Substring(0, length).TrimEnd() + "...") <= room) return text.Substring(0, length).TrimEnd() + "...";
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

    /// <summary>Recovery per family against the ladder step: one line per ranked family in its colour, joined run means
    /// with SD whiskers, labelled at the end with its abbreviation and last-step value (leader lines where labels
    /// are stacked); the other families as their median line and interquartile band.</summary>
    public static PublicationFigure Recovery(WithholdingLadderResult result, WithholdingFigureUnits units, PublicationSize size, string? panel = "A")
    {
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(units);
        bool narrow = size == PublicationSize.SingleColumn;
        double width = WidthPoints(size), heightMm = narrow ? 78 : 95, height = heightMm * 72 / 25.4;
        var figure = new PublicationFigure(size, heightMm, "Recovery per family across the withholding ladder");
        IReadOnlyList<WithholdingStep> steps = result.Plan.Steps;
        var labels = units.Units.Select(u => (Unit: u, Points: steps.Select(s => UnitPoint(result, s.Index, u.Members)).ToArray())).ToList();
        double labelRoom = labels.Count == 0 ? 0 : labels.Max(l => Width(l.Unit.Abbreviation + " 100.0%")) + 12;
        double left = 26, right = width - Math.Max(narrow ? 44 : 56, labelRoom) - 4, top = 30, bottom = height - (narrow ? 46 : 48);
        double X(int i) => steps.Count == 1 ? (left + right) / 2 : left + (right - left) * i / (steps.Count - 1);
        double Y(double fraction) => bottom - (bottom - top) * Math.Clamp(fraction, 0, 1);

        if (panel != null) figure.Text(4, 11, panel, 9, bold: true);
        figure.Text(left - 18, 21, "Recovered share of the family's full-database signal (%)", Points);
        for (int i = 0; i <= 4; i++)
        {
            double y = Y(i / 4.0);
            figure.Line(left, y, right, y, RuleColour, .35);
            figure.Text(left - 4, y + 2.5, (25 * i).ToString(CultureInfo.InvariantCulture), Points, "end", Secondary);
        }
        double spacing = steps.Count > 1 ? (right - left) / (steps.Count - 1) : right - left;
        for (int i = 0; i < steps.Count; i++)
        {
            // A label too wide for its step goes on two lines where a taxon would be (the full database has none).
            string[] words = steps[i].Label.Split(' ', 2);
            bool split = Width(steps[i].Label) > spacing - 8 && words.Length == 2 && steps[i].TaxonName.Length == 0;
            figure.Text(X(i), bottom + 10, split ? words[0] : steps[i].Label, Points, "middle");
            if (split) figure.Text(X(i), bottom + 19, words[1], Points, "middle");
            if (steps[i].TaxonName.Length > 0) figure.Text(X(i), bottom + 19, Taxon(steps[i].TaxonName, spacing - 4), Points, "middle", Secondary);
        }

        // The other families: interquartile band and median line.
        IReadOnlyList<WithholdingBand> band = WithholdingLadder.OthersBand(result, units.Others);
        var drawn = band.Select((b, i) => (b, i)).Where(p => p.b.Median.HasValue).ToList();
        if (drawn.Count > 0)
        {
            string path = "M" + string.Join(" L", drawn.Select(p => N(X(p.i)) + " " + N(Y(p.b.Upper!.Value))))
                + " L" + string.Join(" L", drawn.AsEnumerable().Reverse().Select(p => N(X(p.i)) + " " + N(Y(p.b.Lower!.Value)))) + " Z";
            figure.Path(path, Mix(Other, .22));
            for (int k = 1; k < drawn.Count; k++)
                figure.Line(X(drawn[k - 1].i), Y(drawn[k - 1].b.Median!.Value), X(drawn[k].i), Y(drawn[k].b.Median!.Value), Other, .6);
        }

        foreach (var (unit, values) in labels.AsEnumerable().Reverse())
        {
            for (int i = 0; i < values.Length; i++)
            {
                if (values[i].Mean is not double mean) continue;
                if (i > 0 && values[i - 1].Mean is double previous) figure.Line(X(i - 1), Y(previous), X(i), Y(mean), unit.Colour, narrow ? 1 : 1.2);
                if (values[i].StandardDeviation is double sd && sd > 0) figure.Line(X(i), Y(mean - sd), X(i), Y(mean + sd), unit.Colour, .5);
                figure.Circle(X(i), Y(mean), narrow ? 1.4 : 1.7, unit.Colour);
            }
        }

        // End labels: stacked with leader lines, never overlapping, whole percents unless two would read the same.
        var ends = labels.Select(l => (l.Unit, Value: l.Points.LastOrDefault(p => p.Mean.HasValue)?.Mean)).Where(e => e.Value.HasValue)
            .Select(e => (e.Unit, Value: e.Value!.Value)).OrderBy(e => Y(e.Value)).ThenBy(e => e.Unit.Abbreviation, StringComparer.Ordinal).ToList();
        var texts = WholeUnlessAmbiguous(ends.Select(e => e.Value).ToArray());
        double[] at = ends.Select(e => Y(e.Value)).ToArray();
        double gap = Points + 1.5;
        for (int i = 1; i < at.Length; i++) at[i] = Math.Max(at[i], at[i - 1] + gap);
        if (at.Length > 0) at[^1] = Math.Min(at[^1], bottom + 4);
        for (int i = at.Length - 2; i >= 0; i--) at[i] = Math.Min(at[i], at[i + 1] - gap);
        int lastStep = steps.Count - 1;
        for (int i = 0; i < ends.Count; i++)
        {
            double y = Y(ends[i].Value), labelX = right + 10;
            if (Math.Abs(at[i] - y) > .5) figure.Line(X(lastStep) + 2.5, y, labelX - 2, at[i], ends[i].Unit.Colour, .4);
            else figure.Line(X(lastStep) + 2.5, y, labelX - 2, y, ends[i].Unit.Colour, .4);
            figure.Text(labelX, at[i] + 2.5, ends[i].Unit.Abbreviation + " " + texts[i] + "%", Points, fill: ends[i].Unit.Colour);
        }

        if (units.Others.Count > 0)
        {
            double y = height - 12;
            figure.Path(Rect(left - 18, y - 5, 14, 6), Mix(Other, .22));
            figure.Line(left - 18, y - 2, left - 4, y - 2, Other, .6);
            figure.Text(left, y, "other families (n = " + units.Others.Count.ToString(CultureInfo.InvariantCulture) + "), median and IQR", Points, fill: Secondary);
        }
        return figure;
    }

    private static WithholdingStatistic UnitPoint(WithholdingLadderResult result, int step, IReadOnlySet<int> members) =>
        WithholdingLadder.UnitRecovery(result, step, members);

    /// <summary>Whole percents; one decimal for values whose whole percents would read the same while they differ.</summary>
    private static string[] WholeUnlessAmbiguous(double[] values)
    {
        string Whole(double v) => Math.Round(100 * v, MidpointRounding.AwayFromZero).ToString("0", CultureInfo.InvariantCulture);
        var ambiguous = values.Select((v, i) => (v, i)).GroupBy(p => Whole(p.v))
            .Where(g => g.Select(p => Math.Round(1000 * p.v)).Distinct().Count() > 1).SelectMany(g => g.Select(p => p.i)).ToHashSet();
        return values.Select((v, i) => ambiguous.Contains(i) ? (100 * v).ToString("0.0", CultureInfo.InvariantCulture) : Whole(v)).ToArray();
    }

    /// <summary>The leak matrix of one step as a heat map: the ranked families and one pooled row of the other families;
    /// columns same family first, then other families, shared, unattributed and contaminants; a single-hue scale with
    /// the whole-percent value printed in each cell, and a compact scale key.</summary>
    public static PublicationFigure LeakHeatMap(WithholdingLadderResult result, WithholdingFigureUnits units, int step, PublicationSize size, string? panel = "B")
    {
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(units);
        bool narrow = size == PublicationSize.SingleColumn;
        double width = WidthPoints(size), rowHeight = narrow ? 12 : 14;
        var rows = units.Units.Select(u => (Lines: new[] { u.Abbreviation }, Colour: u.Colour, Members: u.Members, Pooled: false)).ToList();
        if (units.Others.Count > 0)
        {
            string n = "(n = " + units.Others.Count.ToString(CultureInfo.InvariantCulture) + ")";
            rows.Add((narrow ? new[] { "other families", n } : new[] { "other families " + n }, Other, units.Others, true));
        }
        double rowsHeight = rows.Sum(r => Math.Max(rowHeight, r.Lines.Length * (Points + 1.5) + 3));

        // Column widths from the headers. At 85 mm a header is set on two lines, a long single word hyphenated.
        IReadOnlyList<string> columns = WithholdingLadder.HeatMapColumns;
        string[][] headers = columns.Select(c => !narrow ? new[] { c } : c.Contains(' ') ? c.Split(' ', 2)
            : c.Length > 10 ? new[] { c.Substring(0, (c.Length + 2) / 2) + "-", c.Substring((c.Length + 2) / 2) } : new[] { c }).ToArray();
        double[] cell = headers.Select(h => Math.Max(narrow ? 24 : 40, h.Max(l => Width(l)) + 6)).ToArray();
        double labelLeft = 16, labelRoom = width - 6 - cell.Sum() - labelLeft - 8;
        rows = rows.Select(r => (r.Lines.Select(l => Fit(l, labelRoom)).ToArray(), r.Colour, r.Members, r.Pooled)).ToList();
        double cellsLeft = labelLeft + rows.Max(r => r.Lines.Max(l => Width(l))) + 8, room = width - cellsLeft - 6;
        double extra = room - cell.Sum();
        if (extra > 0) cell = cell.Select(c => c + extra / cell.Length).ToArray();
        int headerLines = headers.Max(h => h.Length);
        double top = 20 + headerLines * (Points + 2);
        double heightMm = (top + rowsHeight + 40) * 25.4 / 72;
        var figure = new PublicationFigure(size, heightMm, "Leak matrix");

        if (panel != null) figure.Text(4, 11, panel, 9, bold: true);
        double x = cellsLeft;
        for (int c = 0; c < columns.Count; c++)
        {
            for (int l = 0; l < headers[c].Length; l++)
                figure.Text(x + cell[c] / 2, top - 5 - (headers[c].Length - 1 - l) * (Points + 2), headers[c][l], Points, "middle");
            x += cell[c];
        }
        double y = top;
        foreach (var (lines, colour, members, pooled) in rows)
        {
            double h = Math.Max(rowHeight, lines.Length * (Points + 1.5) + 3);
            figure.Path(Rect(4, y + h / 2 - 3, 6, 6), colour);
            for (int l = 0; l < lines.Length; l++)
                figure.Text(labelLeft, y + h / 2 + 2.5 + (l - (lines.Length - 1) / 2.0) * (Points + 1.5), lines[l], Points);
            IReadOnlyList<WithholdingStatistic> shares = WithholdingLadder.UnitLeak(result, step, members, pooled);
            x = cellsLeft;
            for (int c = 0; c < columns.Count; c++)
            {
                double value = shares[c].Mean ?? 0;
                figure.Path(Rect(x + .4, y + .4, cell[c] - .8, h - .8), Mix(ScaleEnd, shares[c].Mean.HasValue ? value : 0));
                // Paper-coloured text only on the darker cells, where it keeps its contrast; else the default ink.
                string text = WithholdingLadder.CellPercent(shares[c].Mean);
                if (value > .7) figure.Text(x + cell[c] / 2, y + h / 2 + 2.5, text, Points, "middle", Paper);
                else figure.Text(x + cell[c] / 2, y + h / 2 + 2.5, text, Points, "middle");
                x += cell[c];
            }
            y += h;
        }

        // Compact key: the scale with its ends.
        double keyY = y + 16, keyX = cellsLeft;
        figure.Text(labelLeft, keyY, "% of the row's full-database signal", Points, fill: Secondary);
        double keyLeft = Math.Max(keyX, labelLeft + Width("% of the row's full-database signal") + 8);
        for (int k = 0; k <= 4; k++)
        {
            double sx = keyLeft + k * 16;
            figure.Path(Rect(sx, keyY - 6, 16, 7), Mix(ScaleEnd, k / 4.0), RuleColour, .3);
            figure.Text(sx + 8, keyY + 9, (25 * k).ToString(CultureInfo.InvariantCulture), Points, "middle", Secondary);
        }
        return figure;
    }

}
