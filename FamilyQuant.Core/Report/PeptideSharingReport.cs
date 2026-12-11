using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.IO;

namespace FamilyQuant.Report;

/// <summary>One stored-cell projection for PU1's CSV, workbook, Word and native HTML table.</summary>
public static class PeptideSharingReport
{
    public const string Id = "peptide-sharing";
    public const string CsvFile = "peptide_sharing.csv";
    public const string ProvenanceFile = "peptide_sharing_provenance.csv";
    public const string Title = "Protein-unique against family-unique signal";
    public static readonly string[] Columns = { "basis", "scope", "rule", "statistic", "run", "numerator", "base", "value", "unit", "sample_sd", "available_runs", "value_fraction", "sample_sd_fraction" };

    public static IReadOnlyDictionary<int, string> Labels(PeptideSharingResult study, FamilyClusterFile project)
    {
        var labels = ReportFamilyNames.SourceLabels(project);
        static IReadOnlyDictionary<int, string> Clean(IReadOnlyDictionary<int, string> source) =>
            source.ToDictionary(p => p.Key, p => ProteinNameFormatting.ForNewOutput(p.Value));
        if (project.FamilyPanel == null) return Clean(labels);
        var map = Evidence.PanelAssignmentEvidenceStore.GetCurrentFamilyMap(project);
        if (!study.UsesPanelFamilies)
        {
            foreach (var member in map.UserFamilies.Values.Where(m => !m.HasConflict && m.PanelFamilyKey != null))
                labels[member.FamilyUserId] = ReportFamilyNames.DisplayName(project.FamilyPanel,
                    project.FamilyPanel.Families.Single(f => f.Key == member.PanelFamilyKey), project.ReportFamilyNames);
            return Clean(labels);
        }
        return Clean(EffectivePanelFamilyStudy.Slots(project, map).ToDictionary(s => s.StudyFamilyId, s => s.PanelFamilyKey is string key
            ? ReportFamilyNames.DisplayName(project.FamilyPanel!, project.FamilyPanel!.Families.Single(f => f.Key == key), project.ReportFamilyNames)
            : s.DisplayName));
    }

    public static ReportCsvContent Csv(PeptideSharingResult study, IReadOnlyDictionary<int, string> labels)
    {
        if (study.FormatVersion != PeptideSharingStudy.CurrentFormatVersion)
            throw new InvalidDataException("Refresh the peptide-sharing study with the current FamilyQuant build before reporting assignment conflicts and fallback parity.");
        using var text = new ReportCsvBuilder();
        void Row(IEnumerable<string> values) => text.AppendJoin(',', values.Select(CsvFormatting.AlwaysQuoted)).Append('\n');
        Row(Columns);
        var closure = ClosedDisplays(study);
        string Number(double? value, bool percentage = false) => value.HasValue
            ? (value.Value * (percentage ? 100 : 1)).ToString(percentage ? "G6" : "R", CultureInfo.InvariantCulture) : "";
        foreach (var series in OrderedSeries(study))
        {
            string scope = series.Population == "Family table" ? PeptideSharingStudy.AssignmentConflicts
                : series.FamilyUserId is int id ? (string.IsNullOrWhiteSpace(labels.GetValueOrDefault(id)) ? "Family" : labels[id]) + " (F" + id.ToString(CultureInfo.InvariantCulture) + ")"
                : series.Population == "Ion current" ? "Overall ion current" : "Identified " + series.Population.ToLowerInvariant();
            bool percent = series.Unit == "%";
            string Format(double? value) => value.HasValue ? (value.Value * (percent ? 100 : 1)).ToString(percent ? "F6" : "G6", CultureInfo.InvariantCulture) : "";
            string Display(string statistic, string run, double? value)
            {
                string metric = series.Metric == "Multiple families" ? "Shared between families" : series.Metric;
                return !series.FamilyUserId.HasValue && (series.Population == "Ion current" || series.Population == "Family table")
                    && closure.TryGetValue((series.Basis, statistic, run, metric), out string? closed) ? closed : Format(value);
            }
            void Emit(string statistic, string run, double? numerator, double? denominator, double? value, double? sd) => Row(new[]
            {
                series.Basis, scope, series.Metric, statistic, run, Number(numerator), Number(denominator),
                Display(statistic, run, value), series.Unit, Format(sd),
                series.Runs.Count(r => r.Fraction.HasValue).ToString(CultureInfo.InvariantCulture), Number(value), Number(sd),
            });
            if (series.AcrossRuns)
            {
                var reading = series.Runs.Single();
                Emit("Across runs", reading.Run, reading.Numerator, reading.Base, reading.Fraction, null);
            }
            else
            {
                Emit("Run mean", "", null, null, series.Mean, series.SampleSd);
                foreach (var reading in series.Runs) Emit("Per run", reading.Run, reading.Numerator, reading.Base, reading.Fraction, null);
            }
        }
        return text.Complete();
    }

    /// <summary>Study-constant texts, once per export. Field keys keep the former column names.</summary>
    public static ReportCsvContent ProvenanceCsv(PeptideSharingResult study)
    {
        using var text = new ReportCsvBuilder();
        void Row(string field, string value) => text.Append(CsvFormatting.AlwaysQuoted(field)).Append(',').Append(CsvFormatting.AlwaysQuoted(value)).Append('\n');
        Row("field", "value");
        Row("definition", study.Method);
        Row("homology_source", study.DeNovoHitSource);
        Row("attribution_source", study.FamilyAttributionSource);
        return text.Complete();
    }

    private static Dictionary<(string Basis, string Statistic, string Run, string Metric), string> ClosedDisplays(PeptideSharingResult study)
    {
        var displays = new Dictionary<(string, string, string, string), string>();
        string[] names = { "Family-unique", "Shared between families", "Unattributed", "Contaminants", PeptideSharingStudy.AssignmentConflicts };
        foreach (string basis in new[] { "PSM only", "PSM and de novo" })
        {
            var series = names.Select(name => study.Series.Single(s => s.Basis == basis && s.Metric == name
                && s.Population == "Ion current" && !s.FamilyUserId.HasValue)).ToArray();
            void Close(string statistic, string run, double?[] fractions)
            {
                if (fractions.Any(f => !f.HasValue)) return;
                if (Math.Abs(fractions.Sum(f => f!.Value) - 1) > 1e-10) throw new InvalidDataException("Peptide sharing does not close on its stated base.");
                decimal[] values = fractions.Select(f => Math.Round((decimal)f!.Value * 100, 6, MidpointRounding.ToEven)).ToArray();
                // Keep the family-unique display independently rounded. The largest residual bucket
                // absorbs at most a few units of the last printed decimal, without changing stored data.
                int largest = Enumerable.Range(1, names.Length - 1).OrderByDescending(i => values[i]).First();
                values[largest] += 100 - values.Sum();
                if (values[largest] < 0) throw new InvalidDataException("Peptide-sharing display rounding produced a negative bucket.");
                for (int i = 0; i < names.Length; i++) displays[(basis, statistic, run, names[i])] = values[i].ToString("F6", CultureInfo.InvariantCulture);
            }
            Close("Run mean", "", series.Select(s => s.Mean).ToArray());
            for (int i = 0; i < series[0].Runs.Count; i++)
                Close("Per run", series[0].Runs[i].Run, series.Select(s => s.Runs[i].Fraction).ToArray());
        }
        return displays;
    }

    private static IEnumerable<PeptideSharingSeries> OrderedSeries(PeptideSharingResult study)
    {
        var ranks = study.Series.Where(s => s.Basis == "PSM only" && s.FamilyUserId.HasValue && s.Metric == "Family-unique")
            .ToDictionary(s => s.FamilyUserId!.Value, s => s.Mean ?? -1);
        return study.Series.OrderBy(s => s.Basis == "PSM only" ? 0 : 1).ThenBy(s => s.FamilyUserId.HasValue || s.Population == "Family table" ? 1 : s.Population == "Ion current" ? 0 : 2)
            .ThenByDescending(s => s.FamilyUserId.HasValue ? ranks.GetValueOrDefault(s.FamilyUserId.Value) : 0).ThenBy(s => s.FamilyUserId);
    }

    public static ReportTable Summary(ReportCsvContent csv)
    {
        var table = ReportCsvTable.Build(Id, Title, csv,
            "PSM only is the headline. PSM and de novo is supplementary. Percentage values use each run's measured envelope base; their sample SD is in percentage points. " +
            "Family ratios are protein-unique / family-unique, with dimensionless ratio SD. Contaminant-only families and singleton assignment-conflict credit are separate. Assignment conflicts never appear as ordinary family credit or Others; multiple-family candidates remain shared. Per-run numerators, bases and exact fractions are in peptide_sharing.csv and its native workbook sheet. Study definition, de novo source and family source are written once in peptide_sharing_provenance.csv. " +
            "For the supplementary base, " + PeptideSharingStudy.DeNovoDefinition + ". Percentages print six decimal places; the largest residual bucket absorbs display rounding so the five closure rows sum to 100.000000%. Exact fractions are unchanged. Empty values are unavailable, including SD with fewer than two available runs.",
            "basis", "scope", "rule", "statistic", "value", "unit", "sample_sd", "available_runs");
        return table with
        {
            Columns = new[] { "Base", "Population / family", "Rule", "Mean / pooled", "Sample SD", "Runs" },
            Rows = ReportDiskRows.Create(table.Rows.Where(r => r[3] != "Per run").Select(r => (IReadOnlyList<string>)new[]
                { r[0], r[1] + (r[3] == "Across runs" ? " across runs" : ""), r[2] + " (" + r[5] + ")", r[4], r[6], r[7] })),
        };
    }

    public static ReportResultPacket Apply(ReportResultPacket original, PeptideSharingResult study, IReadOnlyDictionary<int, string> labels)
    {
        ReportCsvContent csv = Csv(study, labels);
        var exports = new Dictionary<string, ReportCsvContent>(original.CsvExports, StringComparer.Ordinal)
        {
            [CsvFile] = csv,
            [ProvenanceFile] = ProvenanceCsv(study),
        };
        return new(original.Sections.Select(s => s.Id == ReportSectionIds.Results
            ? s with { Blocks = s.Blocks.Concat(new ReportBlock[] { Summary(csv), new ReportParagraph("peptide-sharing-method", study.Method + " " + study.DeNovoHitSource + " " + study.FamilyAttributionSource) }).ToArray() }
            : s).ToArray(), exports);
    }

    /// <summary>Standalone native table bundle used by the copy-only study command.</summary>
    public static HtmlReportPayload Write(PeptideSharingResult study, FamilyClusterFile project, string outputDirectory)
    {
        Directory.CreateDirectory(outputDirectory);
        var packet = Apply(new(new[]
        {
            new ReportSection(ReportSectionIds.Results, "Results", Array.Empty<ReportBlock>()),
            new ReportSection(ReportSectionIds.Supplements, "Supplements", Array.Empty<ReportBlock>()),
        }, new Dictionary<string, string>()), study, Labels(study, project));
        string word = Path.Combine(outputDirectory, "peptide_sharing.docx");
        var layout = ReportSupplementLayout.Apply(new ReportDocument { Title = Title, Sections = packet.Sections }, packet.CsvExports);
        var sheets = ReportTableSupplements.Complete(layout.Document, layout.Sheets);
        var utf8 = new UTF8Encoding(false);
        packet.CsvExports[CsvFile].WriteTo(Path.Combine(outputDirectory, CsvFile));
        packet.CsvExports[ProvenanceFile].WriteTo(Path.Combine(outputDirectory, ProvenanceFile));
        WordReportWriter.Write(word, layout.Document);
        ReportSupplementWorkbook.Write(ReportSupplementWorkbook.PathForReport(word), layout.Document, sheets);
        var html = HtmlReportPayloadBuilder.Build(layout.Document, sheets, context: new() { CsvDirectoryName = "" }, wordFileName: Path.GetFileName(word));
        HtmlReportWriter.Write(HtmlReportWriter.PathForReport(word), html);
        return html;
    }
}
