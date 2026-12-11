using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace FamilyQuant.Report;

/// <summary>PU1 drawing only. All values come from the stored study, colours from RC1a's
/// project palette, and every format from RC1a's single publication scene writer.</summary>
public static class PeptideSharingPublication
{
    private sealed record Row(string Name, double Protein, double Family, string Colour, bool Residual = false);

    public static PublicationFigure Build(PeptideSharingResult study, FamilyClusterFile project, PublicationSize size)
    {
        project.FamilyColours ??= new();
        project.FamilyColours.Ensure(study.ColourRanking);
        var data = PeptideSharingFigureData.FromStudy(study, PeptideSharingReport.Labels(study, project));
        var rows = data.Families.Where(f => f.FamilyUniquePercent > 0).Select(f => new Row(f.Name + " (F" + f.FamilyUserId.ToString(CultureInfo.InvariantCulture) + ")",
            f.ProteinUniquePercent ?? 0, f.FamilyUniquePercent!.Value, project.FamilyColours.Get(study.ColourKeys[f.FamilyUserId]))).ToList();
        foreach (var residual in new[] { ("Shared between families", data.SharedPercent, "shared between families"),
            ("Unattributed", data.UnattributedPercent, "unattributed"), ("Contaminants", data.ContaminantPercent, "contaminants") })
            rows.Add(new(residual.Item1, 0, residual.Item2 ?? 0, FamilyColours.Neutral(residual.Item3), true));
        bool wide = size == PublicationSize.DoubleColumn;
        int columns = wide ? rows.Count > 36 ? 3 : rows.Count > 16 ? 2 : 1 : 1;
        int perColumn = Math.Max(1, (int)Math.Ceiling((double)rows.Count / columns));
        const double margin = 12, gap = 16, top = 113, footer = 40;
        double widthPoints = (wide ? 175 : 85) * 72 / 25.4;
        double usable = widthPoints - 2 * margin, columnWidth = (usable - gap * (columns - 1)) / columns;
        var labels = rows.Select(r => Wrap(r.Name, Math.Max(12, (int)(columnWidth / 3.8))).ToArray()).ToArray();
        var heights = labels.Select(lines => lines.Length * 8d + 27).ToArray();
        double chartHeight = Enumerable.Range(0, columns).Max(col => heights.Skip(col * perColumn).Take(perColumn).Sum());
        var figure = new PublicationFigure(size, (top + chartHeight + footer) * 25.4 / 72, PeptideSharingReport.Title);
        double plotWidth = columnWidth - 46;
        double maximum = Math.Max(5, Math.Ceiling(rows.Select(r => r.Family).DefaultIfEmpty(0).Max() / 5) * 5);
        string Number(double? value) => value.HasValue ? value.Value.ToString("G4", CultureInfo.InvariantCulture) + "%" : "unavailable";
        void Rect(double x, double y, double width, double height, string fill, string stroke = "none", double line = .7)
        {
            if (width <= 0) return;
            figure.Path("M " + N(x) + " " + N(y) + " h " + N(width) + " v " + N(height) + " h " + N(-width) + " Z", fill, stroke, line);
        }
        figure.Text(margin, 19, "Protein-unique against family-unique signal", wide ? 12 : 8.5, bold: true);
        figure.Text(margin, 33, "PSM only | measured identified peptide-envelope ion current", wide ? 8.5 : 7);
        double summaryY = 49;
        figure.Text(margin, summaryY, "Overall kept", 8, bold: true);
        figure.Text(margin, summaryY + 13, "Protein-unique  " + Number(data.ProteinUniquePercent), 8);
        figure.Text(wide ? figure.Width / 2 : margin, wide ? summaryY + 13 : summaryY + 26,
            "Family-unique  " + Number(data.FamilyUniquePercent), 8);
        Rect(margin, 85, 15, 5, "#333333"); figure.Text(margin + 21, 90, "Protein-unique", 7);
        Rect(wide ? 139 : 120, 85, 15, 5, "white", "#333333"); figure.Text(wide ? 160 : 141, 90, "Family-unique", 7);
        figure.Text(margin, 103, "Solid and outlined bars retain the same family colour.", 7, fill: "#555555");
        for (int col = 0; col < columns; col++)
        {
            double x = margin + col * (columnWidth + gap);
            for (int tick = 0; tick <= 2; tick++)
            {
                double value = maximum * tick / 2, position = x + value / maximum * plotWidth;
                figure.Line(position, top + 13, position, top + chartHeight - 4, "#EEEEEE", .5);
            }
            double y = top;
            for (int i = 0; i < perColumn; i++)
            {
                int index = col * perColumn + i;
                if (index >= rows.Count) break;
                Row row = rows[index];
                var lines = labels[index];
                for (int line = 0; line < lines.Length; line++) figure.Text(x, y + line * 8, lines[line], 7.3, bold: row.Residual);
                double barY = y + lines.Length * 8 + 4;
                if (row.Residual)
                {
                    Rect(x, barY, row.Family / maximum * plotWidth, 7, row.Colour);
                    figure.Text(x + plotWidth + 5, barY + 6, Number(row.Family), 7);
                }
                else
                {
                    Rect(x, barY, row.Protein / maximum * plotWidth, 5, row.Colour);
                    Rect(x, barY + 8, row.Family / maximum * plotWidth, 5, "white", row.Colour, .9);
                    figure.Text(x + plotWidth + 5, barY + 5, Number(row.Protein), 7);
                    figure.Text(x + plotWidth + 5, barY + 13, Number(row.Family), 7);
                }
                y += heights[index];
            }
            double axisY = top + chartHeight;
            figure.Line(x, axisY, x + plotWidth, axisY, "#777777", .5);
            for (int tick = 0; tick <= 2; tick++) figure.Text(x + plotWidth * tick / 2, axisY + 11,
                (maximum * tick / 2).ToString("G3", CultureInfo.InvariantCulture), 7, tick == 0 ? "start" : tick == 2 ? "end" : "middle");
        }
        var notes = Wrap("Mean of runs (% of the PSM-only base). Families ordered down each column by family-unique share. Zero-signal families omitted; exact values in the native table.", (int)(usable / 3.6)).ToArray();
        for (int i = 0; i < notes.Length; i++) figure.Text(margin, figure.Height - 22 + i * 9, notes[i], 7);
        return figure;
    }

    private static string N(double value) => value.ToString("R", CultureInfo.InvariantCulture);
    private static IEnumerable<string> Wrap(string text, int length)
    {
        string remaining = text;
        while (remaining.Length > length)
        {
            int cut = remaining.LastIndexOf(' ', length);
            if (cut < length / 2) cut = length;
            yield return remaining[..cut].Trim(); remaining = remaining[cut..].Trim();
        }
        if (remaining.Length > 0) yield return remaining;
    }

    public static IReadOnlyList<PublicationFigureFiles> Write(PeptideSharingResult study, FamilyClusterFile project, string directory)
    {
        if (study.Series.Single(s => s.Basis == "PSM only" && s.Metric == "Family-unique" && !s.FamilyUserId.HasValue).Mean == null)
            return Array.Empty<PublicationFigureFiles>();
        // RC1a refuses overwrite; each report bundle owns a fresh figures directory.
        Directory.CreateDirectory(directory);
        return new[] { PublicationSize.SingleColumn, PublicationSize.DoubleColumn }.Select(size => PublicationFigureWriter.Write(
            Build(study, project, size), Path.Combine(directory, size == PublicationSize.SingleColumn ? "peptide_sharing_85mm" : "peptide_sharing_175mm"))).ToArray();
    }
}
