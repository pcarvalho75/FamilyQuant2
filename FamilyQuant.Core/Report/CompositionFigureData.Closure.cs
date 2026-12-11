using FamilyQuant.DeNovo;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace FamilyQuant.Report;

public sealed partial class CompositionFigureData
{
    private static void VerifyFamilyCredit(ReportCompositionBasis basis, IReadOnlyList<CompositionFigureRow> families, CompositionFigureInputs inputs)
    {
        if (inputs.OwnershipStudy is not { } study) return;
        if (!basis.IsIdentity && !study.UsesPanelFamilies) throw new InvalidDataException("PU1 and composition use different family units.");
        var eligible = families.Where(row => row.Kind == "Family").SelectMany(row => row.FamilyIds).ToHashSet();
        foreach (var family in basis.Studies.FamilyRunShares!.Families.Where(row => eligible.Contains(row.FamilyUserId)))
        {
            var series = study.Series.SingleOrDefault(s => s.Basis == "PSM and de novo" && s.Population == "Ion current"
                && s.Metric == "Family-unique" && s.FamilyUserId == family.FamilyUserId);
            foreach (var run in family.Runs)
            {
                var reading = series?.Runs.SingleOrDefault(r => string.Equals(r.Run, run.Run, StringComparison.OrdinalIgnoreCase));
                if (reading == null && run.Signal == 0) continue;
                if (reading == null || Math.Abs(reading.Numerator - run.Signal) > 1e-10 * Math.Max(1, run.Signal))
                    throw new InvalidDataException("PU1 and stored composition disagree on family " + family.FamilyUserId.ToString(CultureInfo.InvariantCulture) + ", run " + run.Run + ". Use outputs from the same canonical run.");
            }
        }
    }

    private static CompositionClosureRow Missing(string key, string label, IReadOnlyList<string> runs, string reason, string unit = "%") =>
        new(key, label, runs.Select(run => new CompositionClosureReading(run, null, null, null, "NA")).ToArray(), null, null, 0, "NA", "NA", unit, reason);

    private static IReadOnlyList<CompositionClosureRow> ClosureRows(FamilyRunSharesResult shares, CompositionFigureInputs inputs)
    {
        var names = shares.Runs.Select(r => r.Run).ToArray();
        if (inputs.Closure == null) return CompositionFigureInputs.ClosureKeys.Select(key => Missing(key,
            key == "Family-unique" ? "Families" : key == PeptideSharingStudy.AssignmentConflicts ? "Assignment conflicts" : key,
            names, "PU1 input is absent; measured-base partition is unavailable.")).ToArray();
        foreach (var row in inputs.Closure)
        {
            if (row.Runs.Count != names.Length || row.Runs.Any(r => !names.Contains(r.Run, StringComparer.OrdinalIgnoreCase)))
                throw new InvalidDataException("PU1 closure and stored family shares have different run sets.");
            foreach (var reading in row.Runs)
            {
                var run = shares.Runs.Single(r => string.Equals(r.Run, reading.Run, StringComparison.OrdinalIgnoreCase));
                if (reading.Base is not double denominator || !double.IsFinite(denominator) || denominator < 0
                    || Math.Abs(denominator - run.MeasuredSignal) > 1e-10 * Math.Max(1, run.MeasuredSignal))
                    throw new InvalidDataException("PU1 closure and stored composition have different measured bases.");
                if (reading.Numerator is not double numerator || !double.IsFinite(numerator) || numerator < 0
                    || numerator > denominator + 1e-10 * Math.Max(1, denominator)
                    || denominator > 0 && (!reading.Fraction.HasValue || Math.Abs(reading.Fraction.Value - numerator / denominator) > 1e-10)
                    || denominator == 0 && reading.Fraction.HasValue)
                    throw new InvalidDataException("PU1 closure contains an inconsistent reading.");
            }
        }
        foreach (string run in names)
        {
            var rows = inputs.Closure.Select(row => row.Runs.Single(r => string.Equals(r.Run, run, StringComparison.OrdinalIgnoreCase))).ToArray();
            if (rows.All(r => r.Fraction.HasValue) && Math.Abs(rows.Sum(r => r.Fraction!.Value) - 1) > 1e-10)
                throw new InvalidDataException("PU1 closure does not sum to one on its recorded measured base.");
            var total = shares.Runs.Single(r => r.Run == run);
            var credited = inputs.Closure.Where(r => r.Key is "Family-unique" or "Contaminants" || r.Key == PeptideSharingStudy.AssignmentConflicts)
                .Sum(row => row.Runs.Single(r => string.Equals(r.Run, run, StringComparison.OrdinalIgnoreCase)).Numerator ?? 0);
            if (Math.Abs(credited - total.AssignedSignal) > 1e-10 * Math.Max(1, total.AssignedSignal))
                throw new InvalidDataException("PU1 closure and stored family shares have different credited signal.");
        }
        return inputs.Closure;
    }

    private static (CompositionClosureRow Row, IReadOnlyList<CompositionOwnershipCount> Counts) MovedOverlay(
        FamilyClusterFile project, QuantManifest manifest, ReportCompositionBasis basis, IReadOnlyList<CompositionFigureRow> families,
        IReadOnlyList<CompositionClosureRow> closure, CompositionFigureInputs inputs)
    {
        var runNames = basis.Studies.FamilyRunShares!.Runs.Select(r => r.Run).ToArray();
        const string key = "CF1 moved (exactly owned subset)";
        if (inputs.MovedProteins == null) return (Missing(key, key, runNames, "CF1 moves input is absent."), Array.Empty<CompositionOwnershipCount>());
        if (inputs.OwnershipStudy == null || inputs.Closure == null) return (Missing(key, key, runNames,
            "Current stored PU1 representative ownership and its measured base are required."), Array.Empty<CompositionOwnershipCount>());
        var study = inputs.OwnershipStudy;
        if (!basis.IsIdentity && !study.UsesPanelFamilies) return (Missing(key, key, runNames,
            "Stored PU1 ownership does not use the current effective panel families."), Array.Empty<CompositionOwnershipCount>());
        string Fold(string sequence) => DeNovoReconciler.NormalizeSequence(sequence).Replace('I', 'L');
        var exact = (manifest.FamilyPeptideLocalization?.Segments ?? new()).Where(s => s.MatchKind == PeptideLocalizationMatchKind.ExactContainment)
            .GroupBy(s => (s.Side, Sequence: Fold(s.NormalizedSequence))).ToDictionary(g => g.Key,
                g => g.Select(s => s.ProteinIdentifier).Distinct(StringComparer.Ordinal).ToArray());
        var proteins = project.MyExtendedFastaItems.Where(p => !SequenceLabels.IsDecoy(p.SequenceIdentifier))
            .GroupBy(p => p.SequenceIdentifier, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.Count(), StringComparer.Ordinal);
        var eligible = families.Where(f => f.Kind == "Family").SelectMany(f => f.FamilyIds).ToHashSet();
        var readings = new List<CompositionClosureReading>(); var counts = new List<CompositionOwnershipCount>();
        foreach (string run in runNames)
        {
            double signal = 0; int unresolved = 0, ambiguousMoved = 0;
            foreach (var rep in study.Representatives.Where(r => string.Equals(r.Run, run, StringComparison.OrdinalIgnoreCase)
                && r.Families.Count == 1 && eligible.Contains(r.Families[0])))
            {
                if (!double.IsFinite(rep.Envelope) || rep.Envelope < 0) throw new InvalidDataException("Stored PU1 representative current is invalid.");
                string[] candidates = rep.Side == NativeQuantFractions.SideIdentified
                    ? exact.GetValueOrDefault((rep.Side, Fold(rep.Sequence))) ?? Array.Empty<string>()
                    : study.DeNovoBestProteinIds.GetValueOrDefault(rep.Sequence)?.Distinct(StringComparer.Ordinal).ToArray() ?? Array.Empty<string>();
                if (rep.ProteinCount != 1 || candidates.Length != 1 || proteins.GetValueOrDefault(candidates[0]) != 1)
                {
                    unresolved++;
                    if (candidates.Length > 1 && candidates.Any(inputs.MovedProteins.Contains)) ambiguousMoved++;
                    continue;
                }
                if (inputs.MovedProteins.Contains(candidates[0])) signal += rep.Envelope;
            }
            var source = closure.Single(row => row.Key == "Family-unique").Runs.Single(r => string.Equals(r.Run, run, StringComparison.OrdinalIgnoreCase));
            if (source.Numerator is double family && signal > family + 1e-10 * Math.Max(1, family))
                throw new InvalidDataException("CF1 exactly owned signal exceeds the PU1 family-unique signal.");
            double? fraction = source.Base > 0 ? signal / source.Base : null;
            readings.Add(new(run, signal, source.Base, fraction, fraction.HasValue ? (100 * fraction.Value).ToString("F6", CultureInfo.InvariantCulture) : "NA"));
            counts.Add(new(run, unresolved, ambiguousMoved));
        }
        var stats = Statistics(readings.Select(r => r.Fraction), complete: false);
        string Display(double? value) => value.HasValue ? (100 * value.Value).ToString("F6", CultureInfo.InvariantCulture) : "NA";
        string reason = "Subset only. Credited representatives with ambiguous or unavailable protein ownership are excluded, never divided; see ownership_counts.csv."
            + " Unmatched moved identifiers: " + inputs.MovedProteins.Count(id => proteins.GetValueOrDefault(id) != 1).ToString(CultureInfo.InvariantCulture) + ".";
        return (new(key, key, readings, stats.Mean, stats.Sd, stats.N, Display(stats.Mean), Display(stats.Sd), "%", reason), counts);
    }

    private static CompositionClosureRow DecoyRow(IReadOnlyList<string> runs, CompositionFigureInputs inputs)
    {
        const string key = "Decoy PSMs fall in unattributed";
        if (inputs.Decoys == null) return Missing(key, key, runs, "Decoy-check input is absent; per-run decoy current is unavailable.", "PSMs");
        var summary = inputs.Decoys;
        var readings = runs.Select(run => new CompositionClosureReading(run, null, null, null, "NA")).ToList();
        readings.Add(new("Across runs", summary.DecoyOnlyPsms, null, null, summary.DecoyOnlyPsms.ToString(CultureInfo.InvariantCulture)));
        return new(key, key, readings, null, null, 0, "NA", "NA", "PSMs",
            "Native decoy check passed: " + summary.DecoyOnlyPsms.ToString(CultureInfo.InvariantCulture) + " decoy-only and "
            + summary.MixedPsms.ToString(CultureInfo.InvariantCulture) + " mixed PSMs globally; zero decoy-only PSMs reach a family. "
            + "Decoy-only PSMs fall in unattributed when they contribute credited representative signal; mixed calls are not included in that statement. The summary provides no per-run current or sample SD.");
    }
}
