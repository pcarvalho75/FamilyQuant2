using FamilyQuant.Evidence;
using FamilyQuant.Evidence.Positions;
using FamilyQuant.Homology;
using System;
using System.Collections.Generic;
using System.Linq;

namespace FamilyQuant;

/// <summary>Rule A's frozen full-curation domain ownership. It adds domain-based family ambiguity
/// at attribution, never a fabricated protein hit. Current targets/offsets remain the search's own.</summary>
internal sealed class SharedDomainAttributionContext
{
    private readonly Dictionary<string, HashSet<int>> owners = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> identifierCounts;

    internal SharedDomainAttributionContext(FamilyClusterFile full)
    {
        var targets = full.MyExtendedFastaItems.Where(p => p.HasUserId && !SequenceLabels.IsDecoy(p.SequenceIdentifier)).ToArray();
        identifierCounts = targets.GroupBy(p => p.SequenceIdentifier, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.Count(), StringComparer.Ordinal);
        foreach (var protein in targets)
            foreach (string accession in EvidenceDomains.Ordered(protein.Evidence)
                .Concat(protein.Evidence?.Positions?.Pfam.Select(p => p.Accession) ?? Array.Empty<string>())
                .Where(s => !string.IsNullOrWhiteSpace(s)).Distinct(StringComparer.Ordinal))
            {
                if (!owners.TryGetValue(accession, out var families)) owners[accession] = families = new();
                families.Add(protein.UserID);
            }
    }

    internal (IReadOnlyList<int> Families, SharedDomainQueryAudit Audit) Resolve(string side, string sequence,
        IReadOnlyList<string> hitIdentifiers, IReadOnlyDictionary<string, int> offsets,
        IReadOnlyDictionary<string, FastaItemExtended> targets, SharedDomainAuditBuilder audit)
    {
        var actual = hitIdentifiers.Where(targets.ContainsKey).Select(id => targets[id]).DistinctBy(p => p.SequenceIdentifier).ToArray();
        var original = actual.Select(p => p.UserID).ToHashSet();
        var families = new SortedSet<int>(original);
        var shared = new SortedSet<string>(StringComparer.Ordinal);
        var missing = new Dictionary<int, int>();
        int homology = 0, absent = 0;
        foreach (var protein in actual)
        {
            string letters = protein.Sequence ?? "";
            bool window = sequence.Length > 0 && offsets.TryGetValue(protein.SequenceIdentifier, out int offset)
                && offset >= 0 && offset <= letters.Length - sequence.Length;
            if (window && string.Equals(letters.Substring(offsets[protein.SequenceIdentifier], sequence.Length).ToUpperInvariant().Replace('I', 'L'), sequence, StringComparison.Ordinal))
                continue; // Exact containment bypasses both the domain and missing-position rules.
            homology++;
            var positions = protein.Evidence?.Positions;
            string status = !window ? "Alignment window unavailable" : identifierCounts.GetValueOrDefault(protein.SequenceIdentifier) != 1
                ? "Ambiguous protein identifier" : positions == null ? "No stored positions"
                : !ProteinPositionFetcher.MatchesSequence(positions, letters) ? "Position source sequence differs"
                : positions.DomainSource == null ? "Domain positions not fetched"
                : positions.Pfam.Count == 0 ? "Fetched with no Pfam instances"
                : positions.Pfam.Any(d => !ProteinPositionRanges.Valid(d, letters.Length)) ? "Invalid stored domain interval"
                : "Verified stored domain positions";
            audit.RecordSource(new(protein.SequenceIdentifier, protein.UserID, status, positions?.DomainSource));
            if (status != "Verified stored domain positions")
            {
                absent++; missing[protein.UserID] = missing.GetValueOrDefault(protein.UserID) + 1;
                continue;
            }
            int start = offsets[protein.SequenceIdentifier] + 1, end = start + sequence.Length - 1;
            foreach (var domain in positions!.Pfam)
                if (owners.TryGetValue(domain.Accession, out var carriers) && carriers.Count >= 2
                    && ProteinPositionRanges.Overlap(domain, start, end) >= SharedDomainAttributionOptions.FixedMinimumOverlapFraction * sequence.Length)
                {
                    shared.Add(domain.Accession);
                    families.UnionWith(carriers);
                }
        }
        var row = new SharedDomainQueryAudit(side, sequence, homology, absent, shared.Count > 0,
            original.Count == 1 && families.Count > 1, shared.ToArray(), missing);
        audit.ReplaceQuery(row);
        return (families.ToArray(), row);
    }
}

internal sealed class SharedDomainAuditBuilder
{
    private readonly Dictionary<(string Side, string Sequence), SharedDomainQueryAudit> queries = new();
    private readonly Dictionary<string, SharedDomainPositionSource> sources = new(StringComparer.Ordinal);
    internal void RecordSource(SharedDomainPositionSource source) => sources[source.Protein] = source;
    internal void ReplaceQuery(SharedDomainQueryAudit query) => queries[(query.Side, query.Sequence)] = query;

    internal SharedDomainRuleAudit Build()
    {
        var rows = queries.Values.OrderBy(r => r.Side, StringComparer.Ordinal).ThenBy(r => r.Sequence, StringComparer.Ordinal).ToArray();
        return new()
        {
            HomologyTargetHits = rows.Sum(r => r.HomologyTargetHits), NoPositionsTargetHits = rows.Sum(r => r.NoPositionsTargetHits),
            SharedDomainQueries = rows.Count(r => r.SharedByDomain), MovedToSharedQueries = rows.Count(r => r.MovedToShared),
            NoPositionsByFamily = rows.SelectMany(r => r.NoPositionsByFamily).GroupBy(p => p.Key).OrderBy(g => g.Key)
                .ToDictionary(g => g.Key, g => g.Sum(p => p.Value)),
            PositionSources = sources.Values.OrderBy(s => s.FamilyUserId).ThenBy(s => s.Protein, StringComparer.Ordinal).ToArray(),
            Queries = rows,
        };
    }
}
