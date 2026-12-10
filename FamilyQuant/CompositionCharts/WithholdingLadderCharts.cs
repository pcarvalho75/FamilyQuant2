using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;

namespace FamilyQuant;

/// <summary>Recovery per family against the withholding-ladder step: one line per family, labelled at its end.</summary>
public sealed class WithholdingRecoveryChart : CompositionDrawingBase
{
    public const int MaximumFamilies = 12;
    public IReadOnlyList<WithholdingRecoverySeries> Lines { get; }
    public int OmittedFamilies { get; }
    public string Subtitle { get; }

    public WithholdingRecoveryChart(IReadOnlyList<WithholdingRecoverySeries> series, string subtitle)
    {
        ArgumentNullException.ThrowIfNull(series);
        Lines = series.OrderByDescending(s => s.FullSignal).ThenBy(s => s.FamilyUserId).Take(MaximumFamilies).ToArray();
        OmittedFamilies = series.Count - Lines.Count;
        Subtitle = subtitle ?? string.Empty;
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        Heading(dc, "Recovery per family across the withholding ladder", Subtitle);
        if (Lines.Count == 0) { Label(dc, "No family has full-database family-unique signal.", 26, 104, ActualWidth - 52); return; }
        IReadOnlyList<WithholdingRecoveryPoint> steps = Lines[0].Points;
        double left = 86, right = ActualWidth - 250, top = 104, bottom = ActualHeight - 92;
        if (right <= left || bottom <= top) return;
        double X(int i) => steps.Count == 1 ? (left + right) / 2 : left + (right - left) * i / (steps.Count - 1);
        double Y(double fraction) => bottom - (bottom - top) * Math.Clamp(fraction, 0, 1);
        var grid = new Pen(palette.Grid, .5);
        for (int i = 0; i <= 4; i++)
        {
            double y = Y(i / 4.0);
            dc.DrawLine(grid, new Point(left, y), new Point(right, y));
            Label(dc, Number(25 * i) + "%", 26, y - 8, 50, 11, brush: palette.Muted);
        }
        for (int i = 0; i < steps.Count; i++)
        {
            dc.DrawLine(grid, new Point(X(i), top), new Point(X(i), bottom));
            Label(dc, steps[i].StepLabel, X(i) - 50, bottom + 10, 100, 12, true);
            Label(dc, steps[i].TaxonName, X(i) - 60, bottom + 28, 120, 11, brush: palette.Muted);
        }

        var ends = new List<(double Y, string Text, Brush Brush)>();
        for (int s = 0; s < Lines.Count; s++)
        {
            Brush brush = Series(s);
            var pen = new Pen(brush, 2.2);
            Point? previous = null;
            for (int i = 0; i < Lines[s].Points.Count; i++)
            {
                if (Lines[s].Points[i].Mean is not double mean) { previous = null; continue; }
                var point = new Point(X(i), Y(mean));
                if (previous is Point p) dc.DrawLine(pen, p, point);
                dc.DrawEllipse(brush, null, point, 3.5, 3.5);
                previous = point;
            }
            WithholdingRecoveryPoint? last = Lines[s].Points.LastOrDefault(p => p.Mean.HasValue);
            if (last?.Mean is double end) ends.Add((Y(end), Lines[s].Label + "  " + Number(100 * end) + "%", brush));
        }
        // Direct labels at the line ends, nudged apart so none overlaps and none leaves the plot.
        var sorted = ends.OrderBy(e => e.Y).ToList();
        var at = sorted.Select(e => e.Y).ToArray();
        for (int i = 1; i < at.Length; i++) at[i] = Math.Max(at[i], at[i - 1] + 15);
        if (at.Length > 0) at[^1] = Math.Min(at[^1], bottom);
        for (int i = at.Length - 2; i >= 0; i--) at[i] = Math.Min(at[i], at[i + 1] - 15);
        for (int i = 0; i < sorted.Count; i++)
            Label(dc, sorted[i].Text, right + 12, at[i] - 8, ActualWidth - right - 30, 11, brush: sorted[i].Brush);
        string note = "Points: mean of runs of the family's full-database family-unique signal credited to the same family.";
        if (OmittedFamilies > 0) note += " " + Number(OmittedFamilies) + " smaller families are in recovery.csv.";
        Label(dc, note, 26, ActualHeight - 46, ActualWidth - 52, 11, brush: palette.Muted);
    }

}

/// <summary>The leak matrix of one ladder step as a heat map: rows are full-database families, cells the mean
/// share of the row's full-database signal that went to each destination, printed in the cell.</summary>
public sealed class WithholdingLeakHeatMapChart : CompositionDrawingBase
{
    public const int MaximumFamilies = 20;
    public WithholdingLeakHeatMap Data { get; }
    public IReadOnlyList<WithholdingLeakHeatMapRow> Rows { get; }

    public WithholdingLeakHeatMapChart(WithholdingLeakHeatMap data)
    {
        Data = data ?? throw new ArgumentNullException(nameof(data));
        Rows = data.Rows.OrderByDescending(r => r.FullSignal).ThenBy(r => r.FamilyUserId).Take(MaximumFamilies).ToArray();
    }

    public static double RecommendedHeight(WithholdingLeakHeatMap data) =>
        Math.Max(540, 200 + Math.Min(MaximumFamilies, data.Rows.Count) * 30);

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        Heading(dc, "Where each family's signal went: " + Data.StepLabel + (Data.TaxonName.Length > 0 ? " " + Data.TaxonName : "") + " withheld",
            "Rows: full-database families. Cells: mean share of the row family's full-database ion current (measured envelope).");
        if (Rows.Count == 0) { Label(dc, "No family has full-database family-unique signal.", 26, 104, ActualWidth - 52); return; }
        double left = Math.Min(300, ActualWidth * .32), top = 116, width = (ActualWidth - left - 26) / Data.Columns.Count;
        double height = Math.Min(30, (ActualHeight - top - 70) / Rows.Count);
        for (int c = 0; c < Data.Columns.Count; c++)
            Label(dc, Data.Columns[c], left + c * width + 6, top - 24, width - 8, 12, true);
        Color tone = ChartPalette.ColorOf(palette.Identified);
        for (int r = 0; r < Rows.Count; r++)
        {
            double y = top + r * height;
            Label(dc, Rows[r].Label, 26, y + height / 2 - 9, left - 36, 12);
            for (int c = 0; c < Data.Columns.Count; c++)
            {
                var cell = new Rect(left + c * width + 1, y + 1, width - 2, height - 2);
                double? mean = Rows[r].Means[c];
                if (mean is double m)
                {
                    var fill = new SolidColorBrush(Color.FromArgb((byte)Math.Round(255 * Math.Clamp(m, 0, 1)), tone.R, tone.G, tone.B));
                    fill.Freeze();
                    dc.DrawRectangle(palette.Panel, null, cell);
                    dc.DrawRectangle(fill, null, cell);
                    Brush ink = m > .55 ? palette.Backdrop : palette.Ink;
                    Label(dc, Number(100 * m, "0.0") + "%", cell.Left + cell.Width / 2 - 24, cell.Top + cell.Height / 2 - 8, 60, 11, m > .55, ink);
                }
                else Label(dc, "n/a", cell.Left + cell.Width / 2 - 10, cell.Top + cell.Height / 2 - 8, 40, 11, brush: palette.Muted);
            }
        }
        string note = "Each row adds up to 100% of the family's full-database signal; other families are pooled per run before the mean.";
        if (Data.Rows.Count > Rows.Count) note += " " + Number(Data.Rows.Count - Rows.Count) + " smaller families are in leak_matrix.csv.";
        Label(dc, note, 26, ActualHeight - 36, ActualWidth - 52, 11, brush: palette.Muted);
    }
}

/// <summary>The seam between the ladder's figure data and the drawing: data in, files out. It draws with the
/// program's chart palette and PNG exporter; the shared publication colours and writer replace it here.</summary>
public static class WithholdingLadderFigures
{
    public static IReadOnlyList<string> Write(WithholdingLadderResult result, string folder)
    {
        ArgumentNullException.ThrowIfNull(result);
        Directory.CreateDirectory(folder);
        var written = new List<string>();
        string sample = result.Plan.SampleName.Length > 0 ? result.Plan.SampleName : "taxon " + result.Plan.SampleTaxonId.ToString(System.Globalization.CultureInfo.InvariantCulture);
        written.Add(ChartImageExporter.Save(new WithholdingRecoveryChart(WithholdingLadder.RecoverySeries(result),
            "Sample: " + sample + ". Taxa withheld from attribution only; peptide features and families unchanged."),
            Path.Combine(folder, "recovery_by_step.png")));
        WithholdingStep? genus = result.Plan.Steps.FirstOrDefault(s => s.Rank == "genus");
        if (genus != null)
        {
            WithholdingLeakHeatMap map = WithholdingLadder.LeakHeatMap(result, genus.Index);
            written.Add(ChartImageExporter.Save(new WithholdingLeakHeatMapChart(map), Path.Combine(folder, "leak_matrix_genus.png"),
                layoutHeight: WithholdingLeakHeatMapChart.RecommendedHeight(map)));
        }
        return written;
    }
}
