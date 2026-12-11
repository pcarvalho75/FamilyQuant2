using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace FamilyQuant.Report;

public sealed record ReferenceComparisonDrawing(string Id, PublicationFigure Scene, ReportTable Inputs, ReportTable ThreeProfileTable,
    IReadOnlyList<ReferencePlotProfile> Profiles, IReadOnlyList<ReferenceComparisonResult> Comparisons,
    IReadOnlyList<ReferenceComparisonResult> Variants, string Caption);

/// <summary>Native publication scene. ReferenceComparisonStudy supplies every comparison and
/// run statistic; this class only places the exact values, their symbols and source rows.</summary>
public static class ReferenceComparisonFigure
{
    public const string Prefix = "reference-figure:";
    public const string ThreeProfilePrefix = "three-profile-comparison:";
    private const string Ink = FamilyColours.PublicationInk;
    private const string Muted = FamilyColours.PublicationMuted;
    private const string Paper = FamilyColours.PublicationPaper;

    public static IReadOnlyList<ReferenceComparisonDrawing> All(IReadOnlyList<ReferenceComparisonResult> results,
        FamilyColours colours, FamilyClusterFile? project = null, QuantManifest? manifest = null, bool allVariants = false)
    {
        var groups = results.GroupBy(r => r.Reference.SourceReferenceId ?? r.Reference.Id, StringComparer.Ordinal).ToArray();
        var drawings = new List<ReferenceComparisonDrawing>();
        if (groups.Length == 1)
            drawings.Add(Build(new[] { groups[0].First() }, colours, project: project, manifest: manifest,
                variants: groups[0].Skip(1).ToArray(), allVariants: allVariants));
        else
            for (int i = 0; i < groups.Length; i++)
                for (int j = i + 1; j < groups.Length; j++)
                {
                    var first = groups[i].First(); var second = groups[j].First();
                    if (first.Reference.NormalizeTo != second.Reference.NormalizeTo) continue;
                    drawings.Add(Build(new[] { first, second }, colours, project: project, manifest: manifest,
                        variants: groups[i].Skip(1).Concat(groups[j].Skip(1)).ToArray(), allVariants: allVariants));
                }
        // A reference on a different base still receives its own figure.
        foreach (var group in groups.Where(g => !drawings.Any(d => d.Comparisons.Any(c => c.Reference.Id == g.First().Reference.Id))))
            drawings.Add(Build(new[] { group.First() }, colours, project: project, manifest: manifest, variants: group.Skip(1).ToArray(), allVariants: allVariants));
        return drawings;
    }

    public static ReferenceComparisonDrawing Build(IReadOnlyList<ReferenceComparisonResult> comparisons, FamilyColours colours,
        PublicationSize size = PublicationSize.DoubleColumn, FamilyClusterFile? project = null, QuantManifest? manifest = null,
        IReadOnlyList<ReferenceComparisonResult>? variants = null, bool allVariants = false)
    {
        var profiles = ReferenceComparisonStudy.PlotProfiles(comparisons);
        variants ??= Array.Empty<ReferenceComparisonResult>();
        var variantPlots = ReferenceComparisonStudy.PlotVariants(comparisons, variants);
        var defaultMaps = profiles.Select(profile => profile.Values.ToDictionary(value => value.Key, StringComparer.Ordinal)).ToArray();
        var variantMaps = variantPlots.Select(plot => plot.Profiles[plot.ReplacedProfileIndex].Values
            .ToDictionary(value => value.Key, StringComparer.Ordinal)).ToArray();
        var nativeLabels = comparisons.Concat(variants).SelectMany(comparison => comparison.Families)
            .GroupBy(family => family.Key, StringComparer.Ordinal).ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);
        bool SameComparison(ReferenceComparisonResult left, ReferenceComparisonResult right) => left.N == right.N
            && left.Overlap == right.Overlap && left.Rho == right.Rho && left.RhoStatus == right.RhoStatus
            && left.Families.OrderBy(f => f.Key, StringComparer.Ordinal).Select(f => (f.Key, f.FamilyQuantPercent, f.ReferencePercent))
                .SequenceEqual(right.Families.OrderBy(f => f.Key, StringComparer.Ordinal).Select(f => (f.Key, f.FamilyQuantPercent, f.ReferencePercent)));
        var unchangedVariants = variantPlots.Select((plot, index) => (plot, index)).Where(item => SameComparison(item.plot.Variant,
            comparisons.Single(c => c.Reference.Id == item.plot.Variant.Reference.SourceReferenceId))).Select(item => item.index).ToHashSet();
        int drawnVariantCount = variantPlots.Count - unchangedVariants.Count;
        var commonKeys = profiles[0].Values.Select(value => value.Key).ToHashSet(StringComparer.Ordinal);
        string ShortFamily(string key) => key.StartsWith("panel:", StringComparison.Ordinal) ? key[6..]
            : nativeLabels.TryGetValue(key, out var family) ? family.Label : key;
        string[] AddedFamilies(ReferenceComparisonResult comparison) => comparison.Families.Where(f => !commonKeys.Contains(f.Key))
            .Select(f => ShortFamily(f.Key)).Order(StringComparer.Ordinal).ToArray();
        string commonScope = profiles.Count == 3 ? "all three" : "both profiles";
        string[] allRowKeys = profiles[0].Values.Select(value => value.Key)
            .Concat(variantPlots.SelectMany(plot => plot.Profiles[0].Values.Select(value => value.Key)))
            .Distinct(StringComparer.Ordinal).OrderByDescending(key => nativeLabels[key].HeadlinePercent)
            .ThenBy(key => key, StringComparer.Ordinal).ToArray();
        string[] rowKeys = allVariants ? allRowKeys : allRowKeys.Where(key => defaultMaps[0].ContainsKey(key)).ToArray();
        var displayColours = DisplayColours(allRowKeys, colours);
        bool narrow = size == PublicationSize.SingleColumn;
        int count = rowKeys.Length;
        double width = (narrow ? 85 : 175) * 72 / 25.4;
        double rowHeight = 22;
        double plotTop = narrow ? 640 : 320;
        double plotBottom = plotTop + Math.Max(1, count) * rowHeight;
        var scene = new PublicationFigure(size, (plotBottom + 53) * 25.4 / 72,
            "Published composition comparison: " + string.Join(" / ", comparisons.Select(comparison => comparison.Reference.Name)));
        double panelABottom = 0;
        string id = Prefix + string.Join("+", comparisons.Select(r => r.Reference.Id));
        var sourceProfiles = profiles.Concat(variantPlots.Select(plot => plot.Profiles[plot.ReplacedProfileIndex])).ToArray();
        scene.RegisterStudy("profiles", sourceProfiles);
        scene.RegisterStudy("pairwise", comparisons);
        scene.RegisterStudy("common_families", new { Count = profiles[0].Values.Count });
        scene.RegisterStudy("figure_view", new { AllVariants = allVariants });
        IReadOnlyDictionary<string, ReferencePlotSpread> sourceSpreads = new Dictionary<string, ReferencePlotSpread>();
        string N(double value) => PublicationFigure.N(value);
        string Colour(string key) => displayColours[key];
        string OneDecimal(double value) => value.ToString("F1", CultureInfo.InvariantCulture);
        string RoundedOverlap(double? value) => value.HasValue
            ? value.Value.ToString("F0", CultureInfo.InvariantCulture) + "%" : "unavailable";
        string RoundedRho(ReferenceComparisonResult result) => result.Rho.HasValue
            ? "ρ = " + result.Rho.Value.ToString("F2", CultureInfo.InvariantCulture) + ", n = " + result.N.ToString(CultureInfo.InvariantCulture)
            : "ρ " + result.RhoStatus + ", n = " + result.N.ToString(CultureInfo.InvariantCulture);
        void Tag(ReferencePlotValue value, int profile, string role, double? y = null, string panel = "B")
        {
            scene.TagLast(value.Key, value.Label, value.Percent.ToString("R", CultureInfo.InvariantCulture), profile.ToString(CultureInfo.InvariantCulture));
            if (panel == "B" && role != "family-label") scene.TagLastAttribute("data-plot-role", role);
            if (y.HasValue) scene.TagLastAttribute("data-plot-y", N(y.Value));
            sourceSpreads.TryGetValue(value.Key, out var sourceSpread);
            scene.SourceLast(new(panel, sourceProfiles[profile].Name, value.Key, value.Percent, "%", "profiles",
                "[" + profile + "].Values[Key=" + value.Key + "].Percent",
                Error: profile == 0 ? sourceSpread?.SampleSdPercent : null, N: profile == 0 ? sourceSpread?.Runs : null,
                ErrorKind: profile == 0 && sourceSpread != null ? "sample SD" : "",
                ErrorLow: profile == 0 && sourceSpread != null ? Math.Max(0, value.Percent - sourceSpread.SampleSdPercent) : null,
                ErrorHigh: profile == 0 && sourceSpread != null ? value.Percent + sourceSpread.SampleSdPercent : null));
        }
        void Marker(ReferencePlotValue value, int profile, string role, double x, double y, double extent)
        {
            Tag(value, profile, role, y);
            scene.TagLastAttribute("data-marker-x", N(x)); scene.TagLastAttribute("data-marker-y", N(y));
            scene.TagLastAttribute("data-marker-extent", N(extent));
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
        string ShortCitation(ReferenceComposition reference)
        {
            string citation = Regex.IsMatch(reference.Name, @"\bet\s+al\.?\s*,?\s*\(?(?:19|20)\d{2}", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)
                ? reference.Name : reference.Citation;
            string trimmed = citation.Trim();
            var year = Regex.Match(trimmed, @"\b(?:19|20)\d{2}\b", RegexOptions.CultureInvariant);
            if (!year.Success) return trimmed;
            string before = trimmed[..year.Index].Trim(' ', ',', ';', '(', ')');
            var etAl = Regex.Match(before, @"\bet\s+al\.?", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            int at = etAl.Success ? etAl.Index : -1;
            bool multiple = at >= 0 || before.Contains(',') || before.Contains(';') || before.Contains(" and ", StringComparison.OrdinalIgnoreCase);
            string author = (at >= 0 ? before[..at] : before).Split(new[] { ',', ';' }, 2)[0].Trim();
            author = Regex.Replace(author, @"\s+(?:[A-Z]{1,4}\.?|(?:[A-Z]\.){1,4})$", "", RegexOptions.CultureInvariant).TrimEnd('.', ' ');
            return author + (multiple ? " et al." : "") + " " + year.Value;
        }
        string FigureTitle(ReferenceComposition reference)
        {
            if (!string.IsNullOrWhiteSpace(reference.FigureTitle)) return reference.FigureTitle.Trim();
            string firstClause = reference.Name.Split(new[] { ',', ';', '/' }, 2)[0].Trim();
            string[] words = firstClause.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            string fallback = string.Join(" ", words.Take(2));
            return fallback.Length <= 28 ? fallback : words.FirstOrDefault() ?? "Reference";
        }
        string FigureSubtitle(ReferenceComposition reference)
        {
            if (!string.IsNullOrWhiteSpace(reference.FigureSubtitle)) return reference.FigureSubtitle.Trim();
            string basis = reference.BasisNote.Split(';', 2)[0].Trim();
            if (basis.Length == 0) return "Published composition";
            if (basis.Length <= 38) return basis;
            string[] words = basis.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            string text = "";
            foreach (string word in words)
                if (text.Length + word.Length + (text.Length == 0 ? 0 : 1) <= 38) text += (text.Length == 0 ? "" : " ") + word;
                else break;
            return text.Length > 0 ? text : "Published composition";
        }

        IReadOnlyList<string> common = profiles[0].Values.Select(value => value.Key).ToArray();
        var spreads = project != null && manifest != null
            ? ReferenceComparisonStudy.RunSpread(project, manifest, common, comparisons[0].Reference.NormalizeTo)
            : new Dictionary<string, ReferencePlotSpread>(StringComparer.Ordinal);
        int runCount = spreads.Values.FirstOrDefault()?.Runs ?? 0;
        sourceSpreads = spreads;
        scene.RegisterStudy("run_spread", spreads);
        var sourceRows = new List<IReadOnlyList<string>>();
        var header = new[] { "Profile index", "Profile", "Basis", "Family key", "Family", "Percent", "Colour",
            "Whisker low", "Whisker high", "Whisker SD", "Run count", "Status", "Whisker lower plotted" };
        void Input(int index, ReferencePlotProfile profile, ReferencePlotValue value, double? low = null,
            double? high = null, ReferencePlotSpread? spread = null) => sourceRows.Add(new[]
        {
            index.ToString(CultureInfo.InvariantCulture), profile.Name, profile.Basis, value.Key, value.Label,
            N(value.Percent), Colour(value.Key), low.HasValue ? N(low.Value) : "", high.HasValue ? N(high.Value) : "",
            spread == null ? "" : N(spread.SampleSdPercent), spread?.Runs.ToString(CultureInfo.InvariantCulture) ?? "", "Compared",
            low.HasValue ? N(Math.Max(0, low.Value)) : "",
        });
        for (int p = 0; p < profiles.Count; p++)
        {
            foreach (var value in profiles[p].Values)
            {
                spreads.TryGetValue(value.Key, out var spread);
                Input(p, profiles[p], value, p == 0 && spread != null ? value.Percent - spread.SampleSdPercent : null,
                    p == 0 && spread != null ? value.Percent + spread.SampleSdPercent : null, p == 0 ? spread : null);
            }
        }
        for (int variantIndex = 0; variantIndex < variantPlots.Count; variantIndex++)
        {
            var plot = variantPlots[variantIndex];
            foreach (var value in plot.Profiles[plot.ReplacedProfileIndex].Values)
                Input(profiles.Count + variantIndex, plot.Profiles[plot.ReplacedProfileIndex], value);
        }

        var calloutKeys = new HashSet<string>(profiles.SelectMany(profile => profile.Values)
            .Where(value => value.Percent >= 5).Select(value => value.Key), StringComparer.Ordinal);
        scene.Text(15, 24, "A", narrow ? 11 : 13, fill: Ink, bold: true);
        double radius = narrow ? 41 : 49, inner = narrow ? 32 : 38;
        for (int p = 0; p < profiles.Count; p++)
        {
            double cx = narrow ? width / 2 : (p + .5) * width / profiles.Count;
            double cy = narrow ? 112 + p * 170 : 126;
            panelABottom = Math.Max(panelABottom, cy + radius);
            string title = p == 0 ? "FamilyQuant" : FigureTitle(comparisons[p - 1].Reference);
            string subtitle = p == 0 ? "Rescaled to the " + profiles[0].Values.Count.ToString(CultureInfo.InvariantCulture) + " families common to " + commonScope : FigureSubtitle(comparisons[p - 1].Reference);
            string citation = p == 0 ? "" : ShortCitation(comparisons[p - 1].Reference);
            double titleTop = narrow ? 35 + p * 170 : 24;
            scene.Text(cx, titleTop, title, narrow ? 8 : 10, "middle", Ink, bold: true);
            scene.TagLastAttribute("data-reference-name", title);
            scene.Text(cx, titleTop + 15, subtitle, narrow ? 6 : 7, "middle", Muted);
            scene.TagLastAttribute("data-method-subtitle", subtitle);
            if (p == 0) scene.SourceLast(new("A", "FamilyQuant", "common families", profiles[0].Values.Count, "families", "common_families", "Count"));
            if (p > 0)
            {
                scene.Text(cx, titleTop + 26, citation, narrow ? 6 : 7, "middle", Muted);
                scene.TagLastAttribute("data-citation", comparisons[p - 1].Reference.Citation);
            }
            double angle = -Math.PI / 2;
            var callouts = new List<(ReferencePlotValue Value, double Angle, int Side, double Natural)>();
            foreach (var value in profiles[p].Values)
            {
                double sweep = value.Percent / 100 * 2 * Math.PI, end = angle + sweep, mid = angle + sweep / 2;
                string Point(double r, double a) => N(cx + r * Math.Cos(a)) + " " + N(cy + r * Math.Sin(a));
                string path = "M " + Point(radius, angle) + " A " + N(radius) + " " + N(radius) + " 0 0 1 " + Point(radius, mid)
                    + " A " + N(radius) + " " + N(radius) + " 0 0 1 " + Point(radius, end) + " L " + Point(inner, end)
                    + " A " + N(inner) + " " + N(inner) + " 0 0 0 " + Point(inner, mid)
                    + " A " + N(inner) + " " + N(inner) + " 0 0 0 " + Point(inner, angle) + " Z";
                scene.Path(path, Colour(value.Key), Paper, 1.5);
                Tag(value, p, "donut", panel: "A");
                if (calloutKeys.Contains(value.Key)) callouts.Add((value, mid, Math.Cos(mid) < 0 ? -1 : 1, cy + (radius + 1) * Math.Sin(mid)));
                angle = end;
            }
            foreach (int side in new[] { -1, 1 })
            {
                var labels = callouts.Where(label => label.Side == side).OrderBy(label => label.Natural).ToArray();
                if (labels.Length == 0) continue;
                var names = labels.Select(label => Wrap(scene.FamilyLabel(label.Value.Label,
                    label.Value.Key.StartsWith("panel:", StringComparison.Ordinal) ? label.Value.Key[6..] : "",
                    narrow ? 68 : 38, narrow ? 6 : 7, tight: true), narrow ? 13 : 8)).ToArray();
                double minTop = cy - radius + (narrow ? 4 : -6), maxBottom = cy + radius + (narrow ? 38 : 45);
                var tops = new double[labels.Length]; double cursor = minTop;
                for (int label = 0; label < labels.Length; label++)
                {
                    double height = (names[label].Length + 1) * 8 + 2;
                    tops[label] = Math.Max(cursor, labels[label].Natural - height / 2);
                    cursor = tops[label] + height + 2;
                }
                double overshoot = Math.Max(0, cursor - 2 - maxBottom);
                double shift = Math.Min(overshoot, tops[0] - minTop);
                for (int label = 0; label < labels.Length; label++)
                {
                    var item = labels[label]; double top = tops[label] - shift;
                    double height = (names[label].Length + 1) * 8 + 2;
                    panelABottom = Math.Max(panelABottom, top + height);
                    double labelX = cx + side * (radius + 3);
                    string anchor = side < 0 ? "end" : "start";
                    double textWidth = names[label].Length == 0 ? 0 : names[label].Max(line => line.Length) * (narrow ? 6 : 7) * 0.52 + 2;
                    if (side > 0) labelX = Math.Min(labelX, width - 2 - textWidth);
                    else labelX = Math.Max(labelX, 2 + textWidth);
                    double fromX = cx + (radius + 1) * Math.Cos(item.Angle);
                    double fromY = cy + (radius + 1) * Math.Sin(item.Angle);
                    double endX = anchor == "end" ? labelX + 1 : labelX - 1;
                    scene.Line(fromX, fromY, endX, top + height / 2, Muted, .7);
                    Tag(item.Value, p, "leader", panel: "A");
                    scene.TagLastAttribute("data-leader", "1");
                    for (int line = 0; line < names[label].Length; line++)
                    {
                        scene.Text(labelX, top + 7 + line * 8, names[label][line], narrow ? 6 : 7, anchor, Ink);
                        Tag(item.Value, p, "family-label", panel: "A");
                        if (line == 0)
                        {
                            scene.TagLastAttribute("data-callout", "1");
                            scene.TagLastAttribute("data-callout-top", N(top));
                            scene.TagLastAttribute("data-callout-bottom", N(top + height));
                            scene.TagLastAttribute("data-callout-side", side.ToString(CultureInfo.InvariantCulture));
                        }
                    }
                    scene.Text(labelX, top + 7 + names[label].Length * 8, OneDecimal(item.Value.Percent) + "%", narrow ? 6 : 7, anchor, Muted);
                    Tag(item.Value, p, "value-label", panel: "A");
                }
            }
            double knockout = inner - 1;
            scene.Path("M " + N(cx - knockout) + " " + N(cy) + " a " + N(knockout) + " " + N(knockout)
                + " 0 1 0 " + N(2 * knockout) + " 0 a " + N(knockout) + " " + N(knockout) + " 0 1 0 "
                + N(-2 * knockout) + " 0 Z", Paper);
            if (p == 0)
            {
                if (runCount > 0)
                {
                    scene.Text(cx, cy + 3, runCount.ToString(CultureInfo.InvariantCulture) + (runCount == 1 ? " run" : " runs"), narrow ? 8 : 9, "middle", Ink);
                    scene.TagLast("", "centre-runs", runCount.ToString(CultureInfo.InvariantCulture), "0");
                    scene.SourceLast(new("A", "FamilyQuant", "runs", runCount, "runs", "run_spread", "Runs", N: runCount));
                }
            }
            else
            {
                var comparison = comparisons[p - 1];
                string[] added = AddedFamilies(comparison);
                bool hasAdded = added.Length > 0;
                scene.Text(cx, cy - (hasAdded ? 16 : 13), RoundedOverlap(comparison.Overlap), narrow ? 12 : 14, "middle", Ink, bold: true);
                scene.TagLast("", "centre-overlap", comparison.Overlap?.ToString("R", CultureInfo.InvariantCulture) ?? "", comparison.Reference.Id);
                scene.SourceLast(new("A", comparison.Reference.Name, "profile overlap", comparison.Overlap, "%", "pairwise", "[" + (p - 1) + "].Overlap", N: comparison.N));
                scene.TagLastAttribute("data-plot-profile", p.ToString(CultureInfo.InvariantCulture));
                scene.Text(cx, cy - (hasAdded ? 4 : 1), "overlap", narrow ? 6 : 7, "middle", Muted);
                scene.TagLastAttribute("data-overlap-definition", "sum of pairwise minima");
                scene.Text(cx, cy + (hasAdded ? 5 : 8), "sum of minima", narrow ? 6 : 7, "middle", Muted);
                string rhoText = hasAdded ? comparison.Rho.HasValue ? "ρ = " + comparison.Rho.Value.ToString("F2", CultureInfo.InvariantCulture)
                    : "ρ " + comparison.RhoStatus : RoundedRho(comparison);
                scene.Text(cx, cy + (hasAdded ? 13 : 23), rhoText, narrow ? 6 : 7, "middle", Ink);
                scene.TagLast("", "centre-rho", comparison.Rho?.ToString("R", CultureInfo.InvariantCulture) ?? "", comparison.Reference.Id);
                scene.SourceLast(new("A", comparison.Reference.Name, "Spearman rho", comparison.Rho, "rho", "pairwise", "[" + (p - 1) + "].Rho", N: comparison.N));
                scene.TagLastAttribute("data-plot-profile", p.ToString(CultureInfo.InvariantCulture));
                if (hasAdded)
                {
                    scene.Text(cx, cy + 22, "n = " + comparison.N.ToString(CultureInfo.InvariantCulture) + " (adds " + string.Join(", ", added) + ")",
                        narrow ? 6 : 7, "middle", Ink);
                    scene.TagLastAttribute("data-pairwise-added", comparison.Reference.Id);
                    scene.SourceLast(new("A", comparison.Reference.Name, "pairwise families", comparison.N, "families", "pairwise", "[" + (p - 1) + "].N"));
                }
            }
        }

        // The panel letter is a 11/13 pt glyph. Its baseline has to clear the callout ink.
        plotTop = panelABottom + (narrow ? 82 : 56);
        double keyOrigin = narrow ? 55 : 95;
        double labelFont = narrow ? 6 : 8;
        int labelLimit = narrow ? 12 : 28;
        string FamilyLabel(string key, bool dagger)
        {
            string label = nativeLabels[key].Label;
            if (label.Length > labelLimit) label = key.StartsWith("panel:", StringComparison.Ordinal)
                ? key[6..] : label[..(labelLimit - 1)] + "…";
            return dagger ? label + "†" : label;
        }
        // Measured Arial prose is about half an em, and the box extends past an end anchor.
        // A marker centred on zero reaches 4.55 pt to its left.
        double GlyphWidth(string text, double font) => text.Length * font * 0.50 + 2;
        double widestLabel = rowKeys.Length == 0 ? 0 : rowKeys.Max(key => GlyphWidth(FamilyLabel(key, true), labelFont));
        double x0 = Math.Max(keyOrigin, 17 + widestLabel + 8);
        string[] keyNames = profiles.Select((_, index) => index == 0 ? "FamilyQuant" : FigureTitle(comparisons[index - 1].Reference)).ToArray();
        string[] headerNames = keyNames.Select((name, index) => index == 0 ? name : name.Split(' ', StringSplitOptions.RemoveEmptyEntries).First()).ToArray();
        var repeatedHeaders = headerNames.Skip(1).GroupBy(name => name, StringComparer.Ordinal).Where(group => group.Count() > 1).Select(group => group.Key).ToHashSet(StringComparer.Ordinal);
        for (int column = 1; column < headerNames.Length; column++)
            if (repeatedHeaders.Contains(headerNames[column])) headerNames[column] = keyNames[column].Split(' ', StringSplitOptions.RemoveEmptyEntries).Last();
        string VariantName(ReferenceVariantPlot plot)
        {
            var owner = comparisons.Single(c => c.Reference.Id == plot.Variant.Reference.SourceReferenceId).Reference;
            return owner.Variants.SingleOrDefault(v => owner.Id + ":" + v.Id == plot.Variant.Reference.Id)?.Name ?? plot.Variant.Reference.Name;
        }
        string[] variantNames = variantPlots.Select(VariantName).ToArray();
        string[] variantLabels = variantPlots.Select((plot, index) => variantNames.Count(name => name == variantNames[index]) > 1
            ? headerNames[plot.ReplacedProfileIndex] + ": " + variantNames[index] : variantNames[index]).ToArray();
        string[][] variantLabelLines = variantLabels.Select(label => Wrap(label, narrow ? 10 : 20)).ToArray();
        if (allVariants)
        {
            scene.RegisterStudy("variant_metrics", variants);
            for (int variant = 0; variant < variantPlots.Count; variant++)
                for (int profile = 0; profile < profiles.Count; profile++)
                    scene.RegisterStudy("variant_profile_" + variant + "_" + profile, variantPlots[variant].Profiles[profile]);
        }
        double headerFont = narrow ? 6 : 7;
        // Share numbers stay on the reviewed anchors; compact metadata headings occupy one line.
        double[] valueColumns = narrow ? new[] { 148d, 206d, width - 3 } : new[] { 361d, 438d, 487d };
        // The single-column axis keeps its reviewed 53 pt span when the label gutter grows, and stops short of the value column.
        double x1 = narrow ? Math.Min(128, Math.Max(108, x0 + 53)) : 302;
        double sourceMax = profiles.SelectMany(p => p.Values).Concat(variantPlots.SelectMany(plot => plot.Profiles[plot.ReplacedProfileIndex].Values))
            .Select(v => v.Percent).DefaultIfEmpty(0).Max();
        double max = allVariants ? sourceMax : profiles.SelectMany(p => p.Values).Select(v => v.Percent).DefaultIfEmpty(0).Max();
        foreach (var value in profiles[0].Values)
            if (spreads.TryGetValue(value.Key, out var spread)) { max = Math.Max(max, value.Percent + spread.SampleSdPercent); sourceMax = Math.Max(sourceMax, value.Percent + spread.SampleSdPercent); }
        double sourceAxisMax = (Math.Floor(sourceMax / 10) + 1) * 10;
        double axisMax = Math.Max(10, Math.Ceiling(max / 10) * 10);
        scene.RegisterStudy("axis", new { Maximum = axisMax, TickStep = 10 });
        double X(double value) => x0 + value / axisMax * (x1 - x0);
        double Extent(int p) => p == 0 ? 3.4 : p == 1 ? 4.55 : 3.95;
        var rowLayout = new List<(double Top, double Bottom, double Baseline, double[] Ys, double[] VariantYs)>();
        double rowCursor = plotTop;
        foreach (string key in rowKeys)
        {
            var defaults = defaultMaps.Select(map => map.GetValueOrDefault(key)).ToArray();
            int[] present = Enumerable.Range(0, profiles.Count).Where(p => defaults[p] != null).ToArray();
            var offsets = new double[profiles.Count];
            int[] order = present.OrderBy(p => X(defaults[p]!.Percent)).ThenBy(p => p).ToArray();
            for (int first = 0; first < order.Length;)
            {
                int last = first + 1;
                while (last < order.Length && Enumerable.Range(first, last - first).Any(prior =>
                    X(defaults[order[last]]!.Percent) - X(defaults[order[prior]]!.Percent) < Extent(order[last]) + Extent(order[prior]) + 1)) last++;
                if (last - first > 1)
                    for (int rank = 0; rank < last - first; rank++)
                        offsets[order[first + rank]] = (rank - (last - first - 1) / 2d) * 9.6;
                first = last;
            }
            double top = present.Select(p => offsets[p] - Extent(p)).DefaultIfEmpty(-4).Min();
            top = Math.Min(top, narrow ? -3.25 : -5);
            double bottom = present.Select(p => offsets[p] + Extent(p)).DefaultIfEmpty(4).Max();
            var variantOffsets = new double[allVariants ? variantPlots.Count : 0];
            for (int v = 0; v < variantOffsets.Length; v++)
            {
                if (unchangedVariants.Contains(v)) continue;
                // Exclusion text needs its full typographic line box, not just its
                // baseline, plus a visible inset from the family-band boundary.
                double labelExtent = variantLabelLines[v].Length * (narrow ? 7 : 8) / 2d + 1.5;
                double extent = Math.Max(labelExtent, variantMaps[v].ContainsKey(key) ? 4 : narrow ? 11 : 8);
                variantOffsets[v] = bottom + 2 + extent;
                bottom = variantOffsets[v] + extent;
            }
            // Normal spacing is half the previous 44 pt. Only actual glyph bounds can
            // expand a row, preserving the reviewed no-overlap geometry for tied profiles.
            double height = Math.Max(rowHeight, Math.Ceiling(bottom - top) + 1);
            double baseline = rowCursor + .5 - top;
            rowLayout.Add((rowCursor, rowCursor + height, baseline,
                offsets.Select(offset => baseline + offset).ToArray(), variantOffsets.Select(offset => baseline + offset).ToArray()));
            rowCursor += height;
        }
        plotBottom = rowLayout.Count > 0 ? rowLayout[^1].Bottom : plotTop + rowHeight;
        scene.SetHeightPoints(plotBottom + 53);
        for (int row = 0; row < rowLayout.Count; row++)
        {
            var band = rowLayout[row];
            scene.Path("M 15 " + N(band.Top) + " H " + N(width - 2) + " V " + N(band.Bottom)
                + " H 15 Z", row % 2 == 0 ? FamilyColours.PublicationRowBand : Paper);
            scene.TagLastAttribute("data-row-family", rowKeys[row]);
            scene.TagLastAttribute("data-row-top", N(band.Top)); scene.TagLastAttribute("data-row-bottom", N(band.Bottom));
        }
        scene.Text(15, plotTop - (narrow ? 62 : 36), "B", narrow ? 11 : 13, fill: Ink, bold: true);
        scene.TagLastAttribute("data-panel", "B");
        scene.TagLastAttribute("data-panel-a-bottom", N(panelABottom));
        // The key sits directly above the rows. It describes geometry only; values are in the cells.
        double nextNarrowKeyY = plotTop - 54;
        bool inlineVariantLegend = allVariants && drawnVariantCount > 0;
        const string variantLegendText = "Pale markers: mapping variants (shape as above)";
        double inlineX = narrow ? 3 : 18;
        string[] inlineNames = (narrow ? headerNames : keyNames).ToArray();
        double inlineFont = narrow ? 6 : 7, inlineTextOffset = narrow ? 5.5 : 7, inlineGap = narrow ? 7 : 12;
        double LegendWidth(string name) => PublicationFigure.TextWidth(name, inlineFont) + (narrow ? 2 : 0);
        if (inlineVariantLegend && narrow && inlineX + inlineNames.Sum(name => LegendWidth(name) + inlineTextOffset + inlineGap)
            + PublicationFigure.TextWidth(variantLegendText, inlineFont) > width - 2) inlineNames[0] = "FQ";
        for (int p = 0; p < profiles.Count; p++)
        {
            double x = inlineVariantLegend ? inlineX : narrow ? 18 : keyOrigin + 17 + p * 105;
            double y = inlineVariantLegend ? plotTop - 30 : narrow ? nextNarrowKeyY : plotTop - 30;
            if (p == 0) scene.Circle(x, y, 2.5, Ink);
            else if (p == 1) scene.Path("M " + N(x) + " " + N(y - 3.3) + " L " + N(x + 3.3) + " " + N(y)
                + " L " + N(x) + " " + N(y + 3.3) + " L " + N(x - 3.3) + " " + N(y) + " Z", Paper, Ink, .8);
            else scene.Path("M " + N(x - 2.7) + " " + N(y - 2.7) + " h 5.4 v 5.4 h -5.4 Z", Paper, Ink, .8);
            scene.TagLastAttribute("data-legend-profile", p.ToString(CultureInfo.InvariantCulture));
            string[] keyLines = inlineVariantLegend ? new[] { inlineNames[p] } : Wrap(keyNames[p], narrow ? 42 : 19);
            for (int line = 0; line < keyLines.Length; line++)
            {
                scene.Text(x + (inlineVariantLegend ? inlineTextOffset : 7), y + 2.5 + line * 9, keyLines[line], narrow ? 6 : 7, fill: Ink);
                scene.TagLastAttribute("data-key-name", keyNames[p]);
            }
            if (narrow) nextNarrowKeyY += Math.Max(12, keyLines.Length * 9 + 3);
            if (inlineVariantLegend) inlineX += inlineTextOffset + LegendWidth(inlineNames[p]) + inlineGap;
        }
        if (inlineVariantLegend)
        {
            scene.Text(inlineX, plotTop - 27.5, variantLegendText, inlineFont, fill: Ink);
            scene.TagLastAttribute("data-legend-variant", "1");
        }
        for (int tick = 0; tick <= (int)(axisMax / 10); tick++)
        {
            double value = tick * 10, x = X(value);
            scene.Line(x, plotTop - 11, x, plotBottom + 4, FamilyColours.PublicationGrid, .45);
            scene.Text(x, plotBottom + 18, value.ToString("F0", CultureInfo.InvariantCulture), narrow ? 6 : 7, "middle", Muted);
            scene.TagLastAttribute("data-axis-value", N(value));
            scene.SourceLast(new("B", "axis", "tick", value, "%", "axis", "TickStep * " + tick));
        }
        // Retain the existing native source export verbatim. The layout can omit an unused
        // outer tick without changing the reviewed source or comparison tables.
        for (int tick = 0; tick <= (int)(sourceAxisMax / 10); tick++)
            sourceRows.Add(new[] { "axis", "Axis tick", "Rescaled share", "", "Tick", N(tick * 10), "", "", "", "", "", "", "" });
        var marked = new HashSet<string>(StringComparer.Ordinal);
        var changedByVariant = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        foreach (var variant in variants)
        {
            var changed = new HashSet<string>(StringComparer.Ordinal);
            var original = comparisons.Single(c => c.Reference.Id == variant.Reference.SourceReferenceId);
            foreach (var row in original.Reference.Rows)
            {
                string? mapped = variant.Reference.Rows.Single(r => r.Label == row.Label).FamilyKey;
                if (mapped == row.FamilyKey) continue;
                if (row.FamilyKey != null) changed.Add(row.FamilyKey);
                if (mapped != null) changed.Add(mapped);
            }
            changedByVariant.Add(variant.Reference.Id, changed); marked.UnionWith(changed);
        }
        string Lighter(string colour)
        {
            byte Mix(int offset) => (byte)Math.Round(int.Parse(colour.Substring(offset, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture) * .55 + 255 * .45);
            return "#" + Mix(1).ToString("X2", CultureInfo.InvariantCulture) + Mix(3).ToString("X2", CultureInfo.InvariantCulture)
                + Mix(5).ToString("X2", CultureInfo.InvariantCulture);
        }
        for (int column = 0; column < profiles.Count; column++)
        {
            scene.Text(valueColumns[column], plotTop - 8, headerNames[column], headerFont, "end", Muted);
            scene.TagLastAttribute("data-value-header", headerNames[column]);
        }
        for (int i = 0; i < count; i++)
        {
            string key = rowKeys[i]; var layout = rowLayout[i]; double y = layout.Baseline;
            var family = defaultMaps[0].TryGetValue(key, out var nativeFamily) ? nativeFamily
                : variantMaps.First(map => map.ContainsKey(key))[key];
            int labelProfile = nativeFamily != null ? 0 : profiles.Count + Array.FindIndex(variantMaps, map => map.ContainsKey(key));
            string label = scene.FamilyLabel(nativeLabels[key].Label, key.StartsWith("panel:", StringComparison.Ordinal) ? key[6..] : "",
                x0 - 18, narrow ? 6 : 8, tight: true);
            int limit = narrow ? 12 : 28;
            if (label.Length > limit) label = key.StartsWith("panel:", StringComparison.Ordinal)
                ? key[6..] : label[..(limit - 1)] + "…";
            scene.Text(x0 - 8, y + 2.5, label + (marked.Contains(key) ? "†" : ""), narrow ? 6 : 8, "end", Ink);
            Tag(family, labelProfile, "family-label");
            scene.TagLastAttribute("data-band-family", key);
            var defaults = defaultMaps.Select(map => map.GetValueOrDefault(key)).ToArray();
            int[] present = Enumerable.Range(0, profiles.Count).Where(p => defaults[p] != null).ToArray();
            double[] ys = layout.Ys;
            // Draw the range before any markers, then the whisker, then white-backed reference
            // shapes, and finally the solid FamilyQuant circle. Symmetric offsets reveal ties.
            if (present.Length > 1)
            {
                scene.Line(X(present.Min(p => defaults[p]!.Percent)), y, X(present.Max(p => defaults[p]!.Percent)), y, Colour(key), 1);
                Tag(defaults[present[0]]!, present[0], "range", y);
            }
            if (defaults[0] is { } fq && spreads.TryGetValue(key, out var spread))
            {
                double rawLeft = fq.Percent - spread.SampleSdPercent, left = Math.Max(0, rawLeft), right = fq.Percent + spread.SampleSdPercent;
                scene.Line(X(left), ys[0], X(right), ys[0], Muted, .3); Tag(fq, 0, "whisker", ys[0]);
                scene.TagLastAttribute("data-whisker-low", N(left)); scene.TagLastAttribute("data-whisker-high", N(right));
                if (rawLeft < 0) scene.TagLastAttribute("data-whisker-lower-clamped", "1");
                scene.Line(X(left), ys[0] - 2.4, X(left), ys[0] + 2.4, Muted, .3);
                scene.Line(X(right), ys[0] - 2.4, X(right), ys[0] + 2.4, Muted, .3);
                if (rawLeft < 0)
                {
                    scene.Line(X(0), ys[0] - 3.5, X(0) + 2, ys[0], Muted, .45);
                    scene.TagLast(fq.Key, fq.Label, N(fq.Percent), "0"); scene.TagLastAttribute("data-whisker-clamp-mark", "1");
                    scene.Line(X(0) + 2, ys[0], X(0), ys[0] + 3.5, Muted, .45);
                    scene.TagLast(fq.Key, fq.Label, N(fq.Percent), "0"); scene.TagLastAttribute("data-whisker-clamp-mark", "1");
                }
            }
            for (int p = 1; p < profiles.Count; p++)
            {
                if (defaults[p] is not { } point) continue;
                double x = X(point.Percent), py = ys[p]; string colour = Colour(key);
                if (p == 1) scene.Path("M " + N(x) + " " + N(py - 4) + " L " + N(x + 4) + " " + N(py)
                    + " L " + N(x) + " " + N(py + 4) + " L " + N(x - 4) + " " + N(py) + " Z", Paper, colour, 1.1);
                else scene.Path("M " + N(x - 3.4) + " " + N(py - 3.4) + " h 6.8 v 6.8 h -6.8 Z", Paper, colour, 1.1);
                Marker(point, p, "reference-" + p.ToString(CultureInfo.InvariantCulture), x, py, Extent(p));
            }
            for (int variantIndex = 0; variantIndex < (allVariants ? variantPlots.Count : 0); variantIndex++)
            {
                if (unchangedVariants.Contains(variantIndex)) continue;
                var variant = variantPlots[variantIndex];
                double py = layout.VariantYs[variantIndex];
                string[] labelLines = variantLabelLines[variantIndex];
                for (int line = 0; line < labelLines.Length; line++)
                {
                    scene.Text(x0 - 8, py + 2.5 + (line - (labelLines.Length - 1) / 2d) * (narrow ? 7 : 8), labelLines[line], narrow ? 6 : 7, "end", Muted);
                    scene.TagLastAttribute("data-variant-label", variant.Variant.Reference.Id);
                    scene.TagLastAttribute("data-band-family", key);
                }
                for (int profile = 0; profile < profiles.Count; profile++)
                {
                    var cell = variant.Profiles[profile].Values.SingleOrDefault(value => value.Key == key);
                    scene.Text(valueColumns[profile], py + 2.5, cell == null ? "excluded" : OneDecimal(cell.Percent), narrow ? 6 : 7, "end", Muted);
                    scene.TagLastAttribute("data-variant-value", variant.Variant.Reference.Id);
                    scene.TagLastAttribute("data-profile", profile.ToString(CultureInfo.InvariantCulture));
                    scene.TagLastAttribute("data-family-key", key);
                    scene.TagLastAttribute("data-band-family", key);
                    if (cell != null) scene.SourceLast(new("B", variant.Variant.Reference.Name + ": " + variant.Profiles[profile].Name,
                        key, cell.Percent, "%", "variant_profile_" + variantIndex + "_" + profile, "Values[Key=" + key + "].Percent"));
                }
                if (!variantMaps[variantIndex].TryGetValue(key, out var variantValue))
                {
                    string[] lines = narrow ? new[] { "excluded in", "variant" } : new[] { "excluded in variant" };
                    for (int line = 0; line < lines.Length; line++)
                    {
                        scene.Text((x0 + x1) / 2, py + (narrow ? -2 + line * 7 : 2), lines[line], narrow ? 6 : 7,
                            "middle", Muted, italic: true);
                        scene.TagLastAttribute("data-variant-excluded", variant.Variant.Reference.Id);
                        scene.TagLastAttribute("data-variant-row", key);
                    }
                    continue;
                }
                int profileIndex = profiles.Count + variantIndex;
                double x = X(variantValue.Percent), r = 2.7;
                if (variant.ReplacedProfileIndex == 1) scene.Path("M " + N(x) + " " + N(py - r) + " L " + N(x + r) + " " + N(py)
                    + " L " + N(x) + " " + N(py + r) + " L " + N(x - r) + " " + N(py) + " Z", Paper, Lighter(Colour(family.Key)), .9);
                else scene.Path("M " + N(x - r) + " " + N(py - r) + " h " + N(2 * r) + " v " + N(2 * r)
                    + " h " + N(-2 * r) + " Z", Paper, Lighter(Colour(family.Key)), .9);
                Marker(variantValue, profileIndex, "variant-" + (variant.ReplacedProfileIndex - 1).ToString(CultureInfo.InvariantCulture), x, py, 3.15);
            }
            if (defaults[0] is { } familyQuant)
            {
                scene.Circle(X(familyQuant.Percent), ys[0], 3.4, Colour(key));
                Marker(familyQuant, 0, "familyquant", X(familyQuant.Percent), ys[0], 3.4);
            }
            for (int p = 0; p < profiles.Count; p++)
            {
                string printed = defaults[p] is { } value ? OneDecimal(value.Percent) : "n/a";
                scene.Text(valueColumns[p], y + 2.5, printed, narrow ? 6 : 7, "end", Muted);
                if (defaults[p] is { } presentValue) Tag(presentValue, p, "value-column");
                else scene.TagLastAttribute("data-three-profile-status", "outside default common set");
                scene.TagLastAttribute("data-band-family", key);
            }
        }
        scene.Text((x0 + x1) / 2, plotBottom + 34, "Share of common-family signal (%)", narrow ? 6 : 8, "middle", Ink);
        string VariantCaption(ReferenceComparisonResult variant)
        {
            var owner = comparisons.Select((comparison, index) => (comparison, index))
                .Single(item => item.comparison.Reference.Id == variant.Reference.SourceReferenceId);
            var removed = owner.comparison.Reference.Rows.Where(row => row.FamilyKey != null
                && variant.Reference.Rows.Single(other => other.Label == row.Label).FamilyKey == null)
                .Select(row => row.Label).ToArray();
            var remapped = owner.comparison.Reference.Rows.Where(row => variant.Reference.Rows.Single(other => other.Label == row.Label).FamilyKey
                is string replacement && replacement != row.FamilyKey).Select(row => row.Label).ToArray();
            var plot = variantPlots.Single(candidate => candidate.Variant.Reference.Id == variant.Reference.Id);
            var variantValues = plot.Profiles[plot.ReplacedProfileIndex].Values;
            bool allMoved = variantValues.Count > 0 && variantValues.All(value =>
                !defaultMaps[plot.ReplacedProfileIndex].TryGetValue(value.Key, out var old)
                || Math.Abs(value.Percent - old.Percent) > 1e-8);
            string mapping = removed.Length > 0 ? " without " + string.Join(", ", removed) : "";
            if (remapped.Length > 0) mapping += " with remapped " + string.Join(", ", remapped);
            return "Pale markers: " + variant.Reference.Name + mapping + "; "
                + (allMoved ? "every row moves because the variant's own three-profile common families are rescaled to 100"
                    : "other rows may move when the variant's own three-profile common families are rescaled to 100")
                + "; the dagger marks rows whose mapping differs.";
        }
        string Bare(string text)
        {
            string trimmed = text.Trim();
            while (trimmed.EndsWith('.')) trimmed = trimmed[..^1].TrimEnd();
            return trimmed;
        }
        string Sentence(string text)
        {
            string trimmed = Bare(text);
            return trimmed.Length == 0 ? "" : trimmed + ".";
        }
        string legend = string.Join(" ", new[]
        {
            "Circles: FamilyQuant; diamonds/squares: references.",
            drawnVariantCount > 0 ? allVariants ? "Pale symbols: mapping variants." : "Mapping variants are in the all-variants figure." : "",
            "FamilyQuant input base: " + comparisons[0].BaseName + ".",
            "Overlap sums the smaller family percentages after pairwise rescaling.",
            "Dagger: changed mapping.",
            "Whiskers and citations: methods tables.",
        }.Where(line => line.Length > 0));
        var captionVariants = new List<object>();
        foreach (var plot in variantPlots)
            foreach (string key in changedByVariant[plot.Variant.Reference.Id].Where(defaultMaps[0].ContainsKey).Order(StringComparer.Ordinal))
            {
                var value = plot.Profiles[plot.ReplacedProfileIndex].Values.SingleOrDefault(v => v.Key == key);
                string note = FamilyLabel(key, false) + "†: " + plot.Variant.Reference.Name + ", "
                    + (value == null ? "excluded" : OneDecimal(value.Percent) + "%") + ".";
                legend += " " + note;
                captionVariants.Add(new { FamilyKey = key, Reference = plot.Variant.Reference.Name, Percent = value?.Percent });
            }
        scene.RegisterStudy("caption_variants", captionVariants);
        if (allVariants)
            for (int index = 0; index < variants.Count; index++)
            {
                var variant = variants[index];
                var plot = variantPlots.Single(candidate => candidate.Variant.Reference.Id == variant.Reference.Id);
                int plotIndex = variantPlots.ToList().IndexOf(plot);
                if (unchangedVariants.Contains(plotIndex)) continue;
                legend += " " + variantLabels[plotIndex] + ": overlap "
                    + (variant.Overlap.HasValue ? OneDecimal(variant.Overlap.Value) + "%" : "not computed")
                    + ", rho " + (variant.Rho.HasValue ? variant.Rho.Value.ToString("F2", CultureInfo.InvariantCulture) : variant.RhoStatus)
                    + ", n = " + variant.N.ToString(CultureInfo.InvariantCulture) + ".";
            }
        if (allVariants)
        {
            var unchanged = unchangedVariants.Select(index =>
            {
                var variant = variantPlots[index].Variant;
                var original = comparisons.Single(c => c.Reference.Id == variant.Reference.SourceReferenceId);
                var addedKeys = variant.Reference.Rows.Where(row => row.FamilyKey != null
                    && original.Reference.Rows.Single(old => old.Label == row.Label).FamilyKey != row.FamilyKey)
                    .Select(row => row.FamilyKey!).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
                bool zero = addedKeys.Length > 0 && addedKeys.All(key => variant.Excluded.Any(row => row.FamilyKey == key
                    && row.Reason.StartsWith("FamilyQuant value is zero;", StringComparison.Ordinal)));
                return new { Index = index, Variant = variant, Keys = addedKeys, Zero = zero };
            }).ToArray();
            foreach (var group in unchanged.GroupBy(item => item.Zero ? string.Join(";", item.Keys) : item.Variant.Reference.Id, StringComparer.Ordinal))
            {
                var first = group.First();
                if (first.Zero)
                {
                    var pairs = group.GroupBy(item => item.Variant.Reference.SourceReferenceId, StringComparer.Ordinal).Select(items => items.First()).ToArray();
                    legend += " Including " + string.Join(", ", first.Keys.Select(ShortFamily)) + " leaves "
                        + (pairs.Length == 2 ? "both comparisons" : pairs.Length == 1 ? "the comparison" : "the " + pairs.Length.ToString(CultureInfo.InvariantCulture) + " comparisons")
                        + " unchanged (overlap " + string.Join(" and ", pairs.Select(item => item.Variant.Overlap.HasValue ? OneDecimal(item.Variant.Overlap.Value) + "%" : "not computed"))
                        + "), because no FamilyQuant family with signal pairs with " + (first.Keys.Length == 1 ? "it" : "them") + ".";
                }
                else
                    foreach (var item in group)
                        legend += " " + variantLabels[item.Index] + " leaves the comparison unchanged (overlap "
                            + (item.Variant.Overlap.HasValue ? OneDecimal(item.Variant.Overlap.Value) + "%" : "not computed")
                            + ", rho " + (item.Variant.Rho.HasValue ? item.Variant.Rho.Value.ToString("F2", CultureInfo.InvariantCulture) : item.Variant.RhoStatus)
                            + ", n = " + item.Variant.N.ToString(CultureInfo.InvariantCulture) + ").";
            }
            scene.RegisterStudy("unchanged_variants", unchanged);
        }
        var pairDescriptions = comparisons.Select((comparison, index) => headerNames[index + 1] + " n = " + comparison.N.ToString(CultureInfo.InvariantCulture)
            + (AddedFamilies(comparison).Length == 0 ? "" : " (adds " + string.Join(", ", AddedFamilies(comparison)) + ")")).ToList();
        if (allVariants)
            pairDescriptions.AddRange(variantPlots.Select((plot, index) => (plot, index)).Where(item => !unchangedVariants.Contains(item.index))
                .Select(item => variantLabels[item.index] + " n = " + item.plot.Variant.N.ToString(CultureInfo.InvariantCulture)
                    + (AddedFamilies(item.plot.Variant).Length == 0 ? "" : " (adds " + string.Join(", ", AddedFamilies(item.plot.Variant)) + ")")));
        var differenceRows = comparisons.SelectMany((comparison, index) => comparison.Families.Where(f => commonKeys.Contains(f.Key)).SelectMany(family => new[]
        {
            new { Profile = "FamilyQuant (" + headerNames[index + 1] + " pair)", family.Key, Drawn = defaultMaps[0][family.Key].Percent, Pairwise = family.FamilyQuantPercent },
            new { Profile = headerNames[index + 1], family.Key, Drawn = defaultMaps[index + 1][family.Key].Percent, Pairwise = family.ReferencePercent },
        })).ToList();
        if (allVariants)
            for (int variantIndex = 0; variantIndex < variantPlots.Count; variantIndex++)
            {
                if (unchangedVariants.Contains(variantIndex)) continue;
                var plot = variantPlots[variantIndex];
                for (int profile = 1; profile < profiles.Count; profile++)
                {
                    var pair = profile == plot.ReplacedProfileIndex ? plot.Variant : comparisons[profile - 1];
                    var fqMap = plot.Profiles[0].Values.ToDictionary(value => value.Key, StringComparer.Ordinal);
                    var refMap = plot.Profiles[profile].Values.ToDictionary(value => value.Key, StringComparer.Ordinal);
                    foreach (var family in pair.Families.Where(f => fqMap.ContainsKey(f.Key) && refMap.ContainsKey(f.Key)))
                    {
                        differenceRows.Add(new { Profile = "FamilyQuant (" + variantLabels[variantIndex] + ", " + headerNames[profile] + " pair)", family.Key,
                            Drawn = fqMap[family.Key].Percent, Pairwise = family.FamilyQuantPercent });
                        differenceRows.Add(new { Profile = profile == plot.ReplacedProfileIndex ? variantLabels[variantIndex]
                                : headerNames[profile] + " (" + variantNames[variantIndex] + " view)", family.Key,
                            Drawn = refMap[family.Key].Percent, Pairwise = family.ReferencePercent });
                    }
                }
            }
        var differences = differenceRows.OrderByDescending(value => Math.Abs(value.Drawn - value.Pairwise)).ThenBy(value => value.Key, StringComparer.Ordinal).ToArray();
        string example = differences.FirstOrDefault() is { } largest && largest.Drawn != largest.Pairwise
            ? "; the largest rescaling difference is " + largest.Profile + " " + ShortFamily(largest.Key) + " " + OneDecimal(largest.Drawn) + " drawn, " + OneDecimal(largest.Pairwise) + " pairwise" : "";
        legend += " Overlap and rho are computed per pair on families both profiles share (" + string.Join("; ", pairDescriptions)
            + "), while donuts and B's primary rows show the " + commonKeys.Count.ToString(CultureInfo.InvariantCulture) + " common to " + commonScope
            + (allVariants && drawnVariantCount > 0 ? " and variant rows use their own common sets" : "")
            + ", so drawn values can differ from pairwise rescaling" + example + ".";
        scene.RegisterStudy("pairwise_rescaling_differences", differences);
        var methodLines = new List<string>
        {
            Sentence("Each Default row uses the positive intersection of all displayed default profiles; each variant row uses a new intersection with that variant substituted. Exact and printed values are both retained"),
            Sentence("Donut-centre overlap, rho and n are pairwise: each reference is compared with FamilyQuant on that pair's own positive common families. The pairwise comparison tables hold those exact metrics"),
            Sentence("Panel B is the separate three-profile comparison. The three-profile comparison table holds the exact plotted values and their one-decimal display"),
            Sentence("FamilyQuant input values are the report's arithmetic means of per-run shares on the selected " + comparisons[0].BaseName
                + " base, then rescaled over the common families for this plot"),
            Sentence("Points: mean of per-run shares, rescaled to the default three-profile common families; whiskers: +- 1 sample SD of each run's shares after that run is rescaled to the default common families (n runs, denominator n - 1), centred on the plotted headline point"),
            runCount > 0
                ? Sentence("Complete runs for whiskers: " + runCount.ToString(CultureInfo.InvariantCulture))
                : Sentence("Whiskers are unavailable because complete per-run shares were not supplied for this figure"),
            Sentence("Whisker lower ends below zero are clamped at zero and marked there; the raw lower value remains in the native source table"),
            Sentence("A dagger marks a family whose raw row mapping changes in a named variant. Missing variant markers represent excluded families, not zero"),
        };
        foreach (var comparison in comparisons)
            methodLines.Add(Sentence(comparison.Reference.Name + " (figure title: " + FigureTitle(comparison.Reference)
                + "; method subtitle: " + FigureSubtitle(comparison.Reference) + "): " + comparison.Reference.Citation
                + "; basis: " + Bare(comparison.Reference.BasisNote)));
        foreach (var variant in variants)
            methodLines.Add(Sentence(variant.Reference.Name + ": " + Bare(variant.Reference.BasisNote) + ". " + Bare(VariantCaption(variant))));
        string methods = string.Join(" ", methodLines.Where(line => line.Length > 0));
        string caption = legend;
        var threeRows = new List<IReadOnlyList<string>>();
        foreach (string key in allRowKeys)
        {
            for (int p = 0; p < profiles.Count; p++)
            {
                var value = defaultMaps[p].GetValueOrDefault(key);
                threeRows.Add(new[] { "Default", profiles[p].Name, key, nativeLabels[key].Label,
                    value?.Percent.ToString("R", CultureInfo.InvariantCulture) ?? "",
                    value?.Percent.ToString("F1", CultureInfo.InvariantCulture) ?? "",
                    value == null ? "Outside default three-profile common set" : "Compared",
                    profiles[0].Values.Count.ToString(CultureInfo.InvariantCulture) });
            }
            for (int v = 0; v < variantPlots.Count; v++)
            {
                var value = variantMaps[v].GetValueOrDefault(key);
                threeRows.Add(new[] { variantPlots[v].Variant.Reference.Name,
                    variantPlots[v].Profiles[variantPlots[v].ReplacedProfileIndex].Name, key, nativeLabels[key].Label,
                    value?.Percent.ToString("R", CultureInfo.InvariantCulture) ?? "",
                    value?.Percent.ToString("F1", CultureInfo.InvariantCulture) ?? "",
                    value == null ? "Excluded in variant" : "Compared",
                    variantPlots[v].Profiles[0].Values.Count.ToString(CultureInfo.InvariantCulture) });
            }
        }
        var threeTable = new ReportTable(ThreeProfilePrefix + id, "Three-profile comparison",
            new[] { "View", "Profile", "Family key", "Family", "Exact share (%)", "Figure share (%, 1 decimal)", "Status", "Common n" },
            threeRows, methods);
        scene.Caption = caption;
        return new(id, scene, new ReportTable(id, "Comparison figure native profiles", header, sourceRows, caption)
            { SupplementOnly = true }, threeTable, profiles, comparisons, variants, caption);
    }

    public static PublicationFigureFiles Write(ReferenceComparisonDrawing drawing, string basename, int dpi = 300)
    {
        var files = PublicationFigureWriter.Write(drawing.Scene, basename, dpi);
        string folder = Path.GetDirectoryName(files.Svg)!;
        string caption = Path.Combine(folder, "caption.txt");
        if (!File.Exists(caption)) File.WriteAllText(caption, File.ReadAllText(files.Caption), new UTF8Encoding(false));
        return files;
    }

    /// <summary>Drawn colours. Palette entries stay so the manuscript colours agree. A stored extra
    /// that sits inside that spacing is replaced for this figure only.</summary>
    public static IReadOnlyDictionary<string, string> DisplayColours(IReadOnlyList<string> keys, FamilyColours colours)
    {
        var drawn = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (string key in keys.Distinct(StringComparer.Ordinal))
        {
            string stored = colours.Get(key);
            drawn[key] = FamilyColours.IsPalette(stored)
                ? stored
                : FamilyColours.SeparatedColour(stored, drawn.Values.ToArray());
            if (!FamilyColours.IsPalette(stored)) continue;
            foreach (string earlier in drawn.Keys.ToArray())
            {
                if (earlier == key || FamilyColours.IsPalette(colours.Get(earlier))) continue;
                drawn[earlier] = FamilyColours.SeparatedColour(colours.Get(earlier),
                    drawn.Where(pair => pair.Key != earlier).Select(pair => pair.Value).ToArray());
            }
        }
        return drawn;
    }
}
