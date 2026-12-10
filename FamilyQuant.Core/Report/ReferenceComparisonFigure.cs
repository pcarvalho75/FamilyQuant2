using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace FamilyQuant.Report;

public sealed record ReferenceComparisonDrawing(string Id, PublicationFigure Scene, ReportTable Inputs,
    IReadOnlyList<ReferencePlotProfile> Profiles, IReadOnlyList<ReferenceComparisonResult> Comparisons);

/// <summary>Native publication scene: aligned donuts and a joined dot plot. All analysis is
/// supplied by ReferenceComparisonStudy; this class only positions and labels the results.</summary>
public static class ReferenceComparisonFigure
{
    public const string Prefix = "reference-figure:";
    public static IReadOnlyList<ReferenceComparisonDrawing> All(IReadOnlyList<ReferenceComparisonResult> results, FamilyColours colours)
    {
        var groups = results.GroupBy(r => r.Reference.SourceReferenceId ?? r.Reference.Id, StringComparer.Ordinal).ToArray();
        var drawings = new List<ReferenceComparisonDrawing>();
        if (groups.Length == 1)
            foreach (var result in groups[0]) drawings.Add(Build(new[] { result }, colours));
        else
            for (int i = 0; i < groups.Length; i++)
                for (int j = i + 1; j < groups.Length; j++)
                    foreach (var a in groups[i]) foreach (var b in groups[j])
                        if (a.Reference.NormalizeTo == b.Reference.NormalizeTo) drawings.Add(Build(new[] { a, b }, colours));
        // Different bases cannot share a FamilyQuant profile; retain their individual figures.
        foreach (var result in results.Where(r => !drawings.Any(d => d.Comparisons.Contains(r)))) drawings.Add(Build(new[] { result }, colours));
        return drawings;
    }

    public static ReferenceComparisonDrawing Build(IReadOnlyList<ReferenceComparisonResult> comparisons, FamilyColours colours,
        PublicationSize size = PublicationSize.DoubleColumn)
    {
        var profiles = ReferenceComparisonStudy.PlotProfiles(comparisons);
        int count = profiles[0].Values.Count;
        bool narrow = size == PublicationSize.SingleColumn;
        double width = (narrow ? 85 : 175) * 72 / 25.4, rowHeight = narrow ? 27 : 22;
        double plotTop = narrow ? 209 : 220;
        double plotBottom = plotTop + Math.Max(1, count) * rowHeight;
        string[] Wrap(string text, int limit)
        {
            var lines = new List<string>();
            while (text.Length > limit)
            {
                int end = text.LastIndexOf(' ', limit); if (end < 1) end = limit;
                lines.Add(text[..end]); text = text[end..].TrimStart();
            }
            if (text.Length > 0) lines.Add(text); return lines.ToArray();
        }
        int captionWidth = narrow ? 45 : 102;
        var captionLines = comparisons.Select((c, i) => new[] { "Reference " + (i + 1) + ": " + c.Reference.Name,
            "Basis: " + c.Reference.BasisNote, "Citation: " + c.Reference.Citation,
            "Overlap " + ReportReferenceComparison.Number(c.Overlap) + "%; rho " + (c.Rho.HasValue ? ReportReferenceComparison.Number(c.Rho) : c.RhoStatus) + "; n = " + c.N }
            .SelectMany((line, index) => Wrap(line, captionWidth).Select(text => (Text: text, Metric: index == 3))).ToArray()).ToArray();
        double height = plotBottom + 114 + captionLines.Sum(lines => lines.Length * 11 + 10);
        var scene = new PublicationFigure(size, height * 25.4 / 72, "Published composition comparison");
        string id = Prefix + string.Join("+", comparisons.Select(r => r.Reference.Id));
        var inputRows = new List<IReadOnlyList<string>>();
        string N(double v) => PublicationFigure.N(v);
        string Short(double v) => HtmlReportPayloadBuilder.FormatShortNumber(v);
        string Colour(string key) => colours.Get(key);
        void Tag(ReferencePlotValue f, string value, int profile) => scene.TagLast(f.Key, f.Label, value, profile.ToString(CultureInfo.InvariantCulture));
        double radius = narrow ? 26 : 43, inner = radius * .66, cy = narrow ? 93 : 105;
        for (int p = 0; p < profiles.Count; p++)
        {
            var profile = profiles[p]; double cx = (p + .5) * width / profiles.Count;
            string shortName = p == 0 ? "FamilyQuant" : "Reference " + p.ToString(CultureInfo.InvariantCulture);
            scene.Text(cx, 18, shortName, narrow ? 8 : 10, "middle", bold: true);
            scene.Text(cx, 32, p == 0 ? "Mean of per-run shares" : "Published composition", 7, "middle");
            double angle = -Math.PI / 2;
            foreach (var f in profile.Values)
            {
                inputRows.Add(new[] { p.ToString(CultureInfo.InvariantCulture), profile.Name, profile.Basis, f.Key, f.Label, f.Percent.ToString("R", CultureInfo.InvariantCulture), Colour(f.Key) });
                double sweep = f.Percent / 100 * 2 * Math.PI, end = angle + sweep;
                // A full circle is split into two arcs so a one-family intersection remains visible.
                double mid = angle + sweep / 2;
                string Point(double r, double a) => N(cx + r * Math.Cos(a)) + " " + N(cy + r * Math.Sin(a));
                string path = "M " + Point(radius, angle) + " A " + N(radius) + " " + N(radius) + " 0 0 1 " + Point(radius, mid)
                    + " A " + N(radius) + " " + N(radius) + " 0 0 1 " + Point(radius, end) + " L " + Point(inner, end)
                    + " A " + N(inner) + " " + N(inner) + " 0 0 0 " + Point(inner, mid)
                    + " A " + N(inner) + " " + N(inner) + " 0 0 0 " + Point(inner, angle) + " Z";
                scene.Path(path, Colour(f.Key), FamilyColours.PublicationPaper, 1.5); Tag(f, f.Percent.ToString("R", CultureInfo.InvariantCulture), p);
                string label = f.Key.StartsWith("panel:", StringComparison.Ordinal) ? f.Key[6..] : f.Label;
                if (!narrow && f.Percent >= 14 && label.Length <= 18)
                {
                    double labelRadius = radius + 10, lx = cx + labelRadius * Math.Cos(mid), ly = cy + labelRadius * Math.Sin(mid);
                    string anchor = Math.Cos(mid) < -.25 ? "end" : Math.Cos(mid) > .25 ? "start" : "middle";
                    scene.Text(lx, ly - 2, label, 7, anchor); Tag(f, f.Percent.ToString("R", CultureInfo.InvariantCulture), p);
                    scene.Text(lx, ly + 8, Short(f.Percent) + "%", 7, anchor); Tag(f, f.Percent.ToString("R", CultureInfo.InvariantCulture), p);
                }
                angle = end;
            }
            scene.Text(cx, cy, count > 0 ? "100%" : "No common", 9, "middle", bold: true); scene.TagLast("", "centre-value", "", p.ToString(CultureInfo.InvariantCulture));
            scene.Text(cx, cy + 12, "rescaled", 7, "middle"); scene.TagLast("", "centre-label", "", p.ToString(CultureInfo.InvariantCulture));
        }
        scene.Text(18, 178, narrow ? "Common families, rescaled to 100%" : "Common families; each displayed profile sums to 100%", 8, bold: true);
        double x0 = narrow ? 94 : 153, x1 = width - 25;
        double max = profiles.SelectMany(p => p.Values).Select(f => f.Percent).DefaultIfEmpty(0).Max();
        double axisMax = Math.Max(10, Math.Ceiling(max / 10) * 10);
        for (int tick = 0; tick <= 4; tick++)
        {
            double value = tick * axisMax / 4, x = x0 + tick * (x1 - x0) / 4;
            scene.Line(x, plotTop - 12, x, plotBottom + 4, FamilyColours.PublicationGrid, .5);
            scene.Text(x, plotBottom + 18, Short(value), 7, "middle");
        }
        for (int i = 0; i < count; i++)
        {
            var family = profiles[0].Values[i]; double y = plotTop + i * rowHeight;
            string label = family.Label;
            if (label.Length > (narrow ? 17 : 28)) label = family.Key.StartsWith("panel:", StringComparison.Ordinal) ? family.Key[6..] : label[..(narrow ? 17 : 28)] + "...";
            scene.Text(18, y + 3, label, 8); Tag(family, "", 0);
            double[] values = profiles.Select(p => p.Values[i].Percent).ToArray();
            double X(double v) => x0 + v / axisMax * (x1 - x0);
            scene.Line(X(values.Min()), y, X(values.Max()), y, Colour(family.Key), 1); Tag(family, "", 0);
            for (int p = 0; p < profiles.Count; p++)
            {
                double x = X(values[p]); string colour = Colour(family.Key);
                if (p == 0) scene.Circle(x, y, 3.4, colour);
                else if (p == 1) scene.Path("M " + N(x) + " " + N(y - 4) + " L " + N(x + 4) + " " + N(y) + " L " + N(x) + " " + N(y + 4) + " L " + N(x - 4) + " " + N(y) + " Z", "none", colour, 1);
                else scene.Path("M " + N(x - 3.2) + " " + N(y - 3.2) + " h 6.4 v 6.4 h -6.4 Z", "none", colour, 1);
                Tag(family, values[p].ToString("R", CultureInfo.InvariantCulture), p);
            }
        }
        scene.Text((x0 + x1) / 2, plotBottom + 33, "Rescaled share (%)", 8, "middle");
        double baseline = plotBottom + 52;
        foreach (string line in Wrap("Filled circle: FamilyQuant; hollow diamond: Reference 1; hollow square: Reference 2", captionWidth))
        { scene.Text(18, baseline, line, 7); baseline += 11; }
        foreach (string line in Wrap("Figure uses families present in every shown profile. Pairwise metrics below retain their own n.", captionWidth))
        { scene.Text(18, baseline, line, 7); baseline += 11; }
        for (int p = 0; p < comparisons.Count; p++)
        {
            baseline += 10;
            for (int line = 0; line < captionLines[p].Length; line++)
            {
                scene.Text(18, baseline, captionLines[p][line].Text, line == 0 ? 8 : 7, bold: line == 0);
                if (captionLines[p][line].Metric) scene.TagLast("", "pairwise-metrics", "", comparisons[p].Reference.Id);
                baseline += 11;
            }
        }
        return new(id, scene, new ReportTable(id, "Comparison figure native profiles", new[] { "Profile index", "Profile", "Basis", "Family key", "Family", "Percent", "Colour" }, inputRows,
            "Rescaled intersection of every displayed profile, from native per-run headline means and unmodified reference percentages. "
            + string.Join(" ", comparisons.Select(c => c.Reference.Name + ": " + c.Reference.Citation + "; " + c.Reference.BasisNote))) { SupplementOnly = true }, profiles, comparisons);
    }
}
