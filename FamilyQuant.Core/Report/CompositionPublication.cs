using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace FamilyQuant.Report;

/// <summary>Draws one stored-data packet through the common publication scene and gates.</summary>
public static class CompositionPublication
{
    public const string Title = "Family composition";
    private static string N(double value) => value.ToString("R", CultureInfo.InvariantCulture);
    private static string Percent(double? fraction) => fraction.HasValue ? (fraction.Value * 100).ToString("F1", CultureInfo.InvariantCulture) + "%" : "NA";
    private static string UnitNumber(double value) => value.ToString("0.########", CultureInfo.InvariantCulture);

    public static PublicationFigure Build(CompositionFigureData data, PublicationSize size)
    {
        bool wide = size == PublicationSize.DoubleColumn;
        double margin = wide ? 12 : 8, font = wide ? 8 : 7, small = wide ? 7 : 6;
        var figure = new PublicationFigure(size, 100, Title);
        figure.RegisterStudy("composition", data);
        double right = figure.Width - margin, labelWidth = wide ? 155 : 70, cvWidth = wide ? 54 : 32;
        double left = margin + labelWidth, plotRight = right - cvWidth - 8, plotWidth = plotRight - left;
        double rowHeight = Math.Max(28, data.Runs.Count * 4.2 + 12), rowTop = 40;
        var values = data.Rows.SelectMany(row => row.Runs.Select(run => run.Fraction).Concat(new[] { row.Mean + row.SampleSd, row.Mean - row.SampleSd }))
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
        figure.Text(margin + 13, 15, "Credited-family composition", font);
        figure.Text(right, 30, "CV", small, "end");
        using (figure.Source(Datum("A", "Runs", "available study runs", data.Runs.Count, "Runs.Count", unit: "runs")))
            figure.Text(margin, 30, data.Runs.Count.ToString(CultureInfo.InvariantCulture) + " runs", small);
        for (int index = 0; index < data.Rows.Count; index++)
        {
            var row = data.Rows[index]; string path = "Rows[" + index + "]";
            double center = rowTop + index * rowHeight + rowHeight / 2;
            string label = figure.FamilyLabel(row.Label, row.Kind == "Assignment conflicts" ? "Conflicts" : "", labelWidth - 6, font);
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
                if (row.SampleSd.HasValue)
                {
                    using var source = figure.Source(Datum("A", row.Key, "Mean and sample SD", 100 * row.Mean, path + ".Mean;" + path + ".SampleSd",
                        100 * row.SampleSd, row.Runs.Count(r => r.Fraction.HasValue)));
                    double low = X(row.Mean.Value - row.SampleSd.Value), high = X(row.Mean.Value + row.SampleSd.Value);
                    figure.Line(low, center, high, center, FamilyColours.PublicationInk, .6);
                    figure.Line(low, center - 3, low, center + 3, FamilyColours.PublicationInk, .6);
                    figure.Line(high, center - 3, high, center + 3, FamilyColours.PublicationInk, .6);
                }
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
        double axis = rowTop + Math.Max(1, data.Rows.Count) * rowHeight + 3;
        figure.Line(left, axis, plotRight, axis, FamilyColours.PublicationMuted, .4);
        double[] ticks = minimum < 0 ? new[] { minimum, 0, maximum } : new[] { 0, maximum / 2, maximum };
        for (int index = 0; index < ticks.Length; index++)
        {
            double tick = ticks[index];
            using var source = figure.Source(new PublicationDatum("A", "Axis", "tick", tick, "%", "layout", "AxisTicks[" + index + "]"));
            figure.Text(X(tick / 100), axis + 13, UnitNumber(tick), small, index == 0 ? "start" : index == ticks.Length - 1 ? "end" : "middle");
        }
        figure.Text((left + plotRight) / 2, axis + 25, "% of credited-family signal", small, "middle");
        figure.Text(margin, axis + 39, "Dark: identified. Light: de novo. Dots: runs; whiskers: SD.", small);
        double bTop = axis + 61;
        figure.Text(margin, bTop, "B", 10);
        figure.Text(margin + 13, bTop, "Measured base: PSM and de novo", font);
        var buckets = data.Closure.Where(row => CompositionFigureInputs.ClosureKeys.Contains(row.Key, StringComparer.Ordinal)).ToArray();
        var shown = buckets.Where(row => row.Key != PeptideSharingStudy.AssignmentConflicts || row.Mean > 0).ToArray();
        double cursor = margin, stripY = bTop + 12, stripWidth = right - margin;
        string Colour(string key) => key switch { "Family-unique" => FamilyColours.Palette[0], "Shared between families" => FamilyColours.Neutral("shared between families"),
            "Contaminants" => FamilyColours.Neutral("contaminants"), "Unattributed" => FamilyColours.Neutral("unattributed"), _ => FamilyColours.Neutral("others") };
        if (buckets.Length == 5 && buckets.All(row => row.Mean.HasValue))
        {
            foreach (var row in shown)
            {
                using var source = figure.Source(Datum("B", row.Key, "Mean of per-run shares", 100 * row.Mean,
                    "Closure[" + data.Closure.ToList().IndexOf(row) + "].Mean", 100 * row.SampleSd, row.AvailableRuns));
                double width = row.Mean!.Value * stripWidth;
                Rect(cursor, stripY, width, 12, Colour(row.Key)); cursor += width;
            }
        }
        else figure.Text(margin, stripY + 8, "NA: measured-base partition requires the PU1 input.", small);
        double legendY = stripY + 29;
        foreach (var row in shown)
        {
            Rect(margin, legendY - 5, 5, 5, Colour(row.Key));
            using (figure.Source(Datum("B", row.Key, "Mean of per-run shares", 100 * row.Mean,
                "Closure[" + data.Closure.ToList().IndexOf(row) + "].Mean", 100 * row.SampleSd, row.AvailableRuns)))
                figure.Text(margin + 9, legendY, row.Label + ": " + Percent(row.Mean), small);
            legendY += 11;
        }
        var moved = data.Closure.SingleOrDefault(row => row.Key == "CF1 moved (exactly owned subset)");
        int? excluded = data.ExcludedOwnership.Count == data.Runs.Count && data.Runs.Count > 0
            ? data.ExcludedOwnership.Sum(row => row.UnresolvedRepresentatives) : null;
        if (moved != null)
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
        double bottom = legendY + 29;
        if (data.Subclasses is { } subclass)
        {
            double cTop = bottom + 12;
            figure.Text(margin, cTop, "C", 10);
            figure.Text(margin + 13, cTop, "Stored lectin subclass partition", font);
            string colour = data.AllFamilies.SingleOrDefault(row => row.FamilyIds.Contains(subclass.FamilyUserId))?.Colour ?? FamilyColours.Palette[0];
            string[] fills = { colour, PeptideSharingPublication.Tint(colour), FamilyColours.Neutral("unattributed") };
            cursor = margin;
            for (int i = 0; i < subclass.Parts.Count; i++)
            {
                var part = subclass.Parts[i];
                using var source = figure.Source(Datum("C", subclass.Family, part.Label, 100 * part.Fraction, "Subclasses.Parts[" + i + "].Fraction"));
                Rect(cursor, cTop + 12, part.Fraction * stripWidth, 10, fills[i]); cursor += part.Fraction * stripWidth;
                figure.Text(margin, cTop + 36 + i * 11, part.Label + ": " + Percent(part.Fraction), small);
            }
            figure.Text(margin, cTop + 75, "% of stored pooled family signal", small);
            bottom = cTop + 87;
        }
        figure.SetHeightPoints(bottom + 10);
        figure.RegisterStudy("layout", new { AxisTicks = ticks, AxisMinimum = minimum, AxisMaximum = maximum, RowHeight = rowHeight });
        figure.Caption = Caption(data);
        return figure;
    }

    public static string Caption(CompositionFigureData data) =>
        "A. Ranked families above 1% of native credited-family signal, up to the requested top " + data.TopN.ToString(CultureInfo.InvariantCulture)
        + "; remaining eligible families form Others. Contaminants retain their own neutral row on that same assigned denominator. "
        + "Bars show the arithmetic mean of per-run shares, split into identified and de novo side shares when stored. Dots retain the exact per-run values; vertical offsets only distinguish runs. Whiskers show sample SD (n-1); CV is SD/mean. "
        + "B. PU1's stored PSM and de novo measured-base partition; assignment conflicts are shown separately when nonzero and always retained in closure.csv. "
        + "The CF1 overlay is the subset with exact stored single-protein ownership; ambiguous or unavailable ownership is excluded and counted in ownership_counts.csv. "
        + "Stored PU1 ownership follows this definition: " + PeptideSharingStudy.DeNovoDefinition + ". "
        + "Decoy-check counts are global PSM counts, not per-run ion current. "
        + (data.Subclasses != null ? "C. " + data.Subclasses.Family + ": explicit stored subclass signal, all runs pooled; no subclass is inferred from a family name. " : "")
        + string.Join(" ", data.Notices.Distinct(StringComparer.Ordinal));
}
