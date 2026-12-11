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
    double ProteinPercent, double FamilyPercent, string Colour, bool IsOthers)
{
    public string FullName { get; init; } = Label;
    public string Abbreviation { get; init; } = "";
}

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
        var eligible = ranked.Where(id => family.GetValueOrDefault(id) > 1).ToArray();
        int limit = size == PublicationSize.SingleColumn ? 8 : eligible.Length;
        var shown = eligible.Take(limit).ToArray();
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
            protein.GetValueOrDefault(id), family.GetValueOrDefault(id), project.FamilyColours.Get(study.ColourKeys[id]), false)
            { FullName = labels.GetValueOrDefault(id) ?? Label(id), Abbreviation = study.ColourKeys[id].StartsWith("panel:", StringComparison.Ordinal)
                ? study.ColourKeys[id][6..] : "" }).ToList();
        int[] others = grouping.OtherFamilies.Select(f => f.FamilyUserId).Concat(ranked.Except(shown)).Distinct().Order().ToArray();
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
        bool wide = size == PublicationSize.DoubleColumn;
        double width = (wide ? 175 : 85) * 72 / 25.4, margin = wide ? 12 : 8;
        double font = wide ? 8 : 7;
        var figure = new PublicationFigure(size, 1, PeptideSharingReport.Title);
        var rows = SelectRows(study, project, size, manifest).Select(row => row with
            { Label = figure.FamilyLabel(row.Abbreviation.Length > 0 ? row.FullName : row.Label, row.Abbreviation,
                width * (wide ? .22 : .30), font, tight: true) }).ToArray();
        double labelLimit = Math.Min(width * (wide ? .22 : .30), rows.Max(r => TextWidth(r.Label, font)));
        var rowLabels = rows.Select(r => WrapLabel(r.Label, labelLimit, font).ToArray()).ToArray();
        double labelWidth = Math.Max(rowLabels.SelectMany(lines => lines).Max(line => TextWidth(line, font)),
            Math.Max(TextWidth("Protein-unique", font), TextWidth("Family-unique", font))) + 2;
        double barX = margin + labelWidth + (wide ? 10 : 7);
        double pairRight = width - margin - (wide ? 64 : 30), ratioRight = width - margin;
        double plotWidth = width - margin - barX - (wide ? 140 : 85);
        var rowHeights = rowLabels.Select(lines => Math.Max(wide ? 20 : 23, lines.Length * (font + 2) + 6)).ToArray();
        const double bTop = 132;
        double rowTop = bTop + (wide ? 32 : 42), chartBottom = rowTop + rowHeights.Sum();
        figure.SetHeightPoints(chartBottom + 41);
        figure.RegisterStudy("study", study);
        string muted = FamilyColours.PublicationMuted, accent = FamilyColours.Palette[0], additional = Tint(accent);
        void Rect(double x, double y, double w, double h, string fill, string stroke = "none", double line = .5)
        {
            if (w <= 0) return;
            figure.Path("M " + N(x) + " " + N(y) + " h " + N(w) + " v " + N(h) + " h " + N(-w) + " Z", fill, stroke, line);
        }
        void Discarded(double x, double y, double w, double h)
        {
            Rect(x, y, w, h, Tint(FamilyColours.Neutral("shared between families")));
            for (double offset = -h; offset < w; offset += 5)
            {
                double start = Math.Max(0, offset), end = Math.Min(w, offset + h);
                if (end > start) figure.Line(x + start, y + h - (start - offset), x + end, y + h - (end - offset),
                    FamilyColours.Neutral("unattributed"), .35);
            }
        }
        var pu = Stats(Overall(study, "Protein-unique")); var fu = Stats(Overall(study, "Family-unique"));
        var extra = Additional(study);
        var shared = Stats(Overall(study, "Shared between families")); var unattributed = Stats(Overall(study, "Unattributed"));
        var contaminants = Stats(Overall(study, "Contaminants"));
        double conflictPercent = 100 * (study.Series.SingleOrDefault(s => s.Basis == Basis && s.Population == "Ion current"
            && s.Metric == PeptideSharingStudy.AssignmentConflicts)?.Mean ?? 0);
        if (!pu.Mean.HasValue || !fu.Mean.HasValue) throw new InvalidOperationException("The PSM-only publication base is unavailable.");
        figure.Text(margin, 14, "A", 10);
        double overallX = barX, overallWidth = width - margin - overallX - (wide ? 30 : 25);
        var segments = new[] { (pu.Mean.Value, accent), (extra.Mean ?? 0, additional),
            (shared.Mean ?? 0, FamilyColours.Neutral("shared between families")),
            (unattributed.Mean ?? 0, FamilyColours.Neutral("unattributed")),
            (contaminants.Mean ?? 0, FamilyColours.Neutral("contaminants")) }
            .Concat(conflictPercent > 0 ? new[] { (conflictPercent, FamilyColours.Neutral("others")) } : Array.Empty<(double, string)>()).ToArray();
        string[] segmentNames = { "Protein-unique", "Family-only increment", "Shared between families", "Unattributed", "Contaminants", "Assignment conflicts" };
        var segmentStats = new[] { pu, extra, shared, unattributed, contaminants }
            .Concat(conflictPercent > 0 ? new[] { Stats(Overall(study, PeptideSharingStudy.AssignmentConflicts)) } : Array.Empty<Statistic>()).ToArray();
        figure.RegisterStudy("segments", segmentStats);
        string[] residualNames = { "shared", "unattributed", "contaminants", "conflicts" };
        var residuals = new List<(string Label, double Target, string Colour, double Percent, int Slot)>();
        double preceding = segments[0].Item1 + segments[1].Item1;
        for (int i = 2; i < segments.Length; i++)
        {
            var segment = segments[i];
            double target = overallX + (preceding + segment.Item1 / 2) / 100 * overallWidth;
            if (segment.Item1 > 0) residuals.Add((residualNames[i - 2] + " " + Value(segment.Item1), target, segment.Item2, segment.Item1, i));
            preceding += segment.Item1;
        }
        if (residuals.Count > 0)
        {
            double labelRight = Math.Max(margin + residuals.Max(r => TextWidth(r.Label, 7)), residuals.Min(r => r.Target) - 12);
            // Rightmost segment first: the vertical legs do not cross later horizontal legs.
            var stacked = residuals.OrderByDescending(r => r.Target).ToArray();
            double step = 33d / Math.Max(3, stacked.Length);
            for (int i = 0; i < stacked.Length; i++)
            {
                var item = stacked[i]; double y = 17 + i * step;
                using var source = figure.Source(new("A", segmentNames[item.Slot], "residual label", item.Percent, "%", "segments",
                    "[" + item.Slot + "].Mean", segmentStats[item.Slot].Sd, segmentStats[item.Slot].Count, "sample SD (caption)"));
                figure.Text(labelRight, y, item.Label, 7, "end");
                figure.Line(labelRight + 3, y - 2.5, item.Target, y - 2.5, item.Colour, .45);
                figure.Line(item.Target, y - 2.5, item.Target, 51, item.Colour, .45);
            }
        }
        for (int rule = 0; rule < 2; rule++)
        {
            double y = 53 + rule * 32, x = overallX;
            const double height = 24;
            figure.Text(margin, y - 3, rule == 0 ? "Protein-unique" : "Family-unique", font);
            for (int i = 0; i < segments.Length; i++)
            {
                var segment = segments[i]; double w = segment.Item1 / 100 * overallWidth;
                using var source = figure.Source(new("A", rule == 0 ? "Protein-unique" : "Family-unique", segmentNames[i], segment.Item1,
                    "%", "segments", "[" + i + "].Mean", segmentStats[i].Sd, segmentStats[i].Count, "sample SD (caption)"));
                bool uncredited = rule == 0 && i == 1;
                if (uncredited) Discarded(x, y, w, height);
                else Rect(x, y, w, height, segment.Item2);
                if (uncredited && w > 0)
                {
                    string[] labels = w >= 80 ? new[] { Whole(segment.Item1) + " discarded:", "shared among proteins" }
                        : w >= 50 ? new[] { Whole(segment.Item1) + " discarded:", "shared among", "proteins" }
                        : new[] { Whole(segment.Item1) };
                    double first = y + (height - labels.Length * 7.5) / 2 + 6.3;
                    for (int line = 0; line < labels.Length; line++) figure.Text(x + w / 2, first + line * 7.5, labels[line], 7, "middle");
                }
                else if (i < 2)
                {
                    string label = i == 0 ? Whole(segment.Item1) : "+" + Whole(segment.Item1) + " family-only";
                    if (w < label.Length * 3.7 + 4 && i == 1) label = "+" + Whole(segment.Item1);
                    if (w >= label.Length * 3.7 + 4) figure.Text(x + w / 2, y + height / 2 + 2.5, label, 7.5, "middle",
                        i == 0 ? PublicationPalette.OnColour : PublicationPalette.Ink);
                }
                x += w;
            }
            figure.Text(ratioRight, y + height / 2 + font / 3, Whole(rule == 0 ? pu.Mean.Value : fu.Mean.Value), font, "end");
            figure.SourceLast(new("A", rule == 0 ? "Protein-unique" : "Family-unique", "total", rule == 0 ? pu.Mean : fu.Mean,
                "%", "study", "Series[Metric=" + (rule == 0 ? "Protein-unique" : "Family-unique") + "].Mean * 100",
                rule == 0 ? pu.Sd : fu.Sd, rule == 0 ? pu.Count : fu.Count, "sample SD (caption)"));
        }
        figure.Text(margin, bTop, "B", 10);
        string[] pairHeader = wide ? new[] { "protein-unique /", "family-unique (%)" }
            : new[] { "protein-unique", "/ family-unique", "(%)" };
        string[] ratioHeader = wide ? new[] { "kept by", "protein-unique" } : new[] { "kept by", "protein-", "unique" };
        for (int i = 0; i < pairHeader.Length; i++) figure.Text(pairRight, bTop + 11 + i * 9, pairHeader[i], 7, "end");
        for (int i = 0; i < ratioHeader.Length; i++) figure.Text(ratioRight, bTop + 11 + i * 9, ratioHeader[i], 7, "end");
        double maximum = Math.Max(5, Math.Ceiling(rows.Max(r => r.FamilyPercent) / 10) * 10), cursor = rowTop;
        var drawnRows = new List<object>();
        var runCounts = study.Series.Where(series => series.Basis == Basis && series.FamilyUserId.HasValue && series.Metric == "Family-unique")
            .ToDictionary(series => series.FamilyUserId!.Value, series => series.Runs.Count(run => run.Fraction.HasValue));
        foreach (var row in rows.Select((data, index) => (data, index)))
        {
            double? retained = row.data.FamilyPercent > 0 ? 100 * row.data.ProteinPercent / row.data.FamilyPercent : null;
            drawnRows.Add(new { Row = row.data, RetainedPercent = retained });
            var source = new PublicationDatum("B", row.data.FullName, string.Join(";", row.data.FamilyIds), row.data.FamilyPercent,
                "%", "drawn_rows", "[" + row.index + "].Row.FamilyPercent",
                N: row.data.FamilyIds.Count == 1 ? runCounts.GetValueOrDefault(row.data.FamilyIds[0]) : null,
                Values: new Dictionary<string, double?> { ["ProteinPercent"] = row.data.ProteinPercent,
                    ["FamilyPercent"] = row.data.FamilyPercent, ["RetainedPercent"] = retained });
            using var rowSource = figure.Source(source);
            double h = rowHeights[row.index], center = cursor + h / 2;
            var lines = rowLabels[row.index];
            double first = center - (lines.Length - 1) * (font + 2) / 2 + font / 3;
            for (int line = 0; line < lines.Length; line++) figure.Text(margin, first + line * (font + 2), lines[line], font);
            Rect(barX, center - 4, row.data.FamilyPercent / maximum * plotWidth, 8, Tint(row.data.Colour));
            Rect(barX, center - 4, row.data.ProteinPercent / maximum * plotWidth, 8, row.data.Colour);
            if (row.data.ProteinPercent > 0) figure.SourceLast(source with { Value = row.data.ProteinPercent, Field = "[" + row.index + "].Row.ProteinPercent" });
            figure.Text(pairRight, center + font / 3, Value(row.data.ProteinPercent) + " / " + Value(row.data.FamilyPercent), font, "end");
            string ratio = retained.HasValue ? retained.Value < .05 ? "< 0.1%" : Whole(retained.Value) : "NA";
            if (row.data.IsOthers) figure.Text(ratioRight, center + font / 3, ratio, 7, "end", muted);
            else figure.Text(ratioRight, center + font / 3, ratio, 7, "end");
            figure.SourceLast(source with { Value = retained, Field = "[" + row.index + "].RetainedPercent" });
            cursor += h;
        }
        figure.RegisterStudy("drawn_rows", drawnRows);
        figure.RegisterStudy("axis", new { Maximum = maximum });
        figure.Line(barX, chartBottom + 2, barX + plotWidth, chartBottom + 2, FamilyColours.Neutral("unattributed"), .4);
        for (int i = 0; i <= 2; i++)
        {
            figure.Text(barX + i * plotWidth / 2, chartBottom + 14,
                (i * maximum / 2).ToString("F0", CultureInfo.InvariantCulture), 7, i == 0 ? "start" : i == 2 ? "end" : "middle", muted);
            figure.SourceLast(new("B", "axis", "tick", i * maximum / 2, "%", "axis", "Maximum * " + i + " / 2"));
        }
        figure.Text(barX + plotWidth / 2, chartBottom + 31, "% of identified peptide ion current", 7, "middle");
        figure.Caption = Caption(study, project);
        return figure;
    }

    // Arial's standard advance proportions provide a conservative layout estimate without
    // adding a UI/font-rendering dependency to Core. Final SVG/PDF bounds are visually checked.
    private static double TextWidth(string text, double font) => font * text.Sum(c => c switch
    {
        ' ' => .278, 'i' or 'l' or 'I' or 'j' or '.' or ',' or ':' or ';' => .278,
        't' or 'f' or 'r' or '(' or ')' or '/' or '-' => .35,
        'W' => .95, 'M' or 'm' => .84, 'w' => .74,
        >= 'A' and <= 'Z' => .70, >= '0' and <= '9' => .556,
        _ when c > 255 => 1,
        _ => .56,
    });

    private static IEnumerable<string> WrapLabel(string text, double width, double font)
    {
        string remaining = text;
        while (TextWidth(remaining, font) > width)
        {
            int length = 1;
            while (length < remaining.Length && TextWidth(remaining[..(length + 1)], font) <= width) length++;
            int cut = remaining.LastIndexOf(' ', length); if (cut <= 0) cut = length;
            yield return remaining[..cut].Trim(); remaining = remaining[cut..].Trim();
        }
        if (remaining.Length > 0) yield return remaining;
    }

    public static string StatisticsCaption(PeptideSharingResult study)
    {
        var values = new[] { ("Protein-unique", Stats(Overall(study, "Protein-unique"))),
            ("Family-unique", Stats(Overall(study, "Family-unique"))), ("Family-only increment", Additional(study)),
            ("Shared between families", Stats(Overall(study, "Shared between families"))),
            ("Unattributed", Stats(Overall(study, "Unattributed"))), ("Contaminants", Stats(Overall(study, "Contaminants"))) }
            .Concat(study.Series.Any(s => s.Basis == Basis && s.Population == "Ion current" && s.Metric == PeptideSharingStudy.AssignmentConflicts)
                ? new[] { ("Assignment conflicts", Stats(Overall(study, PeptideSharingStudy.AssignmentConflicts))) } : Array.Empty<(string, Statistic)>());
        return string.Join("\n", values.Select(item => item.Item1 + ": "
            + (item.Item2.Mean.HasValue ? item.Item2.Mean.Value.ToString("F1", CultureInfo.InvariantCulture) : "NA") + " ± "
            + (!item.Item2.Sd.HasValue ? "NA" : item.Item2.Sd.Value < .05 ? "<0.1" : item.Item2.Sd.Value.ToString("F1", CultureInfo.InvariantCulture)) + "%"));
    }

    public static string Caption(PeptideSharingResult study, FamilyClusterFile project)
    {
        int n = Overall(study, "Family-unique").Runs.Count(r => r.Fraction.HasValue);
        return "Protein-unique against family-unique signal. PSM-only base: the measured isotope-envelope ion current of identified peptide representatives, "
            + "one representative per run, peptidoform and charge. Protein-unique credit requires exact containment in one database protein with I/L folded and " + SequenceLabels.DecoyPrefix + " decoys excluded. "
            + "Family-unique is FamilyQuant's credited rule: the peptide reaches one noncontaminant, nonconflicted family. Contaminant-only families remain separate. Singleton assignment-conflict credit is reported as assignment conflicts, never as an ordinary family or Others and never as protein-unique or family-unique credit. Multiple-family candidates remain shared, including candidates reaching a conflict slot. "
            + "A: the two 100% bars compare the rules. Protein-unique signal is solid; the family-only increment is hatched grey as discarded under protein-unique and filled under family-unique. "
            + "Shared-between-families, unattributed, contaminant and any assignment-conflict signal use fixed neutral colours and direct leader labels above the top bar. Segment labels use whole percentages. "
            + "The caption readings below are means ± sample SD over n = " + n.ToString(CultureInfo.InvariantCulture) + " available runs, with one decimal; sample SD uses n-1 and is NA below two runs. SD below 0.05 percentage points prints <0.1. "
            + "The family-only SD is computed from each run's family-unique minus protein-unique fraction, not by subtracting SDs. "
            + "B: families follow the canonical report headline at its " + (100 * (project.ReportThreshold ?? FamilyReportThreshold.DefaultThreshold)).ToString("0.###", CultureInfo.InvariantCulture)
            + "% threshold and panel decisions, with a further figure-only cutoff above 1% mean family-unique signal on the PSM-only base, ordered by family-unique share. Each pale bar is family-unique; its solid part is protein-unique. "
            + "The right readings are protein-unique / family-unique percentages of the same base, then their ratio as a whole percentage (ratio of the two unrounded means). Ranked-family ratios use primary ink. "
            + "Only duplicate labels carry an ID. Panel abbreviations are used when available. Values below 0.05% print < 0.1, without E notation. "
            + "Others contains the report's Others families and ranked families at or below the 1% display cutoff; at 85 mm it also includes eligible families beyond the top eight. Excluded and conflicting report groups are not relabelled as Others. The full report threshold and study are unchanged. "
            + "Family colours are stored on the project and remain fixed across figures. Arial numerals are tabular; text is regular weight. "
            + "The full per-family table, exact fractions, per-run values and uncertainty are in the report and native CSV/workbook.\n\nOverall means ± sample SD (%; SD in percentage points):\n"
            + StatisticsCaption(study) + "\n";
    }

    public static IReadOnlyList<PublicationFigureFiles> Write(PeptideSharingResult study, FamilyClusterFile project, string directory,
        QuantManifest? manifest = null)
    {
        if (!Overall(study, "Family-unique").Mean.HasValue) return Array.Empty<PublicationFigureFiles>();
        Directory.CreateDirectory(directory);
        var files = new[] { PublicationSize.SingleColumn, PublicationSize.DoubleColumn }.Select(size => PublicationFigureWriter.Write(
            Build(study, project, size, manifest), Path.Combine(directory, size == PublicationSize.SingleColumn ? "peptide_sharing_85mm" : "peptide_sharing_175mm"))).ToArray();
        File.WriteAllText(Path.Combine(directory, "caption.txt"), File.ReadAllText(files[^1].Caption), new UTF8Encoding(false));
        return files;
    }
}
