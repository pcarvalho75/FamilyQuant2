using FamilyQuant.Evidence;
using FamilyQuant.Panels;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace FamilyQuant.Report;

public sealed record PeptideSharingPublicationRow(IReadOnlyList<int> FamilyIds, string Label,
    double ProteinPercent, double FamilyPercent, string Colour, bool IsOthers);

/// <summary>Presentation only: canonical report membership, stored PU1 readings, project colours
/// and the shared publication writer. The study and its numeric tables are never changed.</summary>
public static class PeptideSharingPublication
{
    private const string Basis = "PSM only";
    private sealed record Statistic(double? Mean, double? Sd, int Count);

    private static PeptideSharingSeries Overall(PeptideSharingResult study, string metric) => study.Series.Single(s =>
        s.Basis == Basis && s.Population == "Ion current" && !s.FamilyUserId.HasValue && s.Metric == metric);

    private static FamilyReportThresholdResult Grouping(PeptideSharingResult study, FamilyClusterFile project, QuantManifest? manifest)
    {
        if (manifest?.FamilyRunShares != null && (!study.UsesPanelFamilies || manifest.EffectivePanelFamilies != null)
            && FamilyStudyMembership.Problem(project, manifest) == null)
            return ReportCompositionBasis.Select(project, manifest).Grouping!;

        // A legacy copy may not store the older headline bundle. PU1 already records its complete
        // native headline ranking. Only canonical membership is needed here; no search or
        // quantitation is performed and no synthetic per-run uncertainty is invented.
        var ranks = study.ColourRanking.ToDictionary(r => r.Key, StringComparer.Ordinal);
        var source = new FamilyRunSharesResult { MembershipSha256 = study.MembershipSha256,
            Families = study.ColourKeys.Select(pair => new FamilyRunShareSummary
            { FamilyUserId = pair.Key, MeanShare = ranks[pair.Value].MeanShare }).ToList() };
        if (!study.UsesPanelFamilies) return FamilyReportThreshold.Build(source, project);
        var map = PanelAssignmentEvidenceStore.GetCurrentFamilyMap(project);
        if (!map.IsCurrent) throw new InvalidOperationException(map.Message);
        var slots = EffectivePanelFamilyStudy.Slots(project, map);
        var users = slots.ToDictionary(slot => slot.StudyFamilyId, slot =>
        {
            var originals = slot.SourceUserIds.Where(map.UserFamilies.ContainsKey).Select(id => map.UserFamilies[id]).ToArray();
            string? key = slot.PanelFamilyKey ?? originals.Select(f => f.PanelFamilyKey).Distinct(StringComparer.Ordinal).SingleOrDefault();
            return new PanelFamilyUserMap
            {
                FamilyUserId = slot.StudyFamilyId, PanelFamilyKey = key,
                PanelKeys = originals.SelectMany(f => f.PanelKeys).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray(),
                HasConflict = slot.Kind == EffectivePanelFamilyKind.AssignmentConflict,
                HasOutsideMembers = originals.Any(f => f.HasOutsideMembers),
            };
        });
        return FamilyReportThreshold.Build(source, project, new PanelFamilyMap { IsCurrent = true, UserFamilies = users },
            slots.ToDictionary(s => s.StudyFamilyId, s => (IReadOnlyList<int>)s.SourceUserIds));
    }

    public static IReadOnlyList<PeptideSharingPublicationRow> SelectRows(PeptideSharingResult study,
        FamilyClusterFile project, PublicationSize size, QuantManifest? manifest = null)
    {
        project.FamilyColours ??= new(); project.FamilyColours.Ensure(study.ColourRanking);
        var grouping = Grouping(study, project, manifest);
        var labels = PeptideSharingReport.Labels(study, project);
        var family = study.Series.Where(s => s.Basis == Basis && s.FamilyUserId.HasValue && s.Metric == "Family-unique")
            .ToDictionary(s => s.FamilyUserId!.Value, s => 100 * (s.Mean ?? 0));
        var protein = study.Series.Where(s => s.Basis == Basis && s.FamilyUserId.HasValue && s.Metric == "Protein-unique")
            .ToDictionary(s => s.FamilyUserId!.Value, s => 100 * (s.Mean ?? 0));
        var ranked = grouping.ListedFamilies.OrderByDescending(f => family.GetValueOrDefault(f.FamilyUserId))
            .ThenBy(f => f.FamilyUserId).Select(f => f.FamilyUserId).ToArray();
        int limit = size == PublicationSize.SingleColumn ? 8 : ranked.Length;
        var shown = ranked.Take(limit).ToArray();
        string Label(int id)
        {
            string key = study.ColourKeys[id];
            if (project.FamilyPanel != null && key.StartsWith("panel:", StringComparison.Ordinal))
            {
                string abbreviation = key[6..];
                // Panel import's FamilyKey is the user's Abbreviation field, never a guessed name.
                if (abbreviation.Length <= 12 && !abbreviation.Any(char.IsWhiteSpace)) return abbreviation;
            }
            return string.IsNullOrWhiteSpace(labels.GetValueOrDefault(id)) ? "Family" : labels[id];
        }
        var rows = shown.Select(id => new PeptideSharingPublicationRow(new[] { id }, Label(id),
            protein.GetValueOrDefault(id), family.GetValueOrDefault(id), project.FamilyColours.Get(study.ColourKeys[id]), false)).ToList();
        int[] others = grouping.OtherFamilies.Select(f => f.FamilyUserId).Concat(ranked.Skip(limit)).Distinct().Order().ToArray();
        rows.Add(new(others, "Others", others.Sum(id => protein.GetValueOrDefault(id)), others.Sum(id => family.GetValueOrDefault(id)),
            FamilyColours.Neutral("others"), true));
        var duplicates = rows.GroupBy(r => r.Label, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1)
            .Select(g => g.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return rows.Select(r => !r.IsOthers && duplicates.Contains(r.Label) ? r with
            { Label = r.Label + " (F" + r.FamilyIds.Single().ToString(CultureInfo.InvariantCulture) + ")" } : r).ToArray();
    }

    /// <summary>One decimal, including a visible small-value threshold; never scientific notation.</summary>
    public static string Value(double value) => value < .05 ? "< 0.1" : value.ToString("F1", CultureInfo.InvariantCulture);
    private static string Whole(double value) => value.ToString("F0", CultureInfo.InvariantCulture) + "%";
    private static string N(double value) => value.ToString("R", CultureInfo.InvariantCulture);

    public static string Tint(string colour) =>
        // A light tint of the project-owned colour, not a second categorical palette.
        "#" + string.Concat(new[] { 1, 3, 5 }.Select(offset =>
            ((int)Math.Round(255 * .76 + int.Parse(colour.Substring(offset, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture) * .24))
                .ToString("X2", CultureInfo.InvariantCulture)));

    private static Statistic Stats(PeptideSharingSeries series) => new(series.Mean * 100, series.SampleSd * 100,
        series.Runs.Count(r => r.Fraction.HasValue));
    private static Statistic Additional(PeptideSharingResult study)
    {
        var pu = Overall(study, "Protein-unique").Runs.ToDictionary(r => r.Run, StringComparer.OrdinalIgnoreCase);
        double[] values = Overall(study, "Family-unique").Runs.Where(r => r.Fraction.HasValue && pu[r.Run].Fraction.HasValue)
            .Select(r => 100 * (r.Fraction!.Value - pu[r.Run].Fraction!.Value)).ToArray();
        if (values.Length == 0) return new(null, null, 0);
        double mean = values.Average();
        return new(mean, values.Length > 1 ? Math.Sqrt(values.Sum(v => (v - mean) * (v - mean)) / (values.Length - 1)) : null, values.Length);
    }

    public static PublicationFigure Build(PeptideSharingResult study, FamilyClusterFile project, PublicationSize size,
        QuantManifest? manifest = null)
    {
        var rows = SelectRows(study, project, size, manifest);
        bool wide = size == PublicationSize.DoubleColumn;
        double width = (wide ? 175 : 85) * 72 / 25.4, margin = wide ? 12 : 8;
        double labelWidth = wide ? 154 : 73, barX = margin + labelWidth + (wide ? 10 : 7);
        double pairRight = width - margin - (wide ? 36 : 30), ratioRight = width - margin;
        double plotWidth = width - margin - barX - (wide ? 92 : 85);
        double font = wide ? 8 : 7;
        var rowLabels = rows.Select(r => Wrap(r.Label, Math.Max(12, (int)(labelWidth / (font * .52)))).ToArray()).ToArray();
        var rowHeights = rowLabels.Select(lines => Math.Max(wide ? 20 : 23, lines.Length * (font + 2) + 6)).ToArray();
        double bTop = wide ? 148 : 193, rowTop = bTop + 13, chartBottom = rowTop + rowHeights.Sum();
        var figure = new PublicationFigure(size, (chartBottom + 22) * 25.4 / 72, PeptideSharingReport.Title);
        string muted = FamilyColours.Neutral("others"), accent = FamilyColours.Palette[0], additional = Tint(accent);
        void Rect(double x, double y, double w, double h, string fill, string stroke = "none", double line = .5)
        {
            if (w <= 0) return;
            figure.Path("M " + N(x) + " " + N(y) + " h " + N(w) + " v " + N(h) + " h " + N(-w) + " Z", fill, stroke, line);
        }
        var pu = Stats(Overall(study, "Protein-unique")); var fu = Stats(Overall(study, "Family-unique"));
        var extra = Additional(study);
        var shared = Stats(Overall(study, "Shared between families")); var unattributed = Stats(Overall(study, "Unattributed"));
        var contaminants = Stats(Overall(study, "Contaminants"));
        double conflictPercent = 100 * (study.Series.SingleOrDefault(s => s.Basis == Basis && s.Population == "Ion current"
            && s.Metric == PeptideSharingStudy.AssignmentConflicts)?.Mean ?? 0);
        if (!pu.Mean.HasValue || !fu.Mean.HasValue) throw new InvalidOperationException("The PSM-only publication base is unavailable.");
        figure.Text(margin, 14, "A", 10);
        double overallX = wide ? 94 : 79, overallWidth = width - margin - overallX - (wide ? 30 : 25);
        var segments = new[] { (pu.Mean.Value, accent), (extra.Mean ?? 0, additional),
            (shared.Mean ?? 0, FamilyColours.Neutral("shared between families")),
            (unattributed.Mean ?? 0, FamilyColours.Neutral("unattributed")),
            (contaminants.Mean ?? 0, FamilyColours.Neutral("contaminants")) }
            .Concat(conflictPercent > 0 ? new[] { (conflictPercent, FamilyColours.Neutral("others")) } : Array.Empty<(double, string)>()).ToArray();
        for (int rule = 0; rule < 2; rule++)
        {
            double y = 25 + rule * 25, x = overallX;
            figure.Text(margin, y + 9, rule == 0 ? "Protein-unique" : "Family-unique", font);
            for (int i = 0; i < segments.Length; i++)
            {
                var segment = segments[i]; double w = segment.Item1 / 100 * overallWidth;
                bool uncredited = rule == 0 && i == 1;
                Rect(x, y, w, 13, uncredited ? "white" : segment.Item2, uncredited ? additional : "none");
                string label = i == 0 ? Whole(segment.Item1) : i == 1 ? "+" + Whole(segment.Item1) : Whole(segment.Item1);
                if (!uncredited && w >= label.Length * 4 + 5)
                    figure.Text(x + w / 2, y + 9, label, 7.5, "middle", i == 0 ? "white" : FamilyColours.Neutral("contaminants"));
                x += w;
            }
            figure.Text(ratioRight, y + 10, Whole(rule == 0 ? pu.Mean.Value : fu.Mean.Value), font, "end");
        }
        var statistics = new[] { ("Protein-unique", pu), ("Family-unique", fu), ("Family-only", extra),
            ("Shared", shared), ("Unattributed", unattributed), ("Contaminants", contaminants) };
        for (int i = 0; i < statistics.Length; i++)
        {
            int col = wide ? i % 2 : 0, row = wide ? i / 2 : i;
            double x = wide ? margin + col * (width - 2 * margin) / 2 : margin;
            double right = wide ? x + (width - 2 * margin) / 2 - 14 : width - margin;
            double y = 83 + row * 12;
            var item = statistics[i];
            string value = (item.Item2.Mean ?? 0).ToString("F1", CultureInfo.InvariantCulture) + " ± "
                + (item.Item2.Sd.HasValue ? item.Item2.Sd.Value.ToString("F1", CultureInfo.InvariantCulture) : "NA") + "%";
            figure.Text(x, y, item.Item1, 7); figure.Text(right, y, value, 7, "end");
        }
        var key = new[] { ("Protein-unique", accent), ("Family-only", additional),
            ("Shared", FamilyColours.Neutral("shared between families")), ("Unattributed", FamilyColours.Neutral("unattributed")),
            ("Contaminants", FamilyColours.Neutral("contaminants")) }
            .Concat(conflictPercent > 0 ? new[] { ("Assignment conflicts", FamilyColours.Neutral("others")) } : Array.Empty<(string, string)>());
        double keyX = margin, keyY = wide ? 127 : 162;
        foreach (var item in key)
        {
            double itemWidth = item.Item1.Length * 3.6 + 17;
            if (keyX + itemWidth > width - margin) { keyX = margin; keyY += 13; }
            Rect(keyX, keyY - 5, 7, 5, item.Item2); figure.Text(keyX + 11, keyY, item.Item1, 7); keyX += itemWidth;
        }
        figure.Text(margin, bTop, "B", 10);
        double maximum = Math.Max(5, Math.Ceiling(rows.Max(r => r.FamilyPercent) / 10) * 10), cursor = rowTop;
        foreach (var row in rows.Select((data, index) => (data, index)))
        {
            double h = rowHeights[row.index], center = cursor + h / 2;
            var lines = rowLabels[row.index];
            double first = center - (lines.Length - 1) * (font + 2) / 2 + font / 3;
            for (int line = 0; line < lines.Length; line++) figure.Text(margin, first + line * (font + 2), lines[line], font);
            Rect(barX, center - 4, row.data.FamilyPercent / maximum * plotWidth, 8, Tint(row.data.Colour));
            Rect(barX, center - 4, row.data.ProteinPercent / maximum * plotWidth, 8, row.data.Colour);
            figure.Text(pairRight, center + font / 3, Value(row.data.ProteinPercent) + " / " + Value(row.data.FamilyPercent), font, "end");
            double? retained = row.data.FamilyPercent > 0 ? 100 * row.data.ProteinPercent / row.data.FamilyPercent : null;
            string ratio = retained.HasValue ? retained.Value < .05 ? "< 0.1%" : Whole(retained.Value) : "NA";
            figure.Text(ratioRight, center + font / 3, ratio, 7, "end", muted);
            cursor += h;
        }
        figure.Line(barX, chartBottom + 2, barX + plotWidth, chartBottom + 2, FamilyColours.Neutral("unattributed"), .4);
        for (int i = 0; i <= 2; i++) figure.Text(barX + i * plotWidth / 2, chartBottom + 14,
            (i * maximum / 2).ToString("F0", CultureInfo.InvariantCulture), 7, i == 0 ? "start" : i == 2 ? "end" : "middle", muted);
        return figure;
    }

    private static IEnumerable<string> Wrap(string text, int length)
    {
        string remaining = text;
        while (remaining.Length > length)
        {
            int cut = remaining.LastIndexOf(' ', length); if (cut < length / 2) cut = length;
            yield return remaining[..cut].Trim(); remaining = remaining[cut..].Trim();
        }
        if (remaining.Length > 0) yield return remaining;
    }

    public static string Caption(PeptideSharingResult study, FamilyClusterFile project)
    {
        int n = Overall(study, "Family-unique").Runs.Count(r => r.Fraction.HasValue);
        return "Protein-unique against family-unique signal. PSM-only base: the measured isotope-envelope ion current of identified peptide representatives, "
            + "one representative per run, peptidoform and charge. Protein-unique credit requires exact containment in one database protein with I/L folded and Reverse_ decoys excluded. "
            + "Family-unique is FamilyQuant's credited rule: the peptide reaches one noncontaminant, nonconflicted family. Contaminant-only families remain separate. Singleton assignment-conflict credit is reported as assignment conflicts, never as an ordinary family or Others and never as protein-unique or family-unique credit. Multiple-family candidates remain shared, including candidates reaching a conflict slot. "
            + "A: the two 100% bars compare the rules. Protein-unique signal is solid; the family-only increment is unfilled under protein-unique and filled under family-unique. "
            + "Shared-between-families, unattributed and contaminant signal use the fixed neutral colours. Segment labels use whole percentages. "
            + "The small readings are means ± sample SD over n = " + n.ToString(CultureInfo.InvariantCulture) + " available runs, with one decimal; sample SD uses n-1 and is NA below two runs. "
            + "The family-only SD is computed from each run's family-unique minus protein-unique fraction, not by subtracting SDs. "
            + "B: families follow the canonical report headline at its " + (100 * (project.ReportThreshold ?? FamilyReportThreshold.DefaultThreshold)).ToString("0.###", CultureInfo.InvariantCulture)
            + "% threshold and panel decisions, ordered by family-unique share. Each pale bar is family-unique; its solid part is protein-unique. "
            + "The right readings are protein-unique / family-unique percentages of the same base, then their ratio as a whole percentage (ratio of the two means). "
            + "Only duplicate labels carry an ID. Panel abbreviations are used when available. Values below 0.05% print < 0.1, without E notation. "
            + "Others contains the report's Others families; at 85 mm it also includes ranked families beyond the top eight. Excluded and conflicting report groups are not relabelled as Others. "
            + "Family colours are stored on the project and remain fixed across figures. Arial numerals are tabular; text is regular weight. "
            + "The full per-family table, exact fractions, per-run values and uncertainty are in the report and native CSV/workbook.\n";
    }

    public static IReadOnlyList<PublicationFigureFiles> Write(PeptideSharingResult study, FamilyClusterFile project, string directory,
        QuantManifest? manifest = null)
    {
        if (!Overall(study, "Family-unique").Mean.HasValue) return Array.Empty<PublicationFigureFiles>();
        Directory.CreateDirectory(directory);
        var files = new[] { PublicationSize.SingleColumn, PublicationSize.DoubleColumn }.Select(size => PublicationFigureWriter.Write(
            Build(study, project, size, manifest), Path.Combine(directory, size == PublicationSize.SingleColumn ? "peptide_sharing_85mm" : "peptide_sharing_175mm"))).ToArray();
        File.WriteAllText(Path.Combine(directory, "caption.txt"), Caption(study, project), new UTF8Encoding(false));
        return files;
    }
}
