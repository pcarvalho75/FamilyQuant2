using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace FamilyQuant.Report;

public sealed record ReferenceComparisonDrawing(string Id, PublicationFigure Scene, ReportTable Inputs,
    IReadOnlyList<ReferencePlotProfile> Profiles, IReadOnlyList<ReferenceComparisonResult> Comparisons,
    IReadOnlyList<ReferenceComparisonResult> Variants, string Caption);

/// <summary>Native publication scene. ReferenceComparisonStudy supplies every comparison and
/// run statistic; this class only places the exact values, their symbols and source rows.</summary>
public static class ReferenceComparisonFigure
{
    public const string Prefix = "reference-figure:";
    private const string Ink = FamilyColours.PublicationInk;
    private const string Muted = FamilyColours.PublicationMuted;
    private const string Paper = FamilyColours.PublicationPaper;

    public static IReadOnlyList<ReferenceComparisonDrawing> All(IReadOnlyList<ReferenceComparisonResult> results,
        FamilyColours colours, FamilyClusterFile? project = null, QuantManifest? manifest = null)
    {
        var groups = results.GroupBy(r => r.Reference.SourceReferenceId ?? r.Reference.Id, StringComparer.Ordinal).ToArray();
        var drawings = new List<ReferenceComparisonDrawing>();
        if (groups.Length == 1)
            drawings.Add(Build(new[] { groups[0].First() }, colours, project: project, manifest: manifest,
                variants: groups[0].Skip(1).ToArray()));
        else
            for (int i = 0; i < groups.Length; i++)
                for (int j = i + 1; j < groups.Length; j++)
                {
                    var first = groups[i].First(); var second = groups[j].First();
                    if (first.Reference.NormalizeTo != second.Reference.NormalizeTo) continue;
                    drawings.Add(Build(new[] { first, second }, colours, project: project, manifest: manifest,
                        variants: groups[i].Skip(1).Concat(groups[j].Skip(1)).ToArray()));
                }
        // A reference on a different base still receives its own figure.
        foreach (var group in groups.Where(g => !drawings.Any(d => d.Comparisons.Any(c => c.Reference.Id == g.First().Reference.Id))))
            drawings.Add(Build(new[] { group.First() }, colours, project: project, manifest: manifest, variants: group.Skip(1).ToArray()));
        return drawings;
    }

    public static ReferenceComparisonDrawing Build(IReadOnlyList<ReferenceComparisonResult> comparisons, FamilyColours colours,
        PublicationSize size = PublicationSize.DoubleColumn, FamilyClusterFile? project = null, QuantManifest? manifest = null,
        IReadOnlyList<ReferenceComparisonResult>? variants = null)
    {
        var profiles = ReferenceComparisonStudy.PlotProfiles(comparisons);
        variants ??= Array.Empty<ReferenceComparisonResult>();
        bool narrow = size == PublicationSize.SingleColumn;
        int count = profiles[0].Values.Count;
        double width = (narrow ? 85 : 175) * 72 / 25.4;
        double rowHeight = narrow ? 25 : 24;
        double plotTop = narrow ? 558 : 260;
        double plotBottom = plotTop + Math.Max(1, count) * rowHeight;
        var scene = new PublicationFigure(size, (plotBottom + 53) * 25.4 / 72, "Published composition comparison");
        string id = Prefix + string.Join("+", comparisons.Select(r => r.Reference.Id));
        string N(double value) => PublicationFigure.N(value);
        string Colour(string key) => colours.Get(key);
        string Short(double value) => HtmlReportPayloadBuilder.FormatShortNumber(value);
        string OneDecimal(double value) => value.ToString("F1", CultureInfo.InvariantCulture);
        string RoundedOverlap(double? value) => value.HasValue
            ? Math.Round(value.Value, 0, MidpointRounding.AwayFromZero).ToString("F0", CultureInfo.InvariantCulture) + "%" : "unavailable";
        string RoundedRho(ReferenceComparisonResult result) => result.Rho.HasValue
            ? "ρ = " + result.Rho.Value.ToString("F2", CultureInfo.InvariantCulture) + ", n = " + result.N.ToString(CultureInfo.InvariantCulture)
            : "ρ " + result.RhoStatus + ", n = " + result.N.ToString(CultureInfo.InvariantCulture);
        void Tag(ReferencePlotValue value, int profile, string role, double? y = null)
        {
            scene.TagLast(value.Key, value.Label, value.Percent.ToString("R", CultureInfo.InvariantCulture), profile.ToString(CultureInfo.InvariantCulture));
            scene.TagLastAttribute("data-plot-role", role);
            if (y.HasValue) scene.TagLastAttribute("data-plot-y", N(y.Value));
        }
        string[] Wrap(string value, int limit)
        {
            var lines = new List<string>();
            while (value.Length > limit)
            {
                int split = value.LastIndexOf(' ', limit); if (split < 1) split = limit;
                lines.Add(value[..split]); value = value[split..].TrimStart();
            }
            if (value.Length > 0) lines.Add(value);
            return lines.ToArray();
        }
        string ShortCitation(string citation)
        {
            string trimmed = citation.Trim();
            var year = Regex.Match(trimmed, @"\b(?:19|20)\d{2}\b", RegexOptions.CultureInvariant);
            if (!year.Success) return trimmed;
            string before = trimmed[..year.Index].Trim().TrimEnd(',', '.', ';');
            if (before.Contains("et al", StringComparison.OrdinalIgnoreCase))
                before = before[..(before.IndexOf("et al", StringComparison.OrdinalIgnoreCase) + 5)];
            else if (before.Contains(',')) before = before[..before.IndexOf(',')];
            return before.Trim() + ", " + year.Value;
        }

        IReadOnlyList<string> common = profiles[0].Values.Select(value => value.Key).ToArray();
        var spreads = project != null && manifest != null
            ? ReferenceComparisonStudy.RunSpread(project, manifest, common, comparisons[0].Reference.NormalizeTo)
            : new Dictionary<string, ReferencePlotSpread>(StringComparer.Ordinal);
        int runCount = spreads.Values.FirstOrDefault()?.Runs ?? 0;
        var sourceRows = new List<IReadOnlyList<string>>();
        var header = new[] { "Profile index", "Profile", "Basis", "Family key", "Family", "Percent", "Colour",
            "Whisker low", "Whisker high", "Whisker SD", "Run count" };
        void Input(int index, ReferencePlotProfile profile, ReferencePlotValue value, double? low = null,
            double? high = null, ReferencePlotSpread? spread = null) => sourceRows.Add(new[]
        {
            index.ToString(CultureInfo.InvariantCulture), profile.Name, profile.Basis, value.Key, value.Label,
            N(value.Percent), Colour(value.Key), low.HasValue ? N(low.Value) : "", high.HasValue ? N(high.Value) : "",
            spread == null ? "" : N(spread.SampleSdPercent), spread?.Runs.ToString(CultureInfo.InvariantCulture) ?? "",
        });
        for (int p = 0; p < profiles.Count; p++)
        {
            for (int i = 0; i < count; i++)
            {
                var value = profiles[p].Values[i];
                spreads.TryGetValue(value.Key, out var spread);
                Input(p, profiles[p], value, p == 0 && spread != null ? value.Percent - spread.SampleSdPercent : null,
                    p == 0 && spread != null ? value.Percent + spread.SampleSdPercent : null, p == 0 ? spread : null);
            }
        }

        scene.Text(15, 24, "A", narrow ? 11 : 13, fill: Ink, bold: true);
        double radius = narrow ? 41 : 49, inner = narrow ? 32 : 38;
        for (int p = 0; p < profiles.Count; p++)
        {
            double cx = narrow ? width / 2 : (p + .5) * width / profiles.Count;
            double cy = narrow ? 112 + p * 150 : 126;
            int titleLimit = narrow ? 31 : 23;
            string title = p == 0 ? "FamilyQuant" : comparisons[p - 1].Reference.Name;
            string citation = p == 0 ? "Mean of per-run shares" : ShortCitation(comparisons[p - 1].Reference.Citation);
            double titleTop = narrow ? 35 + p * 150 : 24;
            string[] titleLines = Wrap(title, titleLimit);
            for (int line = 0; line < Math.Min(titleLines.Length, 2); line++)
            {
                scene.Text(cx, titleTop + line * 12, titleLines[line], narrow ? 8 : 10, "middle", Ink, bold: true);
                scene.TagLastAttribute("data-reference-name", title);
            }
            string[] citeLines = Wrap(citation, narrow ? 36 : 27);
            for (int line = 0; line < Math.Min(citeLines.Length, 2); line++)
            {
                scene.Text(cx, titleTop + 16 + (titleLines.Length > 1 ? 10 : 0) + line * 9,
                    citeLines[line], narrow ? 6 : 7, "middle", Muted);
                if (p > 0) scene.TagLastAttribute("data-citation", comparisons[p - 1].Reference.Citation);
            }
            double angle = -Math.PI / 2;
            foreach (var value in profiles[p].Values)
            {
                double sweep = value.Percent / 100 * 2 * Math.PI, end = angle + sweep, mid = angle + sweep / 2;
                string Point(double r, double a) => N(cx + r * Math.Cos(a)) + " " + N(cy + r * Math.Sin(a));
                string path = "M " + Point(radius, angle) + " A " + N(radius) + " " + N(radius) + " 0 0 1 " + Point(radius, mid)
                    + " A " + N(radius) + " " + N(radius) + " 0 0 1 " + Point(radius, end) + " L " + Point(inner, end)
                    + " A " + N(inner) + " " + N(inner) + " 0 0 0 " + Point(inner, mid)
                    + " A " + N(inner) + " " + N(inner) + " 0 0 0 " + Point(inner, angle) + " Z";
                scene.Path(path, Colour(value.Key), Paper, 1.5);
                scene.TagLast(value.Key, value.Label, N(value.Percent), p.ToString(CultureInfo.InvariantCulture));
                if (!narrow && value.Percent >= 16)
                {
                    string label = value.Key.StartsWith("panel:", StringComparison.Ordinal) ? value.Key[6..] : value.Label;
                    if (label.Length <= 17)
                    {
                        double labelRadius = radius + 9, lx = cx + labelRadius * Math.Cos(mid), ly = cy + labelRadius * Math.Sin(mid);
                        string anchor = Math.Cos(mid) < -.25 ? "end" : Math.Cos(mid) > .25 ? "start" : "middle";
                        scene.Text(lx, ly - 2, label, 7, anchor, Ink); scene.TagLast(value.Key, value.Label, N(value.Percent), p.ToString(CultureInfo.InvariantCulture));
                        scene.Text(lx, ly + 8, Short(value.Percent) + "%", 7, anchor, Muted); scene.TagLast(value.Key, value.Label, N(value.Percent), p.ToString(CultureInfo.InvariantCulture));
                    }
                }
                angle = end;
            }
            if (p == 0)
            {
                if (runCount > 0)
                {
                    scene.Text(cx, cy + 3, runCount.ToString(CultureInfo.InvariantCulture) + (runCount == 1 ? " run" : " runs"), narrow ? 8 : 9, "middle", Ink);
                    scene.TagLast("", "centre-runs", runCount.ToString(CultureInfo.InvariantCulture), "0");
                }
            }
            else
            {
                var comparison = comparisons[p - 1];
                scene.Text(cx, cy - 13, RoundedOverlap(comparison.Overlap), narrow ? 12 : 14, "middle", Ink, bold: true);
                scene.TagLast("", "centre-overlap", comparison.Overlap?.ToString("R", CultureInfo.InvariantCulture) ?? "", comparison.Reference.Id);
                scene.TagLastAttribute("data-plot-profile", p.ToString(CultureInfo.InvariantCulture));
                scene.Text(cx, cy - 1, "overlap with", narrow ? 6 : 7, "middle", Muted);
                scene.Text(cx, cy + 8, "FamilyQuant", narrow ? 6 : 7, "middle", Muted);
                scene.Text(cx, cy + 23, RoundedRho(comparison), narrow ? 6 : 7, "middle", Ink);
                scene.TagLast("", "centre-rho", comparison.Rho?.ToString("R", CultureInfo.InvariantCulture) ?? "", comparison.Reference.Id);
                scene.TagLastAttribute("data-plot-profile", p.ToString(CultureInfo.InvariantCulture));
            }
        }

        double x0 = narrow ? 72 : 145, x1 = narrow ? 159 : 349;
        double[] valueColumns = narrow ? new[] { 184d, 209d, 235d } : new[] { 393d, 434d, 478d };
        double max = profiles.SelectMany(p => p.Values).Select(v => v.Percent).DefaultIfEmpty(0).Max();
        foreach (var value in profiles[0].Values)
            if (spreads.TryGetValue(value.Key, out var spread)) max = Math.Max(max, value.Percent + spread.SampleSdPercent);
        double axisMax = (Math.Floor(max / 10) + 1) * 10;
        double X(double value) => x0 + value / axisMax * (x1 - x0);
        scene.Text(15, plotTop - (narrow ? 83 : 53), "B", narrow ? 11 : 13, fill: Ink, bold: true);
        // The key sits directly above the rows. It describes geometry only; values are in the cells.
        string[] keyNames = profiles.Select((profile, index) => index == 0 ? "FamilyQuant" : profile.Name).ToArray();
        for (int p = 0; p < profiles.Count; p++)
        {
            double x = narrow ? x1 - 100 : x0 + 17 + p * 105;
            double y = narrow ? plotTop - 80 + p * 12 : plotTop - 35;
            if (p == 0) scene.Circle(x, y, 2.5, Ink);
            else if (p == 1) scene.Path("M " + N(x) + " " + N(y - 3.3) + " L " + N(x + 3.3) + " " + N(y)
                + " L " + N(x) + " " + N(y + 3.3) + " L " + N(x - 3.3) + " " + N(y) + " Z", Paper, Ink, .8);
            else scene.Path("M " + N(x - 2.7) + " " + N(y - 2.7) + " h 5.4 v 5.4 h -5.4 Z", Paper, Ink, .8);
            scene.TagLastAttribute("data-legend-profile", p.ToString(CultureInfo.InvariantCulture));
            string keyName = keyNames[p].Length > (narrow ? 18 : 20) ? keyNames[p][..(narrow ? 17 : 19)] + "…" : keyNames[p];
            scene.Text(x + 7, y + 2.5, keyName, narrow ? 6 : 7, fill: Ink);
        }
        for (int tick = 0; tick <= (int)(axisMax / 10); tick++)
        {
            double value = tick * 10, x = X(value);
            scene.Line(x, plotTop - 11, x, plotBottom + 4, FamilyColours.PublicationGrid, .45);
            scene.Text(x, plotBottom + 18, value.ToString("F0", CultureInfo.InvariantCulture), narrow ? 6 : 7, "middle", Muted);
            scene.TagLastAttribute("data-axis-value", N(value));
            sourceRows.Add(new[] { "axis", "Axis tick", "Rescaled share", "", "Tick", N(value), "", "", "", "", "" });
        }
        var marked = new HashSet<string>(StringComparer.Ordinal);
        foreach (var variant in variants)
        {
            var original = comparisons.Single(c => c.Reference.Id == variant.Reference.SourceReferenceId);
            foreach (var row in original.Reference.Rows)
            {
                string? mapped = variant.Reference.Rows.Single(r => r.Label == row.Label).FamilyKey;
                if (mapped == row.FamilyKey) continue;
                if (row.FamilyKey != null) marked.Add(row.FamilyKey);
                if (mapped != null) marked.Add(mapped);
            }
        }
        string Lighter(string colour)
        {
            byte Mix(int offset) => (byte)Math.Round(int.Parse(colour.Substring(offset, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture) * .55 + 255 * .45);
            return "#" + Mix(1).ToString("X2", CultureInfo.InvariantCulture) + Mix(3).ToString("X2", CultureInfo.InvariantCulture)
                + Mix(5).ToString("X2", CultureInfo.InvariantCulture);
        }
        for (int column = 0; column < profiles.Count; column++)
            scene.Text(valueColumns[column], plotTop - 17, column == 0 ? "FQ" : column == 1 ? "A" : "B", narrow ? 6 : 7, "end", Muted);
        for (int i = 0; i < count; i++)
        {
            var family = profiles[0].Values[i]; double y = plotTop + i * rowHeight;
            string label = family.Label;
            int limit = narrow ? 12 : 28;
            if (label.Length > limit) label = family.Key.StartsWith("panel:", StringComparison.Ordinal)
                ? family.Key[6..] : label[..(limit - 1)] + "…";
            scene.Text(x0 - 3, y + 2.5, label + (marked.Contains(family.Key) ? "†" : ""), narrow ? 6 : 8, "end", Ink);
            scene.TagLast(family.Key, family.Label, N(family.Percent), "0");
            double[] values = profiles.Select(profile => profile.Values[i].Percent).ToArray();
            double[] ys = new double[profiles.Count];
            for (int p = 0; p < profiles.Count; p++)
            {
                int[] equal = Enumerable.Range(0, profiles.Count).Where(other => Math.Abs(values[other] - values[p]) < 1e-8).ToArray();
                int rank = Array.IndexOf(equal, p);
                ys[p] = y + (equal.Length == 1 ? 0 : (rank / (double)(equal.Length - 1) - .5) * .4 * rowHeight);
            }
            // Draw the range before any markers, then the whisker, then white-backed reference
            // shapes, and finally the solid FamilyQuant circle. Symmetric offsets reveal ties.
            scene.Line(X(values.Min()), y, X(values.Max()), y, Colour(family.Key), 1);
            Tag(family, 0, "range", y);
            if (spreads.TryGetValue(family.Key, out var spread))
            {
                double left = family.Percent - spread.SampleSdPercent, right = family.Percent + spread.SampleSdPercent;
                scene.Line(X(left), ys[0], X(right), ys[0], Ink, .65); Tag(family, 0, "whisker", ys[0]);
                scene.TagLastAttribute("data-whisker-low", N(left)); scene.TagLastAttribute("data-whisker-high", N(right));
                scene.Line(X(left), ys[0] - 2.4, X(left), ys[0] + 2.4, Ink, .65);
                scene.Line(X(right), ys[0] - 2.4, X(right), ys[0] + 2.4, Ink, .65);
            }
            for (int p = 1; p < profiles.Count; p++)
            {
                double x = X(values[p]), py = ys[p]; string colour = Colour(family.Key);
                if (p == 1) scene.Path("M " + N(x) + " " + N(py - 4) + " L " + N(x + 4) + " " + N(py)
                    + " L " + N(x) + " " + N(py + 4) + " L " + N(x - 4) + " " + N(py) + " Z", Paper, colour, 1.1);
                else scene.Path("M " + N(x - 3.4) + " " + N(py - 3.4) + " h 6.8 v 6.8 h -6.8 Z", Paper, colour, 1.1);
                Tag(profiles[p].Values[i], p, "reference-" + p.ToString(CultureInfo.InvariantCulture), py);
            }
            int variantIndex = 0;
            foreach (var variant in variants)
            {
                var owner = comparisons.Select((c, index) => (c, index)).Single(item => item.c.Reference.Id == variant.Reference.SourceReferenceId);
                var sums = variant.Reference.Rows.Where(row => row.FamilyKey != null && row.Percent.HasValue)
                    .GroupBy(row => row.FamilyKey!, StringComparer.Ordinal).ToDictionary(group => group.Key,
                        group => group.Sum(row => row.Percent!.Value), StringComparer.Ordinal);
                double total = common.Sum(key => sums.GetValueOrDefault(key));
                if (total <= 0 || sums.GetValueOrDefault(family.Key) <= 0) { variantIndex++; continue; }
                double percent = 100 * sums[family.Key] / total;
                int profileIndex = profiles.Count + variantIndex;
                var variantProfile = new ReferencePlotProfile(variant.Reference.Name, variant.Reference.BasisNote, Array.Empty<ReferencePlotValue>());
                var variantValue = new ReferencePlotValue(family.Key, family.Label, percent);
                Input(profileIndex, variantProfile, variantValue);
                double x = X(percent), py = y + (.24 + variantIndex * .10) * rowHeight, r = 2.7;
                if (owner.index == 0) scene.Path("M " + N(x) + " " + N(py - r) + " L " + N(x + r) + " " + N(py)
                    + " L " + N(x) + " " + N(py + r) + " L " + N(x - r) + " " + N(py) + " Z", Paper, Lighter(Colour(family.Key)), .9);
                else scene.Path("M " + N(x - r) + " " + N(py - r) + " h " + N(2 * r) + " v " + N(2 * r)
                    + " h " + N(-2 * r) + " Z", Paper, Lighter(Colour(family.Key)), .9);
                Tag(variantValue, profileIndex, "variant-" + owner.index.ToString(CultureInfo.InvariantCulture), py);
                variantIndex++;
            }
            scene.Circle(X(values[0]), ys[0], 3.4, Colour(family.Key));
            Tag(family, 0, "familyquant", ys[0]);
            for (int p = 0; p < profiles.Count; p++)
            {
                scene.Text(valueColumns[p], y + 2.5, OneDecimal(values[p]), narrow ? 6 : 7, "end", Muted);
                scene.TagLast(family.Key, family.Label, N(values[p]), p.ToString(CultureInfo.InvariantCulture));
                scene.TagLastAttribute("data-plot-role", "value-column");
            }
        }
        scene.Text((x0 + x1) / 2, plotBottom + 34, "Share of common-family signal (%)", narrow ? 6 : 8, "middle", Ink);
        string caption = "Panel A shows the FamilyQuant mean profile and the named published compositions, each rescaled over families present in every displayed profile. "
            + "Panel B orders those families by FamilyQuant share. Filled circles show FamilyQuant, hollow diamonds and squares show the published references; smaller pale hollow symbols show mapping variants. "
            + "Points: mean of per-run shares, rescaled to the common families; whiskers: +- 1 SD of the per-run rescaled shares (n runs), centred on the point. "
            + (runCount > 0 ? "Complete runs for whiskers: " + runCount.ToString(CultureInfo.InvariantCulture) + ". " : "Whiskers are unavailable because complete per-run shares were not supplied for this figure. ")
            + "Pairwise overlap and Spearman rho in donut centres use each reference's own positive common-family set; the figures in the tables retain full precision. "
            + "A dagger marks a family whose raw row mapping changes in a named variant. Missing variant markers represent excluded families, not zero. "
            + string.Join(" ", comparisons.Select(c => c.Reference.Name + ": " + c.Reference.Citation + "; basis: " + c.Reference.BasisNote + "."))
            + (variants.Count == 0 ? "" : " Mapping variants: " + string.Join(" ", variants.Select(v => v.Reference.Name + ": " + v.Reference.BasisNote + ".")));
        string reportCaption = "Panel A compares the FamilyQuant run-mean profile with the named published compositions. Donut centres show pairwise overlap and Spearman rho with n. "
            + "Panel B shows common-family shares, one-decimal values and mapping variants. Whiskers are +- 1 SD of per-run rescaled shares, centred on the FamilyQuant headline point. "
            + "Full citations, bases, exclusions and variant reasons are in the comparison tables and the publication caption file.";
        return new(id, scene, new ReportTable(id, "Comparison figure native profiles", header, sourceRows, reportCaption)
            { SupplementOnly = true }, profiles, comparisons, variants, caption);
    }

    public static PublicationFigureFiles Write(ReferenceComparisonDrawing drawing, string basename, int dpi = 300)
    {
        var files = PublicationFigureWriter.Write(drawing.Scene, basename, dpi);
        string folder = Path.GetDirectoryName(files.Svg)!;
        string caption = Path.Combine(folder, "caption.txt");
        if (File.Exists(caption)) caption = basename + ".caption.txt";
        File.WriteAllText(caption, drawing.Caption, new UTF8Encoding(false));
        return files;
    }
}
