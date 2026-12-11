using FamilyQuant.Panels.Import;
using FamilyQuant.Report;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace FamilyQuant.Panels;

/// <summary>ENL: approved display labels written into the list rows' other-language text (the family's Names entry under the
/// header mapped as other-name), with that text selected for reports and Results (D125). Display text only: keys, decisions,
/// merges, domains, UniProt families, links, the verbatim TextFields and every protein are unchanged, so the evidence facts
/// stay current and no grouping moves.</summary>
public static class PanelDisplayLabels
{
    public const string RowColumn = "row_code";
    public const string LabelColumn = "english_label";

    public sealed record Label(string Row, string Text);
    public sealed record Change(string Row, string Header, string OtherBefore, string OtherAfter, string DisplayBefore, string DisplayAfter);
    public sealed record Result(IReadOnlyList<Change> Rows, IReadOnlyList<string> Unlabelled, ReportFamilyNameChoice ChoiceBefore, bool Changed);

    /// <summary>Reads row_code and english_label; other columns are ignored. Refuses a missing column, an empty code or label,
    /// and a code or label listed twice.</summary>
    public static IReadOnlyList<Label> Read(string csv)
    {
        var table = ReportCsvTable.Parse(csv.TrimStart('﻿'));
        if (table.Count == 0) throw new InvalidDataException("The label table is empty.");
        int row = table[0].IndexOf(RowColumn), label = table[0].IndexOf(LabelColumn);
        if (row < 0 || label < 0) throw new InvalidDataException("The label table needs the columns " + RowColumn + " and " + LabelColumn + ".");
        var labels = new List<Label>();
        foreach (var cells in table.Skip(1).Where(cells => cells.Any(cell => cell.Length > 0)))
        {
            if (cells.Count != table[0].Count) throw new InvalidDataException("The label table has an inconsistent row width.");
            string code = cells[row].Trim(), text = cells[label].Trim();
            if (code.Length == 0 || text.Length == 0) throw new InvalidDataException("Every label row needs a row code and a label.");
            labels.Add(new(code, text));
        }
        if (labels.Count == 0) throw new InvalidDataException("The label table lists no rows.");
        if (labels.GroupBy(l => l.Row, StringComparer.Ordinal).FirstOrDefault(g => g.Count() > 1) is { } twice)
            throw new InvalidDataException("Row " + twice.Key + " is listed twice.");
        if (labels.GroupBy(l => l.Text, StringComparer.OrdinalIgnoreCase).FirstOrDefault(g => g.Count() > 1) is { } same)
            throw new InvalidDataException("The label '" + same.Key + "' is given to more than one row.");
        return labels;
    }

    /// <summary>Sets each listed row's other-language text and selects it for reports. Rows not listed keep their text.</summary>
    public static Result Apply(FamilyClusterFile file, IReadOnlyList<Label> labels)
    {
        var panel = file.FamilyPanel ?? throw new InvalidOperationException("The project has no family list.");
        string header = panel.Import?.ColumnHeaders.GetValueOrDefault(PanelImportFields.OtherName) ?? "";
        if (header.Length == 0) throw new InvalidOperationException("The family list maps no other-language column, so there is no text to hold the labels.");
        var families = panel.Families.ToDictionary(f => f.Key, StringComparer.Ordinal);
        if (labels.FirstOrDefault(l => !families.ContainsKey(l.Row)) is { } unknown)
            throw new InvalidDataException("Row " + unknown.Row + " is not in the family list.");
        string rules = PanelDerivedDataCurrentness.Fingerprint(panel);
        var choice = file.ReportFamilyNames;
        var changes = new List<Change>();
        foreach (var label in labels)
        {
            var family = families[label.Row];
            string before = PanelImportFields.OtherNameText(panel, family), display = ReportFamilyNames.DisplayName(panel, family, choice);
            var entry = family.Names.FirstOrDefault(n => n.Name == header);
            if (entry == null) family.Names.Add(new FamilyPanelText { Name = header, Text = label.Text });
            else entry.Text = label.Text;
            changes.Add(new(label.Row, header, before, label.Text, display, ReportFamilyNames.DisplayName(panel, family, ReportFamilyNameChoice.OtherLanguageName)));
        }
        file.ReportFamilyNames = ReportFamilyNameChoice.OtherLanguageName;
        if (PanelDerivedDataCurrentness.Fingerprint(panel) != rules) throw new InvalidOperationException("A label changed the family list's rules.");
        var listed = labels.Select(l => l.Row).ToHashSet(StringComparer.Ordinal);
        return new(changes, panel.Families.Select(f => f.Key).Where(key => !listed.Contains(key)).ToArray(), choice,
            choice != ReportFamilyNameChoice.OtherLanguageName || changes.Any(c => c.OtherBefore != c.OtherAfter));
    }

    public static string Csv(Result result)
    {
        var text = new StringBuilder("row,header,other_language_before,other_language_after,display_before,display_after\r\n");
        foreach (var c in result.Rows)
            text.Append(string.Join(",", new[] { c.Row, c.Header, c.OtherBefore, c.OtherAfter, c.DisplayBefore, c.DisplayAfter }.Select(CsvFormatting.Guarded))).Append("\r\n");
        return text.ToString();
    }
}
