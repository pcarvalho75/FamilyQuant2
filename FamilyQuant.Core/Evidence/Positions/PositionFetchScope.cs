using FamilyQuant.DeNovo;
using System;
using System.Collections.Generic;
using System.Linq;

namespace FamilyQuant.Evidence.Positions;

/// <summary>Bounds remote position lookups to the proteins reached by the existing production
/// peptide mapper. Additional family IDs are an explicit user choice; no family is inferred here.</summary>
public static class PositionFetchScope
{
    /// <summary>POS1: the target proteins a production search reached (both sides, after its own rules and target-decoy
    /// competition), as database identifiers.</summary>
    public static IReadOnlyList<string> ReachedTargets(CurationHomologyHits hits, FamilyClusterFile file)
    {
        ArgumentNullException.ThrowIfNull(hits);
        ArgumentNullException.ThrowIfNull(file);
        var reached = hits.Identified.Concat(hits.DeNovo).SelectMany(h => h.Proteins).Distinct().Select(i => hits.ProteinIds[i]).ToHashSet(StringComparer.Ordinal);
        return file.MyExtendedFastaItems.Where(p => p != null && !SequenceLabels.IsDecoy(p.SequenceIdentifier ?? string.Empty) && reached.Contains(p.SequenceIdentifier ?? string.Empty))
            .Select(p => p.SequenceIdentifier).Distinct(StringComparer.Ordinal).OrderBy(id => id, StringComparer.Ordinal).ToArray();
    }

    /// <summary>POS1: every target protein that any stored peptide (identified or de novo) reaches past the identity gate,
    /// searched with every hit kept, no best-score rule, no score tier and no decoys (so no target-decoy competition). A
    /// superset of the proteins any homology credit can reach, at the full database or at any withholding step, since
    /// withholding only removes proteins and the rules only narrow the hits.</summary>
    public static IReadOnlyList<string> HomologyNeighbourhood(IEnumerable<QuantRow> rows, FamilyClusterFile file, double minIdentity,
        FamilyQuant.Operations.OperationContext? operation = null)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(file);
        var targets = file.MyExtendedFastaItems.Where(p => p != null && !SequenceLabels.IsDecoy(p.SequenceIdentifier ?? string.Empty)
            && !string.IsNullOrEmpty(p.Sequence)).ToList();
        if (targets.Count == 0) return Array.Empty<string>();
        var peptides = rows.Where(r => r != null).Select(r => DeNovoReconciler.NormalizeSequence(r.Sequence ?? string.Empty))
            .Where(s => s.Length > 0).Distinct(StringComparer.Ordinal).ToList();
        var database = Homology.HomologyDatabase.Build(targets, operation: operation);
        var options = new Homology.HomologyOptions { MinIdentity = minIdentity, TopHitsPerPeptide = int.MaxValue };
        var reached = new HashSet<string>(StringComparer.Ordinal);
        foreach (Homology.HomologyResult result in Homology.HomologySearch.Search(peptides, database, options, operation,
            progressStage: "position-scope", progressLabel: "Peptides searched for the position scope", progressBatchSize: 128))
            foreach (Homology.HomologyHit hit in result.Hits) reached.Add(hit.ProteinId);
        return reached.OrderBy(id => id, StringComparer.Ordinal).ToArray();
    }

    public static IReadOnlyList<string> FromMappedPeptides(CurationHomologyHits? hits, FamilyClusterFile file,
        IReadOnlyCollection<int>? additionalFamilyIds = null)
    {
        ArgumentNullException.ThrowIfNull(file);
        var mapped = hits == null ? new HashSet<string>(StringComparer.Ordinal)
            : hits.Identified.Concat(hits.DeNovo).SelectMany(h => h.Proteins).Distinct()
                .Select(i => hits.ProteinIds[i]).ToHashSet(StringComparer.Ordinal);
        return file.MyExtendedFastaItems.Where(p => !SequenceLabels.IsDecoy(p.SequenceIdentifier)
                && (mapped.Contains(p.SequenceIdentifier) || additionalFamilyIds?.Contains(p.UserID) == true))
            .Select(p => FamilyNaming.Accession(p.SequenceIdentifier).Split('-')[0])
            .Where(FamilyNaming.IsUniProtAccession).Distinct(StringComparer.Ordinal).OrderBy(a => a, StringComparer.Ordinal).ToArray();
    }
}
