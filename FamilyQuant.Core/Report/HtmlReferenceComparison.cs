using System;
using System.Collections.Generic;
using System.Globalization;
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
            .Where(f => (f.Table.Id.StartsWith(ReportReferenceComparison.Prefix, StringComparison.Ordinal) || f.Table.Id.StartsWith(ReportReferenceComparison.VariantsPrefix, StringComparison.Ordinal)) && !excluded.Contains(f.Table.Id))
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
                    || !workbookFrames.TryGetValue(drawing.Id, out var frame)) continue;
                var root = XElement.Parse(drawing.Scene.BuildSvg());
                foreach (var mark in root.Elements().Where(e => e.Attribute("data-family") is { Value.Length: > 0 }))
                {
                    string key = mark.Attribute("data-family")!.Value, profile = mark.Attribute("data-profile")!.Value;
                    int row = frame.Table.Rows.ToList().FindIndex(r => r[0] == profile && r[3] == key);
                    if (row < 0) throw new InvalidOperationException("A native comparison mark lacks its exact workbook row.");
                    string percent = Cell(frame, row, 5, "%");
                    mark.SetAttributeValue("data-field", percent);
                    mark.SetAttributeValue("data-name-field", Cell(frame, row, 4));
                }
                foreach (var mark in root.Elements().Where(e => e.Attribute("data-label")?.Value == "pairwise-metrics"))
                {
                    string owner = ReportReferenceComparison.Prefix + mark.Attribute("data-profile")!.Value;
                    var metricFrame = frames[owner];
                    foreach (var metric in new (string Label, string Attr)[] { ("Profile overlap (%)", "data-overlap-field"), ("Spearman rho", "data-rho-field"), ("n", "data-n-field") })
                    {
                        int row = metricFrame.Table.Rows.ToList().FindIndex(r => r[0] == "Metric" && r[1] == metric.Label);
                        mark.SetAttributeValue(metric.Attr, Cell(metricFrame, row, 2));
                    }
                }
                result.Add(new(drawing.Id, root.ToString(), drawing.Comparisons.Select(c => ReportReferenceComparison.Prefix + c.Reference.Id).ToArray()));
            }
            return result;
        }
    }
}
