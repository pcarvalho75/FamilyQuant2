using FamilyQuant.DeNovo;
using FamilyQuant.Homology;
using System;
using System.Collections.Generic;
using System.Linq;

namespace FamilyQuant;

public static partial class FamilyEnvelopeQuant
{
    /// <summary>The same retained-hit family join used after a ladder's direct homology rescue.
    /// Search acceptance belongs to HomologySearch; length and shared-domain attribution belong here.</summary>
    internal static IReadOnlyList<int> FamiliesForRescue(HomologyResult result, IReadOnlyDictionary<string, FastaItemExtended> targets,
        HomologyOptions options, SharedDomainAuditBuilder? audit)
    {
        var kept = result.Hits.Where(h => targets.ContainsKey(h.ProteinId)
            && CreditsAtLength(result.NormalizedPeptide, h, options.MinimumHomologyLength)).ToArray();
        if (options.SharedDomainAttribution == null)
            return kept.Select(h => targets[h.ProteinId].UserID).Distinct().Order().ToArray();
        options.SharedDomainAttribution.Validate();
        var context = options.SharedDomainContext ?? throw new InvalidOperationException("The homology rescue needs the full-curation domain context.");
        var offsets = kept.GroupBy(h => h.ProteinId, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First().Offset, StringComparer.Ordinal);
        return context.Resolve(NativeQuantFractions.SideIdentified, result.NormalizedPeptide,
            kept.Select(h => h.ProteinId).Distinct(StringComparer.Ordinal).ToArray(), offsets, targets,
            audit ?? throw new InvalidOperationException("The shared-domain rule needs its coverage audit.")).Families;
    }
}
