using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace FamilyQuant.Report;

/// <summary>Draws one stored-data packet through the common publication scene and gates.</summary>
public static class CompositionPublication
{
    public const string Title = "Family composition";
    /// <summary>Panel A's neutral default title; a publication names its sample through the caller's title.</summary>
    public const string DefaultPanelTitle = "Composition by protein family";
    public const string Base = "percentages of the signal credited to families, mean over runs";
    private const string MovedKey = "CF1 moved (exactly owned subset)";
    private static string N(double value) => value.ToString("R", CultureInfo.InvariantCulture);
    private static string Percent(double? fraction) => fraction.HasValue ? (fraction.Value * 100).ToString("F1", CultureInfo.InvariantCulture) + "%" : "NA";
    private static string Value(double fraction) => (fraction * 100).ToString("F1", CultureInfo.InvariantCulture);
    private static string UnitNumber(double value) => value.ToString("0.########", CultureInfo.InvariantCulture);

    /// <summary>Panel A leaves the contaminant families out; panel B carries them.</summary>
    private static bool InPanelA(CompositionFigureRow row) => row.Kind != "Contaminants";

    /// <summary>Panel B's family part split by family, in panel A's order: every family and Others row with its stored mean
    /// share of the measured base, when those close on PU1's family-unique bucket; otherwise null and the bucket is whole.</summary>
    public static IReadOnlyList<CompositionFigureRow>? FamilyParts(CompositionFigureData data)
    {
        ArgumentNullException.ThrowIfNull(data);
        var parts = data.Rows.Where(row => row.Kind is "Family" or "Others").ToArray();
        if (data.Closure.SingleOrDefault(row => row.Key == "Family-unique")?.Mean is not double total || parts.Length == 0
            || parts.Any(row => row.MeasuredMean is null)) return null;
        return Math.Abs(parts.Sum(row => row.MeasuredMean!.Value) - total) <= 1e-9 ? parts : null;
    }

    public static PublicationFigure Build(CompositionFigureData data, PublicationSize size, string? panelTitle = null)
    {
        string title = string.IsNullOrWhiteSpace(panelTitle) ? DefaultPanelTitle : panelTitle.Trim();
        bool wide = size == PublicationSize.DoubleColumn;
        double margin = wide ? 12 : 8, font = wide ? 8 : 7, small = wide ? 7 : 6;
        var figure = new PublicationFigure(size, 100, Title);
        figure.RegisterStudy("composition", data);
        var rows = data.Rows.Select((row, index) => (Row: row, Index: index)).Where(item => InPanelA(item.Row)).ToArray();
        // One label style for every row: full labels at 175 mm when all fit within 45% of the width, otherwise abbreviations.
        double widest = rows.Select(item => PublicationFigure.TextWidth(item.Row.Label, font)).DefaultIfEmpty(0).Max();
        bool full = wide && widest + 8 <= .45 * figure.Width;
        double labelWidth = full ? Math.Max(widest + 8, 100) : wide ? 100 : 70;
        string ValueText(CompositionFigureRow row) => row.Mean is double mean ? Value(mean) + (row.SampleSd is double sd ? " ± " + Value(sd) : "") : "";
        double valueRoom = rows.Select(item => PublicationFigure.TextWidth(ValueText(item.Row), small)).DefaultIfEmpty(0).Max() + 8;
        double right = figure.Width - margin, cvWidth = wide ? 54 : 32;
        double left = margin + labelWidth, plotRight = right - cvWidth - valueRoom, plotWidth = plotRight - left;
        double rowHeight = Math.Max(28, data.Runs.Count * 4.2 + 12), rowTop = 40;
        var values = rows.SelectMany(item => item.Row.Runs.Select(run => run.Fraction).Concat(new[] { item.Row.Mean + item.Row.SampleSd, item.Row.Mean - item.Row.SampleSd }))
            .Where(v => v.HasValue).Select(v => v!.Value * 100).ToArray();
        double minimum = values.Length == 0 ? 0 : Math.Min(0, Math.Floor(values.Min() / 10) * 10);
        double maximum = values.Length == 0 ? 100 : Math.Max(10, Math.Ceiling(values.Max() / 10) * 10);
        double X(double fraction) => left + (100 * fraction - minimum) / (maximum - minimum) * plotWidth;
        void Rect(double x, double y, double width, double height, string fill, string stroke = "none", double line = .5)
        {
            if (width <= 0) return;
            figure.Path("M " + N(x) + " " + N(y) + " h " + N(width) + " v " + N(height) + " h " + N(-width) + " Z", fill, stroke, line);
        }
        PublicationDatum Datum(string panel, string series, string category, double? value, string field,
            double? error = null, int? n = null, string unit = "%") => new(panel, series, category, value, unit, "composition", field,
                Error: error, N: n, ErrorKind: error.HasValue ? "sample SD" : "");
        figure.Text(margin, 15, "A", 10);
        figure.Text(margin + 13, 15, title, font);
        figure.Text(right, 30, "CV", small, "end");
        using (figure.Source(Datum("A", "Runs", "available study runs", data.Runs.Count, "Runs.Count", unit: "runs")))
            figure.Text(margin, 30, data.Runs.Count.ToString(CultureInfo.InvariantCulture) + " runs", small);
        for (int position = 0; position < rows.Length; position++)
        {
            var (row, index) = rows[position]; string path = "Rows[" + index + "]";
            double center = rowTop + position * rowHeight + rowHeight / 2;
            string label = figure.FamilyLabel(row.Label, row.Kind == "Assignment conflicts" ? "Conflicts" : "", labelWidth - 6, font, tight: !full);
            figure.Text(margin, center + font / 3, label, font);
            if (row.Mean.HasValue)
            {
                if (row.IdentifiedMean.HasValue && row.DeNovoMean.HasValue)
                {
                    using (figure.Source(Datum("A", row.Key, "Identified", 100 * row.IdentifiedMean, path + ".IdentifiedMean")))
                        Rect(X(0), center - 4, X(row.IdentifiedMean.Value) - X(0), 8, row.Colour);
                    using (figure.Source(Datum("A", row.Key, "De novo", 100 * row.DeNovoMean, path + ".DeNovoMean")))
                        Rect(X(row.IdentifiedMean.Value), center - 4, row.DeNovoMean.Value * 100 / (maximum - minimum) * plotWidth, 8, PeptideSharingPublication.Tint(row.Colour));
                }
                else
                    using (figure.Source(Datum("A", row.Key, "Total; side split unavailable", 100 * row.Mean, path + ".Mean")))
                        Rect(X(0), center - 4, X(row.Mean.Value) - X(0), 8, row.Colour);
                int available = row.Runs.Count(r => r.Fraction.HasValue);
                if (row.SampleSd.HasValue)
                {
                    using var source = figure.Source(Datum("A", row.Key, "Mean and sample SD", 100 * row.Mean, path + ".Mean;" + path + ".SampleSd",
                        100 * row.SampleSd, available));
                    double low = X(row.Mean.Value - row.SampleSd.Value), high = X(row.Mean.Value + row.SampleSd.Value);
                    figure.Line(low, center, high, center, FamilyColours.PublicationInk, .6);
                    figure.Line(low, center - 3, low, center + 3, FamilyColours.PublicationInk, .6);
                    figure.Line(high, center - 3, high, center + 3, FamilyColours.PublicationInk, .6);
                }
                // Mean and SD printed after the whisker and every run dot.
                double end = row.Runs.Where(r => r.Fraction.HasValue).Select(r => r.Fraction!.Value)
                    .Append(row.Mean.Value + (row.SampleSd ?? 0)).Max();
                using (figure.Source(Datum("A", row.Key, "Mean and sample SD, printed", 100 * row.Mean, path + ".Mean;" + path + ".SampleSd",
                    100 * row.SampleSd, available)))
                    figure.Text(X(end) + 4, center + small / 3, ValueText(row), small);
            }
            else figure.Text(left, center + font / 3, "NA", small);
            for (int run = 0; run < row.Runs.Count; run++)
            {
                var reading = row.Runs[run]; if (!reading.Fraction.HasValue) continue;
                using var source = figure.Source(Datum("A", row.Key, reading.Run, 100 * reading.Fraction, path + ".Runs[" + run + "].Fraction", n: 1));
                double y = center + (run - (row.Runs.Count - 1) / 2d) * 4.2;
                figure.Circle(X(reading.Fraction.Value), y, 1, FamilyColours.PublicationInk);
                figure.TagLast(row.Key, reading.Run, N(100 * reading.Fraction.Value));
            }
            using (figure.Source(Datum("A", row.Key, "CV", 100 * row.Cv, path + ".Cv")))
                figure.Text(right, center + font / 3, Percent(row.Cv), small, "end");
        }
        double axis = rowTop + Math.Max(1, rows.Length) * rowHeight + 3;
        figure.Line(left, axis, plotRight, axis, FamilyColours.PublicationMuted, .4);
        var tickList = new List<double>();
        for (double tick = minimum; tick <= maximum + 1e-9; tick += 10) tickList.Add(tick);
        double[] ticks = tickList.ToArray();
        for (int index = 0; index < ticks.Length; index++)
        {
            double tick = ticks[index];
            using var source = figure.Source(new PublicationDatum("A", "Axis", "tick", tick, "%", "layout", "AxisTicks[" + index + "]"));
            figure.Text(X(tick / 100), axis + 13, UnitNumber(tick), small, "middle");
        }
        figure.Text((left + plotRight) / 2, axis + 25, "% of the signal credited to families", small, "middle");
        figure.Text(margin, axis + 39, "Dark: identified; light: de novo. Dots: runs; whiskers and values: mean ± SD.", small);
        double bTop = axis + 61;
        figure.Text(margin, bTop, "B", 10);
        figure.Text(margin + 13, bTop, "Measured base: PSM and de novo", font);
        var buckets = data.Closure.Where(row => CompositionFigureInputs.ClosureKeys.Contains(row.Key, StringComparer.Ordinal)).ToArray();
        var shown = buckets.Where(row => row.Key != PeptideSharingStudy.AssignmentConflicts || row.Mean > 0).ToArray();
        var parts = FamilyParts(data);
        // The strip leaves a row above it for the names of parts whose colour cannot carry text.
        double cursor = margin, stripY = bTop + 22, stripWidth = right - margin;
        var above = new List<(double Left, double Right)>();
        string Colour(string key) => key switch { "Family-unique" => FamilyColours.Palette[0], "Shared between families" => FamilyColours.Neutral("shared between families"),
            "Contaminants" => FamilyColours.Neutral("contaminants"), "Unattributed" => FamilyColours.Neutral("unattributed"), _ => FamilyColours.Neutral("others") };
        void DirectLabel(CompositionFigureRow part, double x, double width)
        {
            // A name only where it fits the part: inside when it reads at 4.5:1 or better on the family colour, otherwise
            // just above the strip in ink, unless that would touch another name there.
            string abbreviation = PublicationFigure.AbbreviationOf(part.Label);
            double textWidth = PublicationFigure.TextWidth(abbreviation.Length > 0 ? abbreviation : part.Label, small);
            if (textWidth + 4 > width) return;
            string ink = FamilyColours.ContrastRatio(FamilyColours.PublicationInk, part.Colour) >= FamilyColours.ContrastRatio(FamilyColours.PublicationPaper, part.Colour)
                ? FamilyColours.PublicationInk : FamilyColours.PublicationPaper;
            double centre = x + width / 2;
            if (FamilyColours.ContrastRatio(ink, part.Colour) >= 4.5)
            {
                figure.Text(centre, stripY + 6 + small / 3, figure.FamilyLabel(part.Label, "", width - 4, small, tight: true), small, "middle", ink);
                return;
            }
            double low = centre - textWidth / 2 - 2, high = centre + textWidth / 2 + 2;
            if (above.Any(span => low < span.Right && high > span.Left)) return;
            above.Add((low, high));
            figure.Text(centre, stripY - 3, figure.FamilyLabel(part.Label, "", width - 4, small, tight: true), small, "middle");
        }
        if (buckets.Length == 5 && buckets.All(row => row.Mean.HasValue))
        {
            foreach (var row in shown)
            {
                if (row.Key == "Family-unique" && parts != null)
                {
                    foreach (var part in parts)
                    {
                        double width = part.MeasuredMean!.Value * stripWidth;
                        using (figure.Source(Datum("B", part.Key, "Mean of per-run shares of the measured base", 100 * part.MeasuredMean,
                            "Rows[" + data.Rows.ToList().IndexOf(part) + "].MeasuredMean")))
                            Rect(cursor, stripY, width, 12, part.Colour);
                        DirectLabel(part, cursor, width);
                        cursor += width;
                    }
                    continue;
                }
                using var source = figure.Source(Datum("B", row.Key, "Mean of per-run shares", 100 * row.Mean,
                    "Closure[" + data.Closure.ToList().IndexOf(row) + "].Mean", 100 * row.SampleSd, row.AvailableRuns));
                double bucketWidth = row.Mean!.Value * stripWidth;
                Rect(cursor, stripY, bucketWidth, 12, Colour(row.Key)); cursor += bucketWidth;
            }
        }
        else figure.Text(margin, stripY + 8, "NA: measured-base partition requires the PU1 input.", small);
        double legendY = stripY + 29;
        foreach (var row in shown)
        {
            bool split = row.Key == "Family-unique" && parts != null;
            if (!split) Rect(margin, legendY - 5, 5, 5, Colour(row.Key));
            using (figure.Source(Datum("B", row.Key, "Mean of per-run shares", 100 * row.Mean,
                "Closure[" + data.Closure.ToList().IndexOf(row) + "].Mean", 100 * row.SampleSd, row.AvailableRuns)))
                figure.Text(split ? margin : margin + 9, legendY, (split ? row.Label + ", coloured as in A" : row.Label) + ": " + Percent(row.Mean), small);
            legendY += 11;
        }
        // The CF1 strip appears only when the moved proteins own signal exactly, or its absence needs an NA.
        var moved = data.Closure.SingleOrDefault(row => row.Key == MovedKey);
        bool movedShown = moved != null && moved.Mean != 0;
        int? excluded = data.ExcludedOwnership.Count == data.Runs.Count && data.Runs.Count > 0
            ? data.ExcludedOwnership.Sum(row => row.UnresolvedRepresentatives) : null;
        if (moved != null && movedShown)
        {
            int index = data.Closure.ToList().IndexOf(moved);
            using (figure.Source(Datum("B", "CF1 moved", "Exactly owned subset", 100 * moved.Mean, "Closure[" + index + "].Mean",
                100 * moved.SampleSd, moved.AvailableRuns)))
            {
                if (moved.Mean > 0 && buckets.All(row => row.Mean.HasValue))
                    Rect(margin, stripY + 9, moved.Mean.Value * stripWidth, 3, FamilyColours.PublicationInk);
                figure.Text(margin, legendY + 4, "CF1 exact subset: " + Percent(moved.Mean), small);
            }
            using (figure.Source(Datum("B", "CF1 moved", "Excluded ambiguous/unavailable ownership", excluded, "ExcludedOwnership.UnresolvedRepresentatives.Sum", unit: "representatives")))
                figure.Text(margin, legendY + 15, "Excluded ownership: " + (excluded?.ToString(CultureInfo.InvariantCulture) ?? "NA") + " representatives", small);
        }
        double bottom = legendY + (movedShown ? 29 : 4);
        figure.SetHeightPoints(bottom + 10);
        figure.RegisterStudy("layout", new { AxisTicks = ticks, AxisMinimum = minimum, AxisMaximum = maximum, RowHeight = rowHeight });
        figure.Caption = Caption(data, title);
        return figure;
    }

    /// <summary>The figure legend, short (about 1,200 characters): the base, the marks, where contaminants are, the CF1
    /// strip or why it is absent, the decoy check and any unavailable input. The full method text is <see cref="MethodNotes"/>.</summary>
    public static string Caption(CompositionFigureData data, string? panelTitle = null)
    {
        ArgumentNullException.ThrowIfNull(data);
        string title = string.IsNullOrWhiteSpace(panelTitle) ? DefaultPanelTitle : panelTitle.Trim();
        var contaminants = data.Rows.FirstOrDefault(row => row.Kind == "Contaminants");
        var family = data.Closure.SingleOrDefault(row => row.Key == "Family-unique");
        var moved = data.Closure.SingleOrDefault(row => row.Key == MovedKey);
        var decoy = data.Closure.SingleOrDefault(row => row.Unit == "PSMs");
        var text = new StringBuilder(title + ". A, " + Base + " (n = " + data.Runs.Count.ToString(CultureInfo.InvariantCulture)
            + " runs), for the families above 1% of that signal (up to " + data.TopN.ToString(CultureInfo.InvariantCulture)
            + "); the remaining families form Others" + (data.Rows.Any(row => row.Kind == "Assignment conflicts") ? " and assignment conflicts keep their own row" : "")
            + ". Dark: identified peptides; light: de novo peptides. Dots: single runs; whiskers and printed values: mean ± sample SD (n - 1); CV = SD/mean. ");
        if (contaminants?.Mean is double share)
            text.Append("Contaminant families (" + Percent(share) + " of the credited signal) are left out of A and shown in B. ");
        if (family?.Mean is double)
        {
            text.Append("B, the measured base (identified and de novo peptide signal), mean over runs: "
                + (FamilyParts(data) != null ? "families in A's colours and order" : "families as one segment (their stored shares of this base are unavailable or do not close on it)")
                + ", then shared between families, contaminants and unattributed"
                + (data.Closure.Any(row => row.Key == PeptideSharingStudy.AssignmentConflicts && row.Mean > 0) ? ", and assignment conflicts" : "") + ". ");
        }
        else if (family != null) text.Append("B: " + family.Reason + " ");
        if (moved != null)
            text.Append(moved.Mean == 0 ? "No protein moved by CF1 carries exactly owned signal, so B shows no CF1 overlay. "
                : moved.Mean is double owned ? "The dark line in B is the exactly owned signal of the proteins CF1 moved (" + Percent(owned)
                    + "); representatives with ambiguous ownership are excluded, never divided (ownership_counts.csv), and " + PeptideSharingStudy.DeNovoDefinition + ". "
                : moved.Reason + " ");
        if (decoy != null) text.Append(decoy.Reason.Split(". ")[0].TrimEnd('.') + ". ");
        var unsplit = data.Rows.Where(row => InPanelA(row) && row.Mean.HasValue && (!row.IdentifiedMean.HasValue || !row.DeNovoMean.HasValue))
            .Select(row => row.Label).ToArray();
        if (unsplit.Length > 0)
            text.Append(string.Join(", ", unsplit) + (unsplit.Length == 1 ? " has" : " have") + " no stored identified/de novo split and " + (unsplit.Length == 1 ? "is" : "are") + " drawn in one shade. ");
        var handled = data.Closure.Select(row => row.Reason).Append(CompositionFigureData.SideSplitNotice).ToHashSet(StringComparer.Ordinal);
        foreach (string notice in data.Notices.Distinct(StringComparer.Ordinal).Where(n => !handled.Contains(n) && !n.StartsWith("Panel C omitted", StringComparison.Ordinal)))
            text.Append(notice).Append(' ');
        return text.ToString().TrimEnd();
    }

    /// <summary>The complete method text and every stored notice, written beside the figure (composition_method_notes.txt).</summary>
    public static string MethodNotes(CompositionFigureData data)
    {
        ArgumentNullException.ThrowIfNull(data);
        return "A. Ranked families above 1% of native credited-family signal, up to the requested top " + data.TopN.ToString(CultureInfo.InvariantCulture)
            + "; remaining eligible families form Others. Contaminants are on that same assigned denominator and appear in B only. "
            + "Bars show the arithmetic mean of per-run shares, split into identified and de novo side shares when stored. Dots retain the exact per-run values; vertical offsets only distinguish runs. Whiskers show sample SD (n-1); CV is SD/mean. "
            + "B. PU1's stored PSM and de novo measured-base partition; the family part is split by each family's stored mean share of the same measured base when those shares close on it. "
            + "Assignment conflicts are shown separately when nonzero and always retained in closure.csv. "
            + "The CF1 overlay is the subset with exact stored single-protein ownership; ambiguous or unavailable ownership is excluded and counted in ownership_counts.csv; it is not drawn when that subset is zero. "
            + "Stored PU1 ownership follows this definition: " + PeptideSharingStudy.DeNovoDefinition + ". "
            + "Decoy-check counts are global PSM counts, not per-run ion current. "
            + string.Join(" ", data.Notices.Distinct(StringComparer.Ordinal));
    }
}
