using FamilyQuant.Evidence;
using FamilyQuant.Evidence.Positions;
using FamilyQuant.Homology;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace FamilyQuant;

/// <summary>Rule A's frozen full-curation domain ownership. It adds domain-based family ambiguity
/// at attribution, never a fabricated protein hit. Current targets/offsets remain the search's own.</summary>
internal sealed class SharedDomainAttributionContext
{
    private readonly Dictionary<string, HashSet<int>> owners = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> identifierCounts;
    internal string ContextFingerprint { get; }

    internal SharedDomainAttributionContext(FamilyClusterFile full)
    {
        ContextFingerprint = Fingerprint(full);
        var targets = full.MyExtendedFastaItems.Where(p => p.HasUserId && !SequenceLabels.IsDecoy(p.SequenceIdentifier)).ToArray();
        identifierCounts = targets.GroupBy(p => p.SequenceIdentifier, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.Count(), StringComparer.Ordinal);
        foreach (var protein in targets)
            foreach (string accession in EvidenceDomains.Ordered(protein.Evidence)
                .Concat(protein.Evidence?.Positions is { } positions && ProteinPositionFetcher.MatchesSequence(positions, protein.Sequence)
                    ? positions.Pfam.Where(p => ProteinPositionRanges.Valid(p, protein.Sequence.Length)).Select(p => p.Accession) : Array.Empty<string>())
                .Where(s => !string.IsNullOrWhiteSpace(s)).Distinct(StringComparer.Ordinal))
            {
                if (!owners.TryGetValue(accession, out var families)) owners[accession] = families = new();
                families.Add(protein.UserID);
            }
    }

    internal static string Fingerprint(FamilyClusterFile curation)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        hash.AppendData(Encoding.UTF8.GetBytes("FamilyQuant shared-domain context v1\n"));
        foreach (var p in curation.MyExtendedFastaItems.Where(p => p.HasUserId && !SequenceLabels.IsDecoy(p.SequenceIdentifier))
            .OrderBy(p => p.SequenceIdentifier, StringComparer.Ordinal).ThenBy(p => p.UserID))
        {
            var positions = p.Evidence?.Positions;
            hash.AppendData(JsonSerializer.SerializeToUtf8Bytes(new
            {
                p.SequenceIdentifier, p.Sequence, p.UserID, Domains = EvidenceDomains.Ordered(p.Evidence),
                PositionLength = positions?.SequenceLength, PositionSequenceSha256 = positions?.SequenceSha256,
                Pfam = positions?.Pfam.Select(d => new { d.Accession, d.Start, d.End, d.Fragments }), DomainSource = positions?.DomainSource,
            }));
            hash.AppendData(new byte[] { 10 });
        }
        return Convert.ToHexString(hash.GetHashAndReset());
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
        var homologyTargets = new List<string>();
        // Rule A is for credits resting on homology alone. A retained exact relative
        // protects the query even when another retained relative is a non-exact hit.
        if (actual.Any(p => offsets.TryGetValue(p.SequenceIdentifier, out int offset)
            && offset >= 0 && offset <= p.Sequence.Length - sequence.Length
            && HomologyShortWindowEvidenceOptions.ExactWindow(sequence, p.Sequence.Substring(offset, sequence.Length))))
        {
            var exact = new SharedDomainQueryAudit(side, sequence, 0, 0, false, false,
                Array.Empty<string>(), missing, homologyTargets);
            audit.ReplaceQuery(exact);
            return (families.ToArray(), exact);
        }
        foreach (var protein in actual)
        {
            string letters = protein.Sequence ?? "";
            bool window = sequence.Length > 0 && offsets.TryGetValue(protein.SequenceIdentifier, out int offset)
                && offset >= 0 && offset <= letters.Length - sequence.Length;
            homology++;
            homologyTargets.Add(protein.SequenceIdentifier);
            var positions = protein.Evidence?.Positions;
            string status = !window ? "Alignment window unavailable" : identifierCounts.GetValueOrDefault(protein.SequenceIdentifier) != 1
                ? "Ambiguous protein identifier" : positions == null ? "No stored positions"
                : !ProteinPositionFetcher.MatchesSequence(positions, letters) ? "Position source sequence differs"
                : positions.DomainSource == null ? "Domain positions not fetched"
                : string.IsNullOrWhiteSpace(positions.DomainSource.Provider) || string.IsNullOrWhiteSpace(positions.DomainSource.Release)
                    && (positions.DomainSource.RetrievedAtUtc == default || !positions.DomainSource.Responses.Any(r => !string.IsNullOrWhiteSpace(r.Url)))
                    ? "Domain source provenance unavailable"
                : positions.Pfam.Count == 0 ? "Fetched with no Pfam instances"
                : positions.Pfam.Any(d => !ProteinPositionRanges.Valid(d, letters.Length)) ? "Invalid stored domain interval"
                : "Verified stored domain positions";
            audit.RecordSource(new(protein.SequenceIdentifier, protein.UserID, status, positions?.DomainSource,
                positions?.SequenceSha256 ?? "", ProteinPositionFetcher.SequenceHash(letters)));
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
            original.Count == 1 && families.Count > 1, shared.ToArray(), missing, homologyTargets);
        audit.ReplaceQuery(row);
        return (families.ToArray(), row);
    }
}

internal sealed class SharedDomainAuditBuilder
{
    private readonly string fingerprint;
    internal SharedDomainAuditBuilder(string fingerprint = "") => this.fingerprint = fingerprint;
    private readonly Dictionary<(string Side, string Sequence), SharedDomainQueryAudit> queries = new();
    private readonly Dictionary<string, SharedDomainPositionSource> sources = new(StringComparer.Ordinal);
    internal void RecordSource(SharedDomainPositionSource source) => sources[source.Protein] = source;
    internal void ReplaceQuery(SharedDomainQueryAudit query)
    {
        if (query.HomologyTargetHits == 0) queries.Remove((query.Side, query.Sequence));
        else queries[(query.Side, query.Sequence)] = query;
    }
    internal void Include(SharedDomainRuleAudit? audit)
    {
        if (audit == null) return;
        foreach (var row in audit.Queries) ReplaceQuery(row);
        foreach (var source in audit.PositionSources) RecordSource(source);
    }

    internal SharedDomainRuleAudit Build()
    {
        var rows = queries.Values.OrderBy(r => r.Side, StringComparer.Ordinal).ThenBy(r => r.Sequence, StringComparer.Ordinal).ToArray();
        var active = rows.SelectMany(r => r.HomologyTargets).ToHashSet(StringComparer.Ordinal);
        return new()
        {
            CurationDomainFingerprint = fingerprint,
            HomologyTargetHits = rows.Sum(r => r.HomologyTargetHits), NoPositionsTargetHits = rows.Sum(r => r.NoPositionsTargetHits),
            SharedDomainQueries = rows.Count(r => r.SharedByDomain), MovedToSharedQueries = rows.Count(r => r.MovedToShared),
            NoPositionsByFamily = rows.SelectMany(r => r.NoPositionsByFamily).GroupBy(p => p.Key).OrderBy(g => g.Key)
                .ToDictionary(g => g.Key, g => g.Sum(p => p.Value)),
            PositionSources = sources.Values.Where(s => active.Contains(s.Protein)).OrderBy(s => s.FamilyUserId).ThenBy(s => s.Protein, StringComparer.Ordinal).ToArray(),
            Queries = rows,
        };
    }
}
