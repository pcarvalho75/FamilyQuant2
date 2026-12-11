using FamilyQuant.DeNovo;
using System;
using System.Collections.Generic;
using System.Linq;

namespace FamilyQuant.Evidence.Positions;

/// <summary>Bounds remote position lookups to the proteins reached by the existing production
/// peptide mapper. Additional family IDs are an explicit user choice; no family is inferred here.</summary>
public static class PositionFetchScope
{
    /// <summary>Native CSV (including quoted/multiline cells), or one identifier per line.</summary>
    public static IReadOnlyList<string> ReadProteinList(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var rows = Report.ReportCsvTable.Parse(text);
        if (rows.Count == 0) return Array.Empty<string>();
        int column = rows[0].FindIndex(c => string.Equals(c, "protein", StringComparison.OrdinalIgnoreCase));
        IEnumerable<string> values;
        if (column >= 0)
        {
            if (rows[0].Count(c => string.Equals(c, "protein", StringComparison.OrdinalIgnoreCase)) != 1
                || rows.Skip(1).Any(row => row.Count != rows[0].Count))
                throw new System.IO.InvalidDataException("The position-scope CSV has duplicate protein columns or an inconsistent row width.");
            values = rows.Skip(1).Select(row => row[column]);
        }
        else values = text.ReplaceLineEndings("\n").Split('\n').Select(line => line.Trim().Trim('"'));
        return values.Select(value => value.Trim()).Where(value => value.Length > 0).Distinct(StringComparer.Ordinal).OrderBy(value => value, StringComparer.Ordinal).ToArray();
    }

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
    /// superset of the proteins homology credit can reach, at the full database or at any withholding step. When
    /// productionOptions enables K/Q equivalence or experimental tag-error/decoy gates, includes all targets because
    /// these gates can admit hits outside the raw identity scan. Withholding only removes proteins.</summary>
    public static IReadOnlyList<string> HomologyNeighbourhood(IEnumerable<QuantRow> rows, FamilyClusterFile file, double minIdentity,
        FamilyQuant.Operations.OperationContext? operation = null, Homology.HomologyOptions? productionOptions = null)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(file);
        var targets = file.MyExtendedFastaItems.Where(p => p != null && !SequenceLabels.IsDecoy(p.SequenceIdentifier ?? string.Empty)
            && !string.IsNullOrEmpty(p.Sequence)).ToList();
        if (targets.Count == 0) return Array.Empty<string>();
        // Rewritten/confidence-weighted gates can admit proteins outside a raw identity
        // scan. Keep the documented superset conservatively instead of missing their positions.
        if (NeedsAllTargets(productionOptions))
            return targets.Select(p => p.SequenceIdentifier).Distinct(StringComparer.Ordinal).OrderBy(id => id, StringComparer.Ordinal).ToArray();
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

    public static bool NeedsAllTargets(Homology.HomologyOptions? options) => options?.KQEquivalent == true
        || options?.Science?.TagErrors?.Enabled == true || options?.Science?.DecoyGate?.Enabled == true;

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
