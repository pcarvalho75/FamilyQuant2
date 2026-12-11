using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml.Linq;

namespace FamilyQuant.Report;

public sealed record HtmlReferenceTable(string Id, string Name, IReadOnlyList<string> Columns, IReadOnlyList<IReadOnlyList<string>> Rows);
public sealed record HtmlReferenceDrawing(string Id, string Svg, IReadOnlyList<string> TableIds);

public static partial class HtmlReportPayloadBuilder
{
    private sealed partial class Builder
    {
        private IReadOnlyList<HtmlReferenceTable> ReferenceComparisons() => frames.Values
            .Where(f => (f.Table.Id.StartsWith(ReportReferenceComparison.Prefix, StringComparison.Ordinal)
                || f.Table.Id.StartsWith(ReportReferenceComparison.VariantsPrefix, StringComparison.Ordinal)
                || f.Table.Id.StartsWith(ReferenceComparisonFigure.ThreeProfilePrefix, StringComparison.Ordinal)) && !excluded.Contains(f.Table.Id))
            .Select(frame => new HtmlReferenceTable(frame.Table.Id, frame.Table.Title, frame.Table.Columns,
                frame.Table.Rows.Select((row, i) => (IReadOnlyList<string>)row.Select((_, j) => Cell(frame, i, j,
                    row[0] is "Compared" or "Native" && j is 2 or 3 ? "%" : row[0] is "Compared" or "Native" && j == 4 ? "pp" : "")).ToArray()).ToArray())).ToArray();

        private IReadOnlyList<HtmlReferenceDrawing> ReferenceDrawings()
        {
            var result = new List<HtmlReferenceDrawing>();
            foreach (var drawing in context.ReferenceDrawings)
            {
                if (excluded.Contains(drawing.Id) || excluded.Contains("figure:" + drawing.Id)
                    || drawing.Comparisons.Any(c => !HasBlock(ReportReferenceComparison.Prefix + c.Reference.Id))
                    || !workbookFrames.TryGetValue(drawing.Id, out var frame)
                    || !frames.TryGetValue(drawing.ThreeProfileTable.Id, out var three)) continue;
                var root = XElement.Parse(drawing.Scene.BuildSvg());
                foreach (var mark in root.Elements().Where(e => e.Attribute("data-family") is { Value.Length: > 0 }))
                {
                    string key = mark.Attribute("data-family")!.Value, profile = mark.Attribute("data-profile")!.Value;
                    int row = frame.Table.Rows.ToList().FindIndex(r => r[0] == profile && r[3] == key);
                    if (row < 0) throw new InvalidOperationException("A native comparison mark lacks its exact workbook row.");
                    string percent = Cell(frame, row, 5, "%");
                    mark.SetAttributeValue("data-field", percent);
                    mark.SetAttributeValue("data-name-field", Cell(frame, row, 4));
                    int profileIndex = int.Parse(profile, CultureInfo.InvariantCulture);
                    string view = profileIndex < drawing.Profiles.Count ? "Default"
                        : drawing.Variants[profileIndex - drawing.Profiles.Count].Reference.Name;
                    int threeRow = three.Table.Rows.ToList().FindIndex(r => r[0] == view && r[2] == key
                        && r[1] == (profileIndex < drawing.Profiles.Count ? drawing.Profiles[profileIndex].Name
                            : drawing.Variants[profileIndex - drawing.Profiles.Count].Reference.Name));
                    if (threeRow < 0 || three.Table.Rows[threeRow][4].Length == 0)
                        throw new InvalidDataException("A plotted value lacks its named three-profile comparison row.");
                    mark.SetAttributeValue("data-three-profile-field", Cell(three, threeRow, 4, "%"));
                    mark.SetAttributeValue("data-display-field", Cell(three, threeRow, 5, "%"));
                    if (mark.Attribute("data-plot-role")?.Value == "whisker")
                    {
                        mark.SetAttributeValue("data-low-field", Cell(frame, row, 12, "%"));
                        mark.SetAttributeValue("data-raw-low-field", Cell(frame, row, 7, "%"));
                        mark.SetAttributeValue("data-high-field", Cell(frame, row, 8, "%"));
                        mark.SetAttributeValue("data-sd-field", Cell(frame, row, 9, "pp"));
                        mark.SetAttributeValue("data-runs-field", Cell(frame, row, 10));
                    }
                }
                foreach (var mark in root.Elements().Where(e => e.Attribute("data-axis-value") != null))
                {
                    string value = mark.Attribute("data-axis-value")!.Value;
                    int row = frame.Table.Rows.ToList().FindIndex(r => r[0] == "axis" && r[5] == value);
                    mark.SetAttributeValue("data-field", Cell(frame, row, 5, "%"));
                }
                foreach (var mark in root.Elements().Where(e => e.Attribute("data-label")?.Value is "centre-overlap" or "centre-rho"))
                {
                    string owner = ReportReferenceComparison.Prefix + mark.Attribute("data-profile")!.Value;
                    var metricFrame = frames[owner];
                    foreach (var metric in new (string Label, string Attr)[] { ("Profile overlap (%)", "data-overlap-field"), ("Spearman rho", "data-rho-field"), ("n", "data-n-field") })
                    {
                        int row = metricFrame.Table.Rows.ToList().FindIndex(r => r[0] == "Metric" && r[1] == metric.Label);
                        string cell = metricFrame.Table.Rows[row][2];
                        if (double.TryParse(cell, NumberStyles.Float, CultureInfo.InvariantCulture, out double value))
                        {
                            string format = metric.Label == "Profile overlap (%)" ? "F0" : metric.Label == "Spearman rho" ? "F2" : "F0";
                            mark.SetAttributeValue(metric.Attr, Add(value.ToString(format, CultureInfo.InvariantCulture),
                                metricFrame.Reference(row, 2) with { Format = format }, metric.Label == "Profile overlap (%)" ? "%" : "", value));
                        }
                        else mark.SetAttributeValue(metric.Attr, Cell(metricFrame, row, 2));
                    }
                }
                foreach (var mark in root.Elements().Where(e => e.Attribute("data-label")?.Value == "centre-runs"))
                {
                    int row = frame.Table.Rows.ToList().FindIndex(r => r[0] == "0" && r[10] == mark.Attribute("data-value")?.Value);
                    if (row >= 0) mark.SetAttributeValue("data-runs-field", Cell(frame, row, 10));
                }
                result.Add(new(drawing.Id, root.ToString(), drawing.Comparisons.Select(c => ReportReferenceComparison.Prefix + c.Reference.Id).ToArray()));
            }
            return result;
        }
    }
}
