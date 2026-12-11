using FamilyQuant.Evidence;
using System;
using System.Collections.Generic;
using System.Linq;

namespace FamilyQuant.Report;

public static partial class StudySummary
{
    private sealed partial class Builder
    {
        private void AutomaticClusters()
        {
            var targets = project.MyExtendedFastaItems.Where(p => !SequenceLabels.IsDecoy(p.SequenceIdentifier)
                && !SequenceLabels.IsContaminant(p.SequenceIdentifier)).ToArray();
            string? why = project.WordSimilarity.HasValue || project.IsKeywordSuperCluster
                ? "word or keyword regrouping can overwrite USearchID; the initial sequence-cluster IDs are not retained separately."
                : project.ClusteringIdentity is <= 0 or > 100 || project.SourceSequenceCount <= 0
                    || project.SourceSequenceCount != project.MyExtendedFastaItems.Count
                    || project.SourceSha256 == null || project.SourceSha256.Length != 64 || project.SourceSha256.Any(c => !Uri.IsHexDigit(c))
                    || project.ClusteringMethod is not (USearchTools.FastClusteringMethod or USearchTools.ExhaustiveClusteringMethod)
                    ? "complete recorded sequence-clustering provenance for this protein set is unavailable."
                    : targets.Length == 0 || targets.Any(p => p.USearchID < 0) ? "eligible stored automatic cluster IDs are absent or invalid." : null;
            const string basis = "Recorded automatic sequence clustering; non-decoy, non-contaminant targets";
            Number("automatic_cluster_total", basis, All, targets.Select(p => p.USearchID).Distinct().Count(), "clusters",
                "Curation.USearchID; ClusteringMethod; SourceSha256; SourceSequenceCount",
                "Distinct automatic sequence-cluster IDs before curation when original sequence-clustering provenance and the complete source set remain recorded; never substituted with curated UserIDs.", why);
            Number("automatic_clustering_identity_percent", basis, All, project.ClusteringIdentity, "percent identity", "Curation.ClusteringIdentity",
                "Recorded sequence-clustering identity threshold for automatic_cluster_total; no manuscript-specific threshold is assumed.", why);
        }

        private Dictionary<int, string> SlotReportNames(IEnumerable<EffectivePanelFamilySlot> slots) => slots.ToDictionary(slot => slot.StudyFamilyId,
            slot => slot.PanelFamilyKey is string key && project.FamilyPanel != null
                ? ReportFamilyNames.DisplayName(project.FamilyPanel, project.FamilyPanel.Families.Single(f => f.Key == key), project.ReportFamilyNames)
                : slot.DisplayName);

        private void ListFamiliesReached(HashSet<int> eligible)
        {
            const string definition = "Distinct current family-list keys reached in stored positive representative ownership or observed candidate families; source groups sharing a list key count once, outside/excluded groups do not count. No effective signal shares are recomputed.";
            string source = "Stored family candidates and current panel map";
            string? why = project.FamilyPanel == null ? "no family list is stored." : null;
            var keys = new HashSet<string>(StringComparer.Ordinal);
            if (why == null)
            {
                var map = PanelAssignmentEvidenceStore.GetCurrentFamilyMap(project);
                if (!map.IsCurrent) why = map.Message;
                else
                {
                    var slots = EffectivePanelFamilyStudy.Slots(project, map);
                    IEnumerable<EffectivePanelFamilySlot> reached;
                    if (peptideProblem == null && manifest.PeptideSharing is { } ownership)
                    {
                        var observed = ownership.Representatives.Where(r => r.Envelope > 0).SelectMany(r => r.Families).ToHashSet();
                        reached = slots.Where(s => s.SourceUserIds.Any(eligible.Contains) && (ownership.UsesPanelFamilies
                            ? observed.Contains(s.StudyFamilyId) : s.SourceUserIds.Any(observed.Contains)));
                        source = "PeptideSharing.Representatives; current panel map";
                    }
                    else if (manifest.EffectivePanelFamilies is { } effective && Problem(effective) == null)
                    {
                        var observed = effective.RunShares.Families.Where(f => !f.NoPeptideObserved).Select(f => f.FamilyUserId).ToHashSet();
                        reached = effective.Families.Where(s => s.SourceUserIds.Any(eligible.Contains) && observed.Contains(s.StudyFamilyId));
                        source = "EffectivePanelFamilies.RunShares; current panel map";
                    }
                    else if (manifest.FamilyRunShares is { } shares && Problem(shares) == null)
                    {
                        var observed = shares.Families.Where(f => !f.NoPeptideObserved).Select(f => f.FamilyUserId).ToHashSet();
                        reached = slots.Where(s => s.SourceUserIds.Any(id => eligible.Contains(id) && observed.Contains(id)));
                        source = "FamilyRunShares; current panel map";
                    }
                    else
                    {
                        reached = Array.Empty<EffectivePanelFamilySlot>();
                        why = "no current stored candidate-family or representative-ownership study is available.";
                    }
                    foreach (var slot in reached)
                    {
                        if (slot.Kind == EffectivePanelFamilyKind.AssignmentConflict)
                            why = "a reached source group has conflicting list assignments; a list-row count cannot be established.";
                        if (slot.Kind == EffectivePanelFamilyKind.PanelFamily && slot.PanelFamilyKey != null) keys.Add(slot.PanelFamilyKey);
                    }
                }
            }
            Number("list_families_reached_total", "Family list rows", All, keys.Count, "list rows", source, definition, why);
        }

        private void AllFamilyDeNovo(FamilyRunSharesResult? study, string basis, string source, string? problem)
        {
            string? why = problem ?? (study == null ? "the family run-shares study was not stored."
                : study.Policy is not (SharedPeptidePolicy.FamilyUnique or SharedPeptidePolicy.SplitEqually)
                    ? "overlapping full counts cannot define a normalized all-family signal share." : null);
            double total = 0, deNovo = 0;
            if (why == null)
            {
                var runs = study!.Runs;
                var families = study.Families;
                if (runs.Count == 0 || runs.Any(r => string.IsNullOrWhiteSpace(r.Run) || !double.IsFinite(r.AssignedSignal) || r.AssignedSignal < 0)
                    || runs.Select(r => r.Run).Distinct(StringComparer.OrdinalIgnoreCase).Count() != runs.Count
                    || families.Select(f => f.FamilyUserId).Distinct().Count() != families.Count)
                    why = "stored runs, assigned totals or family IDs are absent, duplicate or invalid.";
                foreach (var family in families)
                {
                    if (family.NoPeptideObserved && family.PooledSignal == 0 && family.Runs.All(r => r.Signal == 0)) continue;
                    if (family.Runs.Count != runs.Count || family.Runs.Select(r => r.Run).Distinct(StringComparer.OrdinalIgnoreCase).Count() != runs.Count
                        || !family.Runs.Select(r => r.Run).Order(StringComparer.OrdinalIgnoreCase).SequenceEqual(runs.Select(r => r.Run).Order(StringComparer.OrdinalIgnoreCase), StringComparer.OrdinalIgnoreCase)
                        || family.Runs.Any(r => !r.IdentifiedSignal.HasValue || !double.IsFinite(r.Signal) || !double.IsFinite(r.IdentifiedSignal.Value)
                            || r.Signal < 0 || r.IdentifiedSignal < 0 || r.IdentifiedSignal > r.Signal))
                    {
                        why ??= "per-family run coverage or identified/total signal parts are absent or invalid.";
                        continue;
                    }
                    total += family.Runs.Sum(r => r.Signal);
                    deNovo += family.Runs.Sum(r => r.Signal - r.IdentifiedSignal!.Value);
                }
                foreach (var run in runs)
                {
                    double assigned = families.Sum(f => f.Runs.Where(r => string.Equals(r.Run, run.Run, StringComparison.OrdinalIgnoreCase)).Sum(r => r.Signal));
                    if (!double.IsFinite(assigned) || assigned != run.AssignedSignal
                        && Math.Abs(assigned - run.AssignedSignal) / Math.Max(Math.Abs(assigned), Math.Abs(run.AssignedSignal)) > 1e-9)
                        why ??= "family signal does not close on a stored run's complete assigned-family denominator.";
                }
                if (!double.IsFinite(total) || !double.IsFinite(deNovo) || total <= 0) why ??= "the pooled family-signal denominator is zero, unavailable or non-finite.";
            }
            Number("all_family_de_novo_percent", basis, All, total > 0 ? 100 * (deNovo / total) : null, "percent", source,
                "Pooled credited de novo signal / pooled signal credited to every family under the stored policy, including contaminant families; not a mean of within-family percentages and not a measured-signal percentage.", why);
        }
    }
}
