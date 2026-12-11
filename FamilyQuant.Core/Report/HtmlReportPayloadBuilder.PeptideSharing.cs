using System;
using System.IO;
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
                ProvenanceNotes(frame));
        }

        private string[] ProvenanceNotes(Frame frame)
        {
            if (frame.Table.Rows.Count == 0) return Array.Empty<string>();
            if (Workbook("export:" + PeptideSharingReport.ProvenanceFile) is not { } provenance)
                throw new InvalidDataException("Peptide-sharing provenance export is missing.");
            int fieldColumn = Column(provenance, "field");
            int valueColumn = Column(provenance, "value");
            if (fieldColumn < 0 || valueColumn < 0)
                throw new InvalidDataException("Peptide-sharing provenance export is missing its field and value columns.");
            return new[] { "definition", "homology_source", "attribution_source" }.Select(name =>
            {
                int row = -1;
                for (int i = 0; i < provenance.Table.Rows.Count; i++)
                    if (provenance.Table.Rows[i][fieldColumn] == name) { row = i; break; }
                if (row < 0) throw new InvalidDataException("Peptide-sharing provenance export is missing " + name + ".");
                return Cell(provenance, row, valueColumn);
            }).ToArray();
        }
    }
}
