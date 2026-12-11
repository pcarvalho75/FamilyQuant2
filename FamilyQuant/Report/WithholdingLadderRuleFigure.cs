using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace FamilyQuant.Report;

public static partial class WithholdingLadderFigures
{
    /// <summary>The same family units and scales before/after. At 85 mm the panels stack; at
    /// 175 mm they sit side by side. Unavailable fractions remain unavailable.</summary>
    public static PublicationFigure RuleComparison(WithholdingLadderResult before, WithholdingLadderResult after,
        WithholdingFigureUnits units, int step, PublicationSize size)
    {
        bool narrow = size == PublicationSize.SingleColumn;
        double font = narrow ? 6 : 7, width = narrow ? 85 * 72 / 25.4 : 175 * 72 / 25.4;
        var rows = units.Units.Select(u => (u.Key, Label: u.Abbreviation, u.Colour, u.Members, Pooled: false)).ToList();
        if (units.Others.Count > 0) rows.Add(("others", "other families (n = " + units.Others.Count.ToString(CultureInfo.InvariantCulture) + "), pooled",
            FamilyColours.Neutral("others"), units.Others, true));
        if (rows.Count == 0) throw new InvalidOperationException("No family units are available for the rule-comparison figure.");
        double labelWidth = rows.Max(r => r.Label.Length) * font * .57 + 8;
        double gap = narrow ? 0 : 14, panelWidth = narrow ? width - 8 : (width - labelWidth - gap - 8) / 2;
        double cell = narrow ? (panelWidth - labelWidth) / 5 : panelWidth / 5;
        double rowHeight = narrow ? 12 : 14, panelHeight = 41 + rows.Count * rowHeight;
        double height = 22 + (narrow ? 2 * panelHeight + 18 : panelHeight) + 26;
        var figure = new PublicationFigure(size, height * 25.4 / 72, "Homology leak maps: before and after");
        figure.RegisterStudy("comparison_context", new { BeforeRule = before.RuleKey, AfterRule = after.RuleKey, Units = units, Step = step });
        var sourceRows = new List<object>();
        foreach (var unit in units.Units) _ = figure.FamilyLabel(unit.FullName, unit.Abbreviation, labelWidth, font, tight: true);
        figure.Text(4, 11, "D", 9, bold: true);
        figure.Text(14, 11, "Homology rules: before | after", narrow ? 8 : 9, bold: true);
        var selected = before.Plan.Steps.Single(s => s.Index == step);
        figure.Text(4, 22, selected.Label + " withheld; mean per-run shares (%)", font, fill: FamilyColours.PublicationMuted);
        string[] columns = { "Same", "Other", "Shared", "Unattr.", "Contam." };
        foreach (var (result, index, title) in new[] { (before, 0, WithholdingLadder.RuleFigureTitle(before, "Before")),
            (after, 1, WithholdingLadder.RuleFigureTitle(after, "After")) })
        {
            double top = 28 + (narrow ? index * (panelHeight + 16) : 0);
            double left = narrow ? 4 + labelWidth : 4 + labelWidth + index * (panelWidth + gap);
            string[] titleLines = title.Split(", ", 2);
            figure.Text(left + 2.5 * cell, top + 4, titleLines[0], font, "middle", bold: true);
            if (titleLines.Length > 1) figure.Text(left + 2.5 * cell, top + 14, titleLines[1], font, "middle", bold: true);
            for (int c = 0; c < columns.Length; c++) figure.Text(left + cell * (c + .5), top + 28, columns[c], font, "middle");
            for (int r = 0; r < rows.Count; r++)
            {
                var row = rows[r]; double y = top + 34 + r * rowHeight;
                if (narrow || index == 0) figure.Text(left - 5, y + .72 * rowHeight, row.Label, font, "end",
                    row.Pooled ? FamilyColours.PublicationMuted : FamilyColours.TextVariant(row.Colour));
                var values = WithholdingLadder.UnitLeak(result, step, row.Members, row.Pooled);
                int sourceRow = sourceRows.Count;
                sourceRows.Add(new { Rule = result.RuleKey, Step = step, Family = row.Key, Cells = values });
                for (int c = 0; c < columns.Length; c++)
                {
                    double? value = values[c].Mean;
                    using var source = figure.Source(new(index == 0 ? "before" : "after", row.Label,
                        selected.Label + " / " + columns[c], 100 * value, "%", "rule_grid",
                        "[" + sourceRow + "].Cells[" + c + "].Mean * 100", N: values[c].RunCount, Cell: index + "/" + r + "/" + c));
                    // Panel B's scales and numbers: other-family leak on the warm accent, full at 25%; every other
                    // column on the neutral scale, 0 to 100%; whole percents with "< 1" only above 0 and below 0.5%.
                    bool leak = c == 1;
                    double strength = value is not double v ? 0 : leak ? (v > 0 ? .18 + .82 * Math.Min(1, v / .25) : 0) : Math.Clamp(v, 0, 1);
                    string fill = value is null ? FamilyColours.PublicationRowBand : Mix(leak ? WarmAccent : NeutralEnd, strength);
                    double x = left + c * cell;
                    figure.Path("M " + N(x) + " " + N(y) + " h " + N(cell) + " v " + N(rowHeight) + " h " + N(-cell) + " Z",
                        fill, FamilyColours.PublicationPaper, .6);
                    string text = value is null ? "n/a" : WithholdingLadder.CellPercent(value);
                    figure.Text(x + cell / 2, y + .72 * rowHeight, text, font, "middle", HeatNumberColour(fill));
                    figure.TagLast(row.Key, row.Label, value?.ToString("R", CultureInfo.InvariantCulture) ?? "unavailable", result.RuleKey);
                }
            }
        }
        figure.RegisterStudy("rule_grid", sourceRows);
        double footer = height - 15;
        figure.Text(4, footer, "Each rule uses its full-database family-unique base; n/a = no base.", font, fill: FamilyColours.PublicationMuted);
        figure.Text(4, footer + font + 3, "Other-family leak: warm, full at 25%; other cells: neutral, 0 to 100%.", font, fill: FamilyColours.PublicationMuted);
        figure.Caption = WithholdingLadder.RuleComparisonCaption(before, after, step);
        return figure;
    }
}
