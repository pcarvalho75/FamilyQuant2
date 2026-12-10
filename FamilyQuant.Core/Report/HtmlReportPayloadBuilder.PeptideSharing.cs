using System;
using System.Linq;

namespace FamilyQuant.Report;

public sealed record HtmlPeptideSharingTable(string[] Columns, string[][] Rows, string[] Notes);

public static partial class HtmlReportPayloadBuilder
{
    private sealed partial class Builder
    {
        private HtmlPeptideSharingTable? PeptideSharing()
        {
            if (!HasBlock(PeptideSharingReport.Id) || Workbook("export:" + PeptideSharingReport.CsvFile) is not { } frame) return null;
            string[] columns = { "basis", "scope", "rule", "statistic", "run", "numerator", "base", "value", "unit", "sample_sd", "available_runs" };
            return new(columns.Select(c => c.Replace('_', ' ')).ToArray(),
                Enumerable.Range(0, frame.Table.Rows.Count).Select(row => columns.Select(column => Cell(frame, row, Column(frame, column))).ToArray()).ToArray(),
                frame.Table.Rows.Count == 0 ? Array.Empty<string>() : new[] { "definition", "homology_source", "attribution_source" }
                    .Select(column => Cell(frame, 0, Column(frame, column))).ToArray());
        }
    }
}
