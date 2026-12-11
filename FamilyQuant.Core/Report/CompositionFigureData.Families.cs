using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace FamilyQuant.Report;

public sealed partial class CompositionFigureData
{
    private static (double? Mean, double? Sd, int N) Statistics(IEnumerable<double?> source, bool complete = true)
    {
        double?[] values = source.ToArray();
        if (values.Any(v => v.HasValue && !double.IsFinite(v.Value))) throw new InvalidDataException("A stored composition value is non-finite.");
        double[] available = values.Where(v => v.HasValue).Select(v => v!.Value).ToArray();
        if (available.Length == 0 || complete && available.Length != values.Length) return (null, null, available.Length);
        double mean = 0, m2 = 0; int n = 0;
        foreach (double value in available) { n++; double delta = value - mean; mean += delta / n; m2 += delta * (value - mean); }
        return (mean, n > 1 ? Math.Sqrt(Math.Max(0, m2 / (n - 1))) : null, n);
    }

    private static (IReadOnlyList<CompositionFigureRow> Rows, IReadOnlyList<CompositionFigureRow> All) FamilyRows(
        FamilyClusterFile project, QuantManifest manifest, ReportCompositionBasis basis, int topN)
    {
        var source = basis.Studies.FamilyRunShares ?? throw new InvalidDataException("Compute and save native family run shares before drawing composition.");
        var grouping = basis.Grouping ?? throw new InvalidDataException("The stored family report grouping is unavailable.");
        if (source.Policy != SharedPeptidePolicy.FamilyUnique) throw new InvalidDataException("The composition figure requires the stored family-unique policy.");
        if (source.Runs.Count == 0 || source.Runs.Any(r => !double.IsFinite(r.AssignedSignal) || r.AssignedSignal < 0
            || !double.IsFinite(r.MeasuredSignal) || r.MeasuredSignal < 0 || r.AssignedSignal > r.MeasuredSignal + 1e-10 * Math.Max(1, r.MeasuredSignal)))
            throw new InvalidDataException("Stored family run bases are empty or invalid.");
        if (source.Runs.Select(r => r.Run).Distinct(StringComparer.OrdinalIgnoreCase).Count() != source.Runs.Count)
            throw new InvalidDataException("Stored family shares repeat a run.");
        var colours = JsonSerializer.Deserialize<FamilyColours>(JsonSerializer.Serialize(project.FamilyColours ?? new FamilyColours()))!;
        string Key(int id) => basis.Map?.UserFamilies.GetValueOrDefault(id)?.PanelFamilyKey is string panel
            ? FamilyColours.PanelKey(panel) : FamilyColours.UserKey(id);
        colours.Ensure(FamilyColours.Headline(project, manifest));
        IReadOnlyList<CompositionRunValue> Runs(IEnumerable<FamilyRunShare> rows)
        {
            var byRun = rows.ToDictionary(r => r.Run, StringComparer.OrdinalIgnoreCase);
            return source.Runs.Select(total =>
            {
                if (!byRun.TryGetValue(total.Run, out var row)) throw new InvalidDataException("A stored family lacks a run.");
                if (!double.IsFinite(row.Signal) || row.Signal < 0 || row.IdentifiedSignal is double id && (!double.IsFinite(id) || id < 0 || id > row.Signal + 1e-9 * Math.Max(1, row.Signal)))
                    throw new InvalidDataException("Stored identified/de novo family parts are invalid.");
                if (row.ShareOfAssignedSignal is double share && (!double.IsFinite(share) || share < 0 || total.AssignedSignal <= 0
                    || Math.Abs(share - row.Signal / total.AssignedSignal) > 1e-10)) throw new InvalidDataException("A stored assigned share has a different denominator.");
                return new CompositionRunValue(total.Run, row.ShareOfAssignedSignal,
                    row.IdentifiedSignal.HasValue && total.AssignedSignal > 0 ? row.IdentifiedSignal / total.AssignedSignal : null);
            }).ToArray();
        }
        // measured: the stored mean of per-run shares of the measured base (PU1's PSM and de novo base), for panel B.
        CompositionFigureRow Row(string key, string label, string kind, IReadOnlyList<int> ids, string colour,
            IReadOnlyList<CompositionRunValue> runs, double? mean, double? sd, double? cv, double? measured)
        {
            if (new[] { mean, sd, cv }.Any(v => v.HasValue && (!double.IsFinite(v.Value) || v.Value < 0))) throw new InvalidDataException("A stored family statistic is invalid.");
            var identified = Statistics(runs.Select(r => r.IdentifiedFraction));
            var deNovo = Statistics(runs.Select(r => r.Fraction.HasValue && r.IdentifiedFraction.HasValue ? r.Fraction - r.IdentifiedFraction : null));
            return new(key, ProteinNameFormatting.ForNewOutput(label), kind, ids, colour, runs, mean, sd, cv, identified.Mean, deNovo.Mean, measured);
        }
        var contaminantIds = grouping.Contaminants.Families.Select(f => f.FamilyUserId).ToHashSet();
        var conflictIds = grouping.ConflictFamilies.Select(f => f.Family.FamilyUserId).ToHashSet();
        var all = source.Families.Select(f => Row(Key(f.FamilyUserId), basis.Labels.GetValueOrDefault(f.FamilyUserId) ?? "Family " + f.FamilyUserId,
            contaminantIds.Contains(f.FamilyUserId) ? "Contaminants" : conflictIds.Contains(f.FamilyUserId) ? "Assignment conflicts" : "Family",
            new[] { f.FamilyUserId }, contaminantIds.Contains(f.FamilyUserId) ? FamilyColours.Neutral("contaminants")
                : conflictIds.Contains(f.FamilyUserId) ? FamilyColours.Neutral("others") : colours.Get(Key(f.FamilyUserId)),
            Runs(f.Runs), f.MeanShare, f.StandardDeviation, f.CoefficientOfVariation, f.MeanShareOfMeasuredSignal)).ToArray();
        var shown = grouping.ListedFamilies.Where(f => f.MeanShare > .01).OrderByDescending(f => f.MeanShare).ThenBy(f => f.FamilyUserId).Take(topN).ToArray();
        var shownIds = shown.Select(f => f.FamilyUserId).ToHashSet();
        var selected = shown.Select(f => all.Single(r => r.FamilyIds[0] == f.FamilyUserId)).ToList();
        void Aggregate(string key, string label, string kind, IEnumerable<FamilyRunShareSummary> members, string colour, bool always)
        {
            var list = members.ToArray(); var combined = FamilyReportThreshold.Combine(source, list);
            if (!always && combined.Runs.All(r => r.Signal == 0)) return;
            selected.Add(Row(key, label, kind, list.Select(f => f.FamilyUserId).ToArray(), colour, Runs(combined.Runs),
                combined.AssignedStatistics.Mean, combined.AssignedStatistics.StandardDeviation, combined.AssignedStatistics.CoefficientOfVariation,
                combined.MeasuredStatistics.Mean));
        }
        Aggregate("others", "Others", "Others", grouping.OtherFamilies.Concat(grouping.ListedFamilies.Where(f => !shownIds.Contains(f.FamilyUserId))), FamilyColours.Neutral("others"), true);
        Aggregate("contaminants", "Contaminants", "Contaminants", grouping.Contaminants.Families, FamilyColours.Neutral("contaminants"), true);
        Aggregate("conflicts", "Assignment conflicts", "Assignment conflicts", grouping.ConflictFamilies.Select(f => f.Family), FamilyColours.Neutral("others"), false);
        if (grouping.ExcludedFamilies.Any(f => f.Runs.Any(r => r.Signal > 0))) throw new InvalidDataException("Resolve positive credit in excluded family-list rows before a 100 percent composition figure.");
        foreach (var run in source.Runs.Where(r => r.AssignedSignal > 0))
            if (Math.Abs(selected.Sum(row => row.Runs.Single(r => r.Run == run.Run).Fraction ?? 0) - 1) > 1e-10)
                throw new InvalidDataException("Stored composition does not close on the native assigned denominator.");
        return (selected, all);
    }

    private static (CompositionSubclassPartition? Partition, string Reason) SubclassPartition(ReportCompositionBasis basis)
    {
        var candidates = new List<CompositionSubclassPartition>();
        foreach (var family in basis.Studies.FamilySubclassParts?.Families ?? new())
        {
            var parent = basis.Studies.FamilyRunShares?.Families.SingleOrDefault(f => f.FamilyUserId == family.FamilyUserId);
            if (parent == null || Math.Abs(parent.PooledSignal - family.FamilySignal) > 1e-10 * Math.Max(1, parent.PooledSignal)) continue;
            string? Category(FamilySignalPart part)
            {
                if (part.IsUnresolved) return "Not resolved";
                string name = part.Label.Trim().ToLowerInvariant();
                return name is "snaclec" or "snaclecs" ? "Snaclec" : name is "true lectin" or "true lectins" ? "True lectin" : null;
            }
            if (!(family.FamilySignal > 0) || !double.IsFinite(family.FamilySignal) || family.Parts.Any(p => Category(p) == null
                || !double.IsFinite(p.Signal) || p.Signal < 0 || !double.IsFinite(p.ShareOfFamily) || Math.Abs(p.ShareOfFamily - p.Signal / family.FamilySignal) > 1e-10)) continue;
            if (!family.Parts.Any(p => Category(p) == "Snaclec") || !family.Parts.Any(p => Category(p) == "True lectin") || !family.Parts.Any(p => p.IsUnresolved)
                || Math.Abs(family.Parts.Sum(p => p.Signal) - family.FamilySignal) > 1e-10 * family.FamilySignal) continue;
            var parts = new[] { "Snaclec", "True lectin", "Not resolved" }.Select(label => new CompositionSubclassPart(label,
                family.Parts.Where(p => Category(p) == label).Sum(p => p.Signal), family.Parts.Where(p => Category(p) == label).Sum(p => p.ShareOfFamily))).ToArray();
            candidates.Add(new(family.FamilyUserId, basis.Labels.GetValueOrDefault(family.FamilyUserId) ?? "Family", family.FamilySignal, parts));
        }
        return candidates.Count == 1 ? (candidates[0], "") : (null, candidates.Count == 0
            ? "Panel C omitted: no clean stored snaclec / true lectin / not resolved partition is available."
            : "Panel C omitted: more than one stored partition matches the requested subclass labels.");
    }
}
