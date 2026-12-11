using FamilyQuant.DeNovo;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace FamilyQuant;

public static partial class PeptideSharingStudy
{
    private static string VerifyFallbackFamilySignal(FamilyPeptideAttribution attribution, QuantManifest manifest, string membership)
    {
        var stored = manifest.FamilyRunShares;
        if (stored == null) return "No stored family run-share table was available for a signal-parity comparison; this is recomputation, not reuse.";
        const string refresh = "Run a fresh Quantify with the current FamilyQuant build before computing peptide sharing.";
        if (!string.IsNullOrWhiteSpace(stored.MembershipSha256) && !string.Equals(stored.MembershipSha256, membership, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Recomputed attribution cannot be verified against a family table with different family membership. " + refresh);
        if (stored.Policy != SharedPeptidePolicy.FamilyUnique)
            throw new InvalidDataException("The legacy family table does not store family-unique per-family/run signal under its " + stored.Policy
                + " policy, so fallback family-unique parity cannot be verified. " + refresh);
        var current = FamilyCompositionStudy.BuildRunShares(attribution,
            stored.Runs.Select(r => r.Run).Concat(stored.Families.SelectMany(f => f.Runs).Select(r => r.Run)).Concat(manifest.PerRunTic.Keys), SharedPeptidePolicy.FamilyUnique);
        var oldFamilies = stored.Families.ToDictionary(f => f.FamilyUserId);
        var newFamilies = current.Families.ToDictionary(f => f.FamilyUserId);
        var runs = stored.Runs.Select(r => r.Run).Concat(current.Runs.Select(r => r.Run)).Select(DeNovoReconciler.NormalizeRunName)
            .Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase).ToArray();
        var differences = new List<(int Family, string Run, double Stored, double Current, double Difference)>();
        foreach (int family in oldFamilies.Keys.Concat(newFamilies.Keys).Distinct().Order())
        {
            var oldRows = oldFamilies.TryGetValue(family, out var oldFamily) ? oldFamily.Runs.ToDictionary(r => DeNovoReconciler.NormalizeRunName(r.Run), StringComparer.OrdinalIgnoreCase) : null;
            var newRows = newFamilies.TryGetValue(family, out var newFamily) ? newFamily.Runs.ToDictionary(r => DeNovoReconciler.NormalizeRunName(r.Run), StringComparer.OrdinalIgnoreCase) : null;
            foreach (string run in runs)
            {
                if (oldRows != null && !oldRows.ContainsKey(run))
                    throw new InvalidDataException("The stored family table has no signal row for family " + family.ToString(CultureInfo.InvariantCulture)
                        + " in run '" + run + "'; fallback parity is unavailable. " + refresh);
                double before = oldRows?.GetValueOrDefault(run)?.Signal ?? 0;
                double after = newRows?.GetValueOrDefault(run)?.Signal ?? 0;
                if (!double.IsFinite(before) || !double.IsFinite(after))
                    throw new InvalidDataException("A stored or recomputed family signal is not finite; fallback parity is unavailable. " + refresh);
                double difference = Math.Abs(after - before);
                bool disagrees = before == 0 || after == 0 ? before != after
                    : difference / Math.Max(Math.Abs(before), Math.Abs(after)) > 1e-10;
                if (disagrees) differences.Add((family, run, before, after, difference));
            }
        }
        if (differences.Count > 0)
        {
            var largest = differences.OrderByDescending(d => d.Difference).ThenBy(d => d.Family).ThenBy(d => d.Run, StringComparer.OrdinalIgnoreCase).First();
            throw new InvalidDataException("Recomputed peptide-to-family attribution disagrees with the stored family-unique table. Largest absolute difference: "
                + largest.Difference.ToString("R", CultureInfo.InvariantCulture) + " ion-current units at family " + largest.Family.ToString(CultureInfo.InvariantCulture)
                + ", run '" + largest.Run + "' (stored " + largest.Stored.ToString("R", CultureInfo.InvariantCulture) + ", recomputed "
                + largest.Current.ToString("R", CultureInfo.InvariantCulture) + "). Affected families: "
                + string.Join(", ", differences.Select(d => d.Family).Distinct().Order().Select(id => id.ToString(CultureInfo.InvariantCulture))) + ". " + refresh);
        }
        return "Recomputed attribution agrees with the stored family-unique signal for every family and run within relative numerical rounding tolerance 1e-10; no stored family mapping was reused.";
    }
}
