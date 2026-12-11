using FamilyQuant.Report;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace FamilyQuant.Evidence;

public static partial class CurationLeaveOneOut
{
    public sealed record ExportTable(string FileName, string SheetName, ReportTable Table)
    {
        public string Csv()
        {
            var text = new StringBuilder();
            text.Append(string.Join(",", Table.Columns.Select(CsvFormatting.Guarded))).Append("\r\n");
            foreach (var row in Table.Rows) text.Append(string.Join(",", row.Select(CsvFormatting.Guarded))).Append("\r\n");
            return text.ToString();
        }
    }

    public static IReadOnlyList<ExportTable> Tables(CurationLeaveOneOutResult result)
    {
        string N(int value) => value.ToString(CultureInfo.InvariantCulture);
        string R(double? value) => value?.ToString("R", CultureInfo.InvariantCulture) ?? "";
        string B(bool value) => value ? "true" : "false";
        ExportTable Table(string file, string name, string[] columns, IEnumerable<IReadOnlyList<string>> rows) =>
            new(file, name, new ReportTable(file, name, columns, rows.ToArray(), result.Method));
        var proteins = Table("leave_one_out.csv", "Leave one out", new[]
        {
            "protein", "accession", "family_user_id", "true_class", "predicted_class", "outcome", "nearest_reviewed_accession",
            "identity_percent", "reason", "expected_reason", "shared_domain", "shared_pfam", "attributable_signal",
            "family_unique_signal", "share_of_family_unique_signal", "signal_status",
        }, result.Rows.Select(r => (IReadOnlyList<string>)new[]
        {
            r.Protein, r.Accession, N(r.FamilyUserId), r.TrueClass, r.PredictedClass, r.Outcome.ToString(), r.NeighbourAccession,
            R(r.IdentityPercent), r.Reason, r.ExpectedReason, B(r.SharedDomain), string.Join(";", r.SharedPfam), R(r.AttributableSignal),
            R(r.FamilyUniqueSignal), R(r.ShareOfFamilyUniqueSignal), r.SignalStatus,
        }));
        var summary = Table("leave_one_out_summary.csv", "Summary", new[]
        {
            "true_class", "total", "right", "wrong", "abstained", "abstained_no_neighbour", "abstained_refused_neighbour", "unscorable", "shared_domain_wrong", "no_attributable_signal",
            "scorable_signal", "unscorable_signal", "signal_weighted_right_fraction", "signal_weighted_wrong_fraction",
            "signal_weighted_abstained_fraction", "annotated_identity_percent", "unannotated_identity_percent",
            "minimum_query_residues_aligned_percent", "scope_terms", "signal_status", "scorable",
        }, new[] { result.Counts }.Concat(result.PerClass).Select(c => (IReadOnlyList<string>)new[]
        {
            c.TrueClass, N(c.Total), N(c.Right), N(c.Wrong), N(c.Abstained), N(c.NoNeighbour), N(c.RefusedNeighbour), N(c.Unscorable), N(c.SharedDomainWrong),
            c.NoAttributableSignal is int count ? N(count) : "", R(c.ScorableSignal), R(c.UnscorableSignal), R(c.WeightedRightFraction),
            R(c.WeightedWrongFraction), R(c.WeightedAbstainedFraction), R(result.Options.AnnotatedIdentityPercent),
            R(result.Options.UnannotatedIdentityPercent), N(result.Options.MinQueryAlignedPercent), string.Join(";", result.Options.ScopeTerms), result.SignalStatus, N(c.Scorable),
        }));
        string[] predictions = result.Confusion.Select(c => c.PredictedClass).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
        var confusion = Table("leave_one_out_confusion.csv", "Wrong confusion", new[] { "true_class" }.Concat(predictions).ToArray(),
            result.Confusion.Select(c => c.TrueClass).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)
                .Select(truth => (IReadOnlyList<string>)new[] { truth }.Concat(predictions.Select(prediction =>
                    N(result.Confusion.Where(c => c.TrueClass == truth && c.PredictedClass == prediction).Sum(c => c.Count)))).ToArray()));
        var method = Table("leave_one_out_method.csv", "Method", new[] { "item", "value" }, new IReadOnlyList<string>[]
        {
            new[] { "Method", result.Method }, new[] { "Search method", result.SearchMethod },
            new[] { "Signal status", result.SignalStatus },
            new[] { "Quantitation identity fraction (separate from protein grouping identity percent)", R(result.QuantitationIdentityFraction) },
            new[] { "Total family-unique signal, all proteins", R(result.TotalFamilyUniqueSignal) },
            new[] { "Total protein-attributable signal, all proteins", R(result.TotalProteinAttributableSignal) },
            new[] { "Known-answer signal denominator", R(result.Counts.ScorableSignal) },
            new[] { "Confusion table", "Wrong answers only. Shared-domain wrong answers remain wrong and are included." },
            new[] { "Blank numeric cell", "Unavailable; not zero." },
        });
        return new[] { proteins, summary, confusion, method };
    }

    public static byte[] Workbook(CurationLeaveOneOutResult result)
    {
        var section = new ReportSection("curation-loo", "Curation leave-one-out", Array.Empty<ReportBlock>());
        var document = new ReportDocument { Title = "Curation leave-one-out", Sections = new[] { section } };
        var sheets = Tables(result).Select(t => new ReportSupplementSheet(t.Table.Id, section.Id, t.SheetName, t.Table)).ToArray();
        return ReportSupplementWorkbook.BuildBytes(document, sheets);
    }
}
