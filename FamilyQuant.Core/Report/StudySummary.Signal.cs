using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace FamilyQuant.Report;

public static partial class StudySummary
{
    private sealed partial class Builder
    {
        private void Tic(FamilyRunSharesResult? study, string? problem)
        {
            const string basis = "Measured peptide signal / recorded RAW TIC";
            var values = new List<double>();
            foreach (var run in study?.Runs ?? new())
            {
                string? why = problem ?? (run.TotalIonCurrent is not > 0 || !double.IsFinite(run.TotalIonCurrent.Value)
                    || !double.IsFinite(run.MeasuredSignal) || run.MeasuredSignal < 0 ? "positive TIC and finite measured signal are not both recorded." : null);
                double? value = run.TotalIonCurrent > 0 ? 100 * run.MeasuredSignal / run.TotalIonCurrent : null;
                Number("measured_signal_tic_percent", basis, "run=" + run.Run, value, "percent", "FamilyRunShares.Runs",
                    "Stored measured peptide signal divided by this run's recorded total ion current; not the assigned-family signal.", why);
                if (why == null && value.HasValue) values.Add(value.Value);
            }
            string? missing = problem ?? (study!.Runs.Count == 0 || values.Count != study.Runs.Count ? "not every run has both recorded quantities." : null);
            Number("measured_signal_tic_percent_mean", basis, All, values.Count > 0 ? values.Average() : null, "percent", "FamilyRunShares.Runs", "Arithmetic mean of every stored run's measured-signal/TIC ratio.", missing);
            Number("measured_signal_tic_percent_pooled", basis, All, study?.Runs.Sum(r => r.TotalIonCurrent) > 0
                ? 100 * study.Runs.Sum(r => r.MeasuredSignal) / study.Runs.Sum(r => r.TotalIonCurrent) : null, "percent", "FamilyRunShares.Runs", "Sum of measured signal / sum of recorded TIC; distinct from the run mean.", missing);
        }

        private void Sensitivity()
        {
            const string basis = "SplitEqually minus FamilyUnique shares of measured signal";
            var study = manifest.FamilySensitivity;
            string? problem = study == null ? "the sensitivity study was not stored."
                : FamilyStudyMembership.Problem(project, new QuantManifest { FamilyMapping = manifest.FamilyMapping, FamilySensitivity = study });
            if (problem == null)
                try { FamilySensitivityTable.Validate(study!); }
                catch (InvalidDataException error) { problem = error.Message; }
            if (problem != null)
            {
                Number("split_policy_max_change", basis, All, null, "percentage points", "FamilySensitivity", "Maximum absolute per-family difference between the two stored policy shares within each computed cutoff variant.", problem);
                return;
            }
            var maxima = new List<double>();
            foreach (var variant in study!.Variants)
            {
                var unique = variant.Policies.Single(p => p.Policy == SharedPeptidePolicy.FamilyUnique);
                var split = variant.Policies.Single(p => p.Policy == SharedPeptidePolicy.SplitEqually);
                string? why = unique.MeasuredSignal <= 0 || split.MeasuredSignal != unique.MeasuredSignal ? "policy denominators are zero or disagree." : null;
                double difference = unique.Families.Select(f => f.FamilyUserId).Union(split.Families.Select(f => f.FamilyUserId))
                    .Select(id => 100 * Math.Abs((unique.Families.SingleOrDefault(f => f.FamilyUserId == id)?.ShareOfMeasuredSignal ?? 0)
                        - (split.Families.SingleOrDefault(f => f.FamilyUserId == id)?.ShareOfMeasuredSignal ?? 0))).DefaultIfEmpty(0).Max();
                Number("split_policy_max_change", basis, "variant=" + variant.Key, difference, "percentage points", "FamilySensitivity",
                    "Maximum absolute per-family policy difference for this stored cutoff variant; both shares use the same measured-signal base.", why);
                if (why == null) maxima.Add(difference);
            }
            Number("split_policy_max_change", basis, All, maxima.Count > 0 ? maxima.Max() : null, "percentage points", "FamilySensitivity",
                "Largest within-variant absolute policy change among all stored cutoff variants; no cross-cutoff subtraction.",
                maxima.Count != study.Variants.Count ? "a stored variant has an unavailable policy comparison." : null);
        }

        private void World()
        {
            var study = manifest.FamilyWorldResult;
            string? problem = study == null ? "the FamilyWorld study was not stored."
                : study.Outcomes.Count == 0 ? "the stored outcome table is empty." : study.Outcomes.Any(o => !double.IsFinite(o.Envelope) || o.Envelope < 0)
                    || !double.IsFinite(study.ResidualEnvelope) || study.ResidualEnvelope < 0
                    || !double.IsFinite(study.MeasuredTotalEnvelope) || study.MeasuredTotalEnvelope < 0 ? "an outcome signal or measured/residual base is invalid." : null;
            double? credited = study?.Outcomes.Where(o => o.Outcome == nameof(FamilyWorldOutcome.Credited)).Sum(o => o.Envelope);
            Number("family_world_credited_percent", "FamilyWorld residual de novo signal", All, study?.ResidualEnvelope > 0 ? 100 * credited / study.ResidualEnvelope : null,
                "percent", "FamilyWorldResult.Outcomes", "Stored Credited outcome signal / residual de novo signal entering FamilyWorld; not a share of all measured signal.", problem);
            Number("family_world_credited_measured_percent", "All measured peptide signal", All, study?.MeasuredTotalEnvelope > 0 ? 100 * credited / study.MeasuredTotalEnvelope : null,
                "percent", "FamilyWorldResult.Outcomes", "Stored Credited outcome signal / the FamilyWorld table's full measured peptide-signal base.", problem);
            foreach (var count in new[] { ("family_world_known_right", study?.KnownRight), ("family_world_known_landed", study?.KnownLanded), ("family_world_known_total", study?.KnownPairs) })
                Number(count.Item1, "FamilyWorld known-answer pairs", All, count.Item2, "pairs", "FamilyWorldResult",
                    "Stored known-answer count at the recorded minimum tag length; right, landed and total remain separate.",
                    study == null ? "the FamilyWorld study was not stored." : study.KnownRight < 0 || study.KnownLanded < study.KnownRight || study.KnownPairs < study.KnownLanded ? "known-answer counts are inconsistent." : null);
            var fresh = study?.Composition.Where(f => f.Kind == FamilyWorldCompositionRow.UniProtKind && f.CuratedUserIds.Count == 0).ToArray();
            Number("family_world_max_new_family_measured_percent", "All measured peptide signal", All,
                fresh?.Length > 0 && study!.MeasuredTotalEnvelope > 0 ? 100 * fresh.Max(f => f.TotalEnvelope) / study.MeasuredTotalEnvelope : null,
                "percent", "FamilyWorldResult.Composition", "Largest measured-signal share of a UniProt-family row with no curated UserID members.",
                study == null ? "the FamilyWorld study was not stored." : fresh!.Length == 0 ? "no new-family composition row is stored." : null);
        }
    }
}
