using FamilyQuant.Panels;
using FamilyQuant.Report;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace FamilyQuant;

public sealed record ReferenceFamilyValue(string Key, string Label, double? HeadlinePercent, string? UnavailableReason = null);
public sealed record ReferenceFamilyOption(string Key, string Label, IReadOnlyList<string> Aliases);
public sealed record ReferenceComparedFamily(string Key, string Label, double HeadlinePercent, double PublishedPercent,
    double FamilyQuantPercent, double ReferencePercent, double Difference, double? Ratio);
public sealed record ReferenceExcludedRow(string Label, string? FamilyKey, double? Percent, string Reason);
public sealed record ReferencePlotValue(string Key, string Label, double Percent);
public sealed record ReferencePlotProfile(string Name, string Basis, IReadOnlyList<ReferencePlotValue> Values);
public sealed record ReferencePlotSpread(string FamilyKey, double SampleSdPercent, int Runs);
public sealed record ReferenceVariantPlot(ReferenceComparisonResult Variant, int ReplacedProfileIndex,
    IReadOnlyList<ReferencePlotProfile> Profiles);
public sealed record ReferenceComparisonResult(ReferenceComposition Reference, string BaseName, double InputSum,
    IReadOnlyList<ReferenceComparedFamily> Families, IReadOnlyList<ReferenceExcludedRow> Excluded,
    double? Overlap, double? Rho, string RhoStatus)
{
    public int N => Families.Count;
}

/// <summary>The only comparison arithmetic. Reads the native report mean accessor; never pools
/// runs, reattributes peptides or invents a missing denominator. Reference values stay as entered.</summary>
public static class ReferenceComparisonStudy
{
    public static IReadOnlyDictionary<string, string> Bases { get; } = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["CreditedFamilies"] = "Credited family signal", ["IdentifiedOnly"] = "PSM only",
        ["IdentifiedAndDeNovo"] = "PSM and de novo", ["DetectorEnvelopes"] = "Isotope envelopes (measured)", ["Tic"] = "TIC",
    };

    public static IReadOnlyList<ReferenceFamilyOption> Options(FamilyClusterFile project)
    {
        if (project.FamilyPanel is { } panel)
        {
            var map = Evidence.PanelAssignmentEvidenceStore.GetCurrentFamilyMap(project);
            return panel.Families.GroupBy(f => FamilyPanelValidation.ResolveFamilyKey(panel, f.Key), StringComparer.Ordinal).Where(g => g.Key != null)
                .Select(g => new ReferenceFamilyOption(FamilyColours.PanelKey(g.Key!),
                ReportFamilyNames.DisplayName(panel, panel.Families.Single(f => f.Key == g.Key), project.ReportFamilyNames),
                g.SelectMany(f => new[] { f.Key, FamilyColours.PanelKey(f.Key), f.DisplayName }.Concat(f.Names.Select(n => n.Text)))
                    .Concat(map.IsCurrent ? map.UserFamilies.Values.Where(f => !f.HasConflict && f.PanelFamilyKey != null
                        && FamilyPanelValidation.ResolveFamilyKey(panel, f.PanelFamilyKey) == g.Key)
                        .SelectMany(f => new[] { f.FamilyUserId.ToString(CultureInfo.InvariantCulture), FamilyColours.UserKey(f.FamilyUserId) }) : Array.Empty<string>())
                    .Where(s => s.Length > 0).ToArray()))
                .OrderBy(f => f.Label, StringComparer.Ordinal).ToArray();
        }
        var names = ReportFamilyNames.SourceLabels(project);
        return project.MyExtendedFastaItems.Where(p => !SequenceLabels.IsDecoy(p.SequenceIdentifier)).GroupBy(p => p.UserID)
            .Select(g => new ReferenceFamilyOption(FamilyColours.UserKey(g.Key), names.GetValueOrDefault(g.Key) ?? g.Key.ToString(CultureInfo.InvariantCulture),
                new[] { g.Key.ToString(CultureInfo.InvariantCulture), names.GetValueOrDefault(g.Key) ?? "" })).OrderBy(f => f.Label, StringComparer.Ordinal).ToArray();
    }

    public static string? Resolve(string text, IReadOnlyList<ReferenceFamilyOption> families)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var exact = families.Where(f => f.Key == text).ToArray();
        if (exact.Length == 1) return exact[0].Key;
        var matches = families.Where(f => f.Aliases.Append(f.Label).Any(a => string.Equals(a, text.Trim(), StringComparison.OrdinalIgnoreCase))).ToArray();
        return matches.Length == 1 ? matches[0].Key : throw new InvalidDataException("Family '" + text + "' is unknown or ambiguous. Use its stable panel key or User ID.");
    }

    public static void Validate(ReferenceComposition reference)
    {
        ArgumentNullException.ThrowIfNull(reference);
        if (string.IsNullOrWhiteSpace(reference.Name)) throw new InvalidDataException("Type a reference name.");
        if (reference.FigureTitle.Length > 28 || reference.FigureTitle.Contains('\n') || reference.FigureTitle.Contains('\r')
            || reference.FigureTitle.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries).Length > 2)
            throw new InvalidDataException("Use one or two words, at most 28 characters, for the figure title.");
        if (reference.FigureSubtitle.Length > 38 || reference.FigureSubtitle.Contains('\n') || reference.FigureSubtitle.Contains('\r'))
            throw new InvalidDataException("Use one line, at most 38 characters, for the figure method subtitle.");
        if (string.IsNullOrWhiteSpace(reference.Id)) throw new InvalidDataException("A reference needs a stable ID.");
        if (!Bases.ContainsKey(reference.NormalizeTo)) throw new InvalidDataException("Choose a supported Normalize to base.");
        if (reference.Rows.Any(r => string.IsNullOrWhiteSpace(r.Label))) throw new InvalidDataException("Every reference row needs a label.");
        if (reference.Rows.Select(r => r.Label.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Count() != reference.Rows.Count)
            throw new InvalidDataException("Reference row labels must be unique.");
        if (reference.Rows.Any(r => r.Percent.HasValue && (!double.IsFinite(r.Percent.Value) || r.Percent < 0)))
            throw new InvalidDataException("A percent must be finite and at least zero, or traces.");
        if (reference.Rows.Where(r => !string.IsNullOrWhiteSpace(r.FamilyKey)).Select(r => r.FamilyKey).Distinct(StringComparer.Ordinal).Count() < 2)
            throw new InvalidDataException("Map rows to at least two distinct families.");
        if (!double.IsFinite(reference.Rows.Sum(r => r.Percent ?? 0))) throw new InvalidDataException("The input percent sum is too large.");
    }

    public static IReadOnlyList<ReferenceFamilyValue> Headline(FamilyClusterFile project, QuantManifest manifest, string normalizeTo)
    {
        if (!Bases.ContainsKey(normalizeTo)) throw new InvalidDataException("Unknown Normalize to base.");
        var view = FamilyUnobservedStudies.View(project, manifest);
        var basis = ReportCompositionBasis.Select(project, view);
        var options = Options(project);
        var study = basis.Studies.FamilyRunShares;
        var available = new Dictionary<string, double?>(StringComparer.Ordinal);
        var conflicts = new HashSet<string>(StringComparer.Ordinal);
        if (study != null)
            foreach (var family in study.Families)
            {
                if (basis.Grouping?.Contaminants.Families.Any(f => f.FamilyUserId == family.FamilyUserId) == true
                    || basis.Grouping?.ExcludedFamilies.Any(f => f.FamilyUserId == family.FamilyUserId) == true) continue;
                var mapping = basis.Map?.UserFamilies.GetValueOrDefault(family.FamilyUserId);
                if (mapping?.HasConflict == true)
                {
                    if (!string.IsNullOrEmpty(mapping.PanelFamilyKey)) conflicts.Add(FamilyColours.PanelKey(mapping.PanelFamilyKey));
                    foreach (string panelKey in mapping.PanelKeys)
                        if (!string.IsNullOrEmpty(panelKey)) conflicts.Add(FamilyColours.PanelKey(panelKey));
                    conflicts.Add(FamilyColours.UserKey(family.FamilyUserId));
                    if (basis.SourceUserIds.TryGetValue(family.FamilyUserId, out var sources))
                        foreach (int id in sources) conflicts.Add(FamilyColours.UserKey(id));
                    continue;
                }
                string key = mapping?.PanelFamilyKey is string mapped ? FamilyColours.PanelKey(mapped) : FamilyColours.UserKey(family.FamilyUserId);
                double? value = normalizeTo == "CreditedFamilies" ? family.MeanShare
                    : HtmlReportPayloadBuilder.ReadFamilyShare(new() { Kind = "family-basis", Study = basis.UsesPanel && !basis.IsIdentity ? "effective" : "source",
                        Family = family.FamilyUserId.ToString(CultureInfo.InvariantCulture), Property = normalizeTo + "/mean" }, view);
                if (available.ContainsKey(key)) throw new InvalidDataException("The headline must contain one native row per effective family.");
                available.Add(key, value * 100);
            }
        bool hasBase = available.Values.Any(v => v.HasValue);
        var rows = new List<ReferenceFamilyValue>(options.Count + conflicts.Count);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var option in options)
        {
            seen.Add(option.Key);
            if (available.TryGetValue(option.Key, out var value)) rows.Add(new(option.Key, option.Label, value));
            else if (conflicts.Contains(option.Key)) rows.Add(new(option.Key, option.Label, null, "assignment conflict"));
            else rows.Add(new(option.Key, option.Label, hasBase ? 0 : null));
        }
        foreach (string key in conflicts)
            if (seen.Add(key) && !available.ContainsKey(key)) rows.Add(new(key, key, null, "assignment conflict"));
        return rows;
    }

    public static ReferenceComparisonResult Build(FamilyClusterFile project, QuantManifest manifest, ReferenceComposition reference) =>
        Compare(reference, Headline(project, manifest, reference.NormalizeTo));

    public static IReadOnlyList<ReferenceComposition> Expand(ReferenceComposition reference)
    {
        Validate(reference);
        var result = new List<ReferenceComposition> { reference };
        if (reference.Variants.Select(v => v.Name.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Count() != reference.Variants.Count)
            throw new InvalidDataException("Mapping variant names must be unique.");
        foreach (var variant in reference.Variants)
        {
            if (string.IsNullOrWhiteSpace(variant.Name) || string.IsNullOrWhiteSpace(variant.Reason))
                throw new InvalidDataException("Every mapping variant needs a name and reason.");
            if (variant.Mappings.Keys.Any(k => !reference.Rows.Any(r => r.Label == k)))
                throw new InvalidDataException("A mapping variant refers to a row absent from the raw table.");
            var copy = new ReferenceComposition { Id = reference.Id + ":" + variant.Id, SourceReferenceId = reference.Id, Name = reference.Name + " / " + variant.Name,
                FigureTitle = reference.FigureTitle, FigureSubtitle = reference.FigureSubtitle,
                Citation = reference.Citation, BasisNote = reference.BasisNote + " Mapping variant: " + variant.Reason, NormalizeTo = reference.NormalizeTo,
                Rows = reference.Rows.Select(r => new ReferenceCompositionRow { Label = r.Label, Percent = r.Percent,
                    FamilyKey = variant.Mappings.TryGetValue(r.Label, out string? key) ? key : r.FamilyKey }).ToList() };
            Validate(copy); result.Add(copy);
        }
        return result;
    }

    /// <summary>Figure profiles share the intersection of every displayed profile. Pairwise
    /// metrics remain labelled with their own n; figure inputs are exported separately.</summary>
    public static IReadOnlyList<ReferencePlotProfile> PlotProfiles(IReadOnlyList<ReferenceComparisonResult> comparisons)
    {
        if (comparisons.Count is < 1 or > 2) throw new ArgumentException("Display one or two references per comparison figure.");
        if (comparisons.Select(r => r.Reference.NormalizeTo).Distinct(StringComparer.Ordinal).Count() != 1)
            throw new InvalidDataException("A shared comparison figure requires the same Normalize to base.");
        var common = comparisons[0].Families.Where(f => comparisons.All(r => r.Families.Any(other => other.Key == f.Key)))
            .OrderByDescending(f => f.HeadlinePercent).ThenBy(f => f.Key, StringComparer.Ordinal).ToArray();
        ReferencePlotProfile Profile(string name, string basis, Func<ReferenceComparedFamily, double> value)
        {
            double total = common.Sum(value);
            return new(name, basis, common.Select(f => new ReferencePlotValue(f.Key, f.Label, 100 * (value(f) / total))).ToArray());
        }
        var result = new List<ReferencePlotProfile> { Profile("FamilyQuant", comparisons[0].BaseName, f => f.HeadlinePercent) };
        foreach (var comparison in comparisons)
        {
            var values = comparison.Families.ToDictionary(f => f.Key, StringComparer.Ordinal);
            result.Add(Profile(comparison.Reference.Name, comparison.Reference.BasisNote, f => values[f.Key].PublishedPercent));
        }
        return result;
    }

    /// <summary>Each mapping variant replaces only its own source in a fresh three-profile
    /// intersection. The default figure's common set never supplies its denominator.</summary>
    public static IReadOnlyList<ReferenceVariantPlot> PlotVariants(IReadOnlyList<ReferenceComparisonResult> comparisons,
        IReadOnlyList<ReferenceComparisonResult> variants)
    {
        var result = new List<ReferenceVariantPlot>();
        foreach (var variant in variants)
        {
            int owner = comparisons.ToList().FindIndex(c => c.Reference.Id == variant.Reference.SourceReferenceId);
            if (owner < 0) throw new InvalidDataException("A mapping variant has no reference in this figure.");
            var substituted = comparisons.ToArray(); substituted[owner] = variant;
            result.Add(new(variant, owner + 1, PlotProfiles(substituted)));
        }
        return result;
    }

    /// <summary>For the figure's common families, first rescale every complete run to 100,
    /// then take the sample SD across those run-wise shares. The plotted point remains the
    /// rescaled arithmetic headline mean, and the whisker is centred on that point.</summary>
    public static IReadOnlyDictionary<string, ReferencePlotSpread> RunSpread(FamilyClusterFile project,
        QuantManifest manifest, IReadOnlyList<string> commonKeys, string normalizeTo)
    {
        if (commonKeys.Count == 0 || commonKeys.Distinct(StringComparer.Ordinal).Count() != commonKeys.Count)
            return new Dictionary<string, ReferencePlotSpread>(StringComparer.Ordinal);
        var view = FamilyUnobservedStudies.View(project, manifest);
        var basis = ReportCompositionBasis.Select(project, view);
        var study = basis.Studies.FamilyRunShares;
        if (study?.Runs is not { Count: > 1 }) return new Dictionary<string, ReferencePlotSpread>(StringComparer.Ordinal);
        var ids = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var family in study.Families)
        {
            var mapping = basis.Map?.UserFamilies.GetValueOrDefault(family.FamilyUserId);
            if (mapping?.HasConflict == true) continue;
            string key = mapping?.PanelFamilyKey is string panelKey ? FamilyColours.PanelKey(panelKey) : FamilyColours.UserKey(family.FamilyUserId);
            if (commonKeys.Contains(key, StringComparer.Ordinal) && !ids.TryAdd(key, family.FamilyUserId))
                throw new InvalidDataException("A plotted panel family has more than one native effective row.");
        }
        if (commonKeys.Any(key => !ids.ContainsKey(key))) return new Dictionary<string, ReferencePlotSpread>(StringComparer.Ordinal);
        var shares = commonKeys.ToDictionary(key => key, _ => new List<double>(), StringComparer.Ordinal);
        foreach (var run in study.Runs)
        {
            var values = new Dictionary<string, double>(StringComparer.Ordinal);
            foreach (string key in commonKeys)
            {
                int id = ids[key];
                double? share = normalizeTo == "CreditedFamilies"
                    ? study.Families.Single(f => f.FamilyUserId == id).Runs.SingleOrDefault(r => r.Run == run.Run)?.ShareOfAssignedSignal
                    : HtmlReportPayloadBuilder.ReadFamilyShare(new() { Kind = "family-basis", Study = basis.UsesPanel && !basis.IsIdentity ? "effective" : "source",
                        Family = id.ToString(CultureInfo.InvariantCulture), Property = normalizeTo, Run = run.Run }, view);
                if (!share.HasValue || !double.IsFinite(share.Value) || share < 0)
                    return new Dictionary<string, ReferencePlotSpread>(StringComparer.Ordinal);
                values.Add(key, share.Value);
            }
            double total = values.Values.Sum();
            if (!double.IsFinite(total) || total <= 0) return new Dictionary<string, ReferencePlotSpread>(StringComparer.Ordinal);
            foreach (string key in commonKeys) shares[key].Add(100 * values[key] / total);
        }
        return shares.ToDictionary(pair => pair.Key, pair =>
        {
            double mean = pair.Value.Average();
            double sd = Math.Sqrt(pair.Value.Sum(value => Math.Pow(value - mean, 2)) / (pair.Value.Count - 1));
            return new ReferencePlotSpread(pair.Key, sd, pair.Value.Count);
        }, StringComparer.Ordinal);
    }

    public static ReferenceComparisonResult Compare(ReferenceComposition reference, IReadOnlyList<ReferenceFamilyValue> headline)
    {
        Validate(reference);
        if (headline.Any(f => f.HeadlinePercent.HasValue && (!double.IsFinite(f.HeadlinePercent.Value) || f.HeadlinePercent < 0)))
            throw new InvalidDataException("A native headline value is invalid.");
        var native = headline.ToDictionary(f => f.Key, StringComparer.Ordinal);
        var sums = reference.Rows.Where(r => r.FamilyKey != null && r.Percent.HasValue).GroupBy(r => r.FamilyKey!, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.Sum(r => r.Percent!.Value), StringComparer.Ordinal);
        var common = native.Values.Where(f => f.UnavailableReason == null && f.HeadlinePercent > 0 && sums.GetValueOrDefault(f.Key) > 0)
            .OrderByDescending(f => f.HeadlinePercent).ThenBy(f => f.Key, StringComparer.Ordinal).ToArray();
        double totalA = common.Sum(f => f.HeadlinePercent!.Value), totalB = common.Sum(f => sums[f.Key]);
        if (!double.IsFinite(totalA) || !double.IsFinite(totalB)) throw new InvalidDataException("A comparison total is too large.");
        var families = common.Select(f =>
        {
            double a = 100 * (f.HeadlinePercent!.Value / totalA), b = 100 * (sums[f.Key] / totalB);
            double ratio = a / b;
            return new ReferenceComparedFamily(f.Key, f.Label, f.HeadlinePercent.Value, sums[f.Key], a, b, a - b, double.IsFinite(ratio) ? ratio : null);
        }).ToArray();
        var included = common.Select(f => f.Key).ToHashSet(StringComparer.Ordinal);
        var excluded = new List<ReferenceExcludedRow>();
        foreach (var row in reference.Rows)
        {
            string? reason = !row.Percent.HasValue ? "traces, not compared" : row.FamilyKey == null ? "Unmapped reference row"
                : !native.TryGetValue(row.FamilyKey, out var f) ? "Mapped family is no longer in this project"
                : f.UnavailableReason != null ? f.UnavailableReason
                : !f.HeadlinePercent.HasValue ? "FamilyQuant value unavailable on the selected base"
                : f.HeadlinePercent <= 0 ? "FamilyQuant value is zero; not observed on the selected base"
                : sums.GetValueOrDefault(row.FamilyKey) <= 0 ? "Summed reference percent is zero" : null;
            if (reason != null) excluded.Add(new(row.Label, row.FamilyKey, row.Percent, reason));
        }
        foreach (var f in headline.Where(f => f.HeadlinePercent > 0 && !included.Contains(f.Key) && !sums.ContainsKey(f.Key)))
            excluded.Add(new(f.Label, f.Key, null, "No numeric reference row maps to this FamilyQuant family"));
        double? rho = families.Length < 3 ? null : Spearman(families.Select(f => f.HeadlinePercent).ToArray(), families.Select(f => f.PublishedPercent).ToArray());
        return new(reference, Bases[reference.NormalizeTo], reference.Rows.Sum(r => r.Percent ?? 0), families, excluded,
            families.Length > 0 ? families.Sum(f => Math.Min(f.FamilyQuantPercent, f.ReferencePercent)) : null, rho,
            families.Length < 3 ? "not computed (n < 3)" : rho.HasValue ? "computed" : "not computed (constant ranks)");
    }

    private static double? Spearman(double[] a, double[] b)
    {
        double[] Ranks(double[] values)
        {
            int[] order = Enumerable.Range(0, values.Length).OrderBy(i => values[i]).ToArray();
            var ranks = new double[values.Length];
            for (int first = 0; first < order.Length;)
            {
                int last = first + 1;
                while (last < order.Length && values[order[last]] == values[order[first]]) last++;
                double rank = (first + 1 + last) / 2d;
                for (int i = first; i < last; i++) ranks[order[i]] = rank;
                first = last;
            }
            return ranks;
        }
        double[] x = Ranks(a), y = Ranks(b);
        double mx = x.Average(), my = y.Average(), xy = 0, xx = 0, yy = 0;
        for (int i = 0; i < x.Length; i++) { double dx = x[i] - mx, dy = y[i] - my; xy += dx * dy; xx += dx * dx; yy += dy * dy; }
        return xx > 0 && yy > 0 ? Math.Clamp(xy / Math.Sqrt(xx * yy), -1, 1) : null;
    }
}
