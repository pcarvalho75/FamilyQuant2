using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace FamilyQuant.Evidence.Positions;

/// <summary>One protein of a positions-only fetch: its status, the Pfam instances stored and the source release.</summary>
public sealed record DomainPositionOutcome(string Protein, string Accession, string Status, int PfamInstances, string Release,
    DateTimeOffset? RetrievedUtc, int Responses);

/// <summary>A positions-only fetch. A batch release is stated only when every fetched source reports it.</summary>
/// <remarks>Unreported releases retain per-protein dated endpoint/hash receipts, never an invented batch release.</remarks>
public sealed class DomainPositionFetchResult
{
    public string Provider { get; init; } = "InterPro/Pfam";
    public string Release { get; init; } = string.Empty;
    public DateTimeOffset StartedUtc { get; init; }
    public DateTimeOffset FinishedUtc { get; init; }
    /// <summary>Requests sent again after a busy reply (HTTP 429 or 5xx), a timeout or a network failure.</summary>
    public int Retries { get; init; }
    /// <summary>POS2: which grouping stamps were carried to the form without positions before positions were stored.</summary>
    public string GroupingStamps { get; init; } = string.Empty;
    public IReadOnlyList<DomainPositionOutcome> Outcomes { get; init; } = Array.Empty<DomainPositionOutcome>();
}

/// <summary>
/// POS1: InterPro Pfam domain positions for chosen proteins, without refreshing their UniProt evidence. Each protein
/// is fetched through <see cref="ProteinPositionFetcher"/> against its OWN database sequence (length and SHA-256), so
/// stored coordinates always describe the sequence the search aligned to, and the source (provider, release, retrieval
/// time, every endpoint and reply hash) is recorded per protein. A protein InterPro holds with another sequence, or
/// does not hold, is reported without refreshing its stored positions; any other failure, or two reported InterPro
/// releases, applies nothing. Existing positions remain subject to the consumer's sequence/provenance checks.
/// Proteins without a UniProt evidence record are reported and skipped, so no evidence record is invented.
/// A bulk scope runs thousands of proteins, so it sends two requests at a time and lets each request use every wait of
/// the shared retry schedule (InterPro's Retry-After when longer) before the whole fetch is refused.
/// Positions an earlier fetch stored for the same accession and sequence (SHA-256 and length) can be reused: they are
/// copied with their original source record (release, retrieval time, endpoints and reply hashes), and only the other
/// proteins reach InterPro. Reused and fetched positions must come from one release.
/// </summary>
public static class DomainPositionFetch
{
    public const string Fetched = "fetched";
    public const string FetchedNoPfam = "fetched, no Pfam instance";
    public const string Reused = "reused from an earlier fetch";
    public const string ReusedNoPfam = "reused from an earlier fetch, no Pfam instance";
    public const string SequenceDiffers = "InterPro holds another sequence for this accession";
    public const string NotInInterPro = "not in InterPro";
    public const string NoEvidence = "no UniProt evidence record";
    public const string NotUniProt = "no UniProt accession";
    public const int ParallelRequests = 2;
    public const int Attempts = 5;

    public static async Task<DomainPositionFetchResult> FetchAsync(FamilyClusterFile file, IReadOnlyCollection<string> proteins,
        HttpMessageHandler? handler = null, IProgress<string>? progress = null, CancellationToken cancellationToken = default,
        UniProtFetchOptions? options = null, FamilyClusterFile? reuse = null)
    {
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(proteins);
        DateTimeOffset started = DateTimeOffset.UtcNow;
        var wanted = proteins.ToHashSet(StringComparer.Ordinal);
        var items = file.MyExtendedFastaItems.Where(p => p != null && wanted.Contains(p.SequenceIdentifier ?? string.Empty)
            && !SequenceLabels.IsDecoy(p.SequenceIdentifier ?? string.Empty)).ToList();
        var outcomes = new List<DomainPositionOutcome>();
        // One request per accession and sequence; every database entry with that pair shares the answer.
        var groups = new List<(string Accession, string Sequence, List<FastaItemExtended> Items)>();
        var index = new Dictionary<(string, string), int>();
        foreach (var item in items)
        {
            string accession = FamilyNaming.Accession(item.SequenceIdentifier).Split('-')[0];
            string sequence = (item.Sequence ?? string.Empty).ToUpperInvariant();
            if (!FamilyNaming.IsUniProtAccession(accession) || sequence.Length == 0)
                outcomes.Add(new(item.SequenceIdentifier, accession, NotUniProt, 0, string.Empty, null, 0));
            else if (item.Evidence == null)
                outcomes.Add(new(item.SequenceIdentifier, accession, NoEvidence, 0, string.Empty, null, 0));
            else if (index.TryGetValue((accession, sequence), out int at)) groups[at].Items.Add(item);
            else
            {
                index[(accession, sequence)] = groups.Count;
                groups.Add((accession, sequence, new List<FastaItemExtended> { item }));
            }
        }

        // Earlier positions count only when they still describe the sequence they were stored with.
        var earlier = new Dictionary<(string, string, int), ProteinPositionEvidence>();
        foreach (var item in reuse?.MyExtendedFastaItems ?? new())
            if (item?.Evidence?.Positions is { DomainSource: not null } stored && ProteinPositionFetcher.MatchesSequence(stored, item.Sequence ?? string.Empty))
                earlier.TryAdd((stored.Accession.ToUpperInvariant(), stored.SequenceSha256.ToUpperInvariant(), stored.SequenceLength), stored);
        var fetched = new (ProteinPositionEvidence? Positions, string Status)[groups.Count];
        var remaining = new List<int>();
        for (int i = 0; i < groups.Count; i++)
        {
            string hash = ProteinPositionFetcher.SequenceHash(groups[i].Sequence);
            if (earlier.TryGetValue((groups[i].Accession.ToUpperInvariant(), hash, groups[i].Sequence.Length), out var stored))
                fetched[i] = (new ProteinPositionEvidence
                {
                    Accession = groups[i].Accession, SequenceLength = groups[i].Sequence.Length, SequenceSha256 = hash,
                    Pfam = EvidenceApply.Clone(stored.Pfam)!, DomainSource = EvidenceApply.Clone(stored.DomainSource),
                }, stored.Pfam.Count > 0 ? Reused : ReusedNoPfam);
            else remaining.Add(i);
        }
        if (reuse != null)
            progress?.Report("Reused earlier positions for " + (groups.Count - remaining.Count).ToString(CultureInfo.InvariantCulture) + " of "
                + groups.Count.ToString(CultureInfo.InvariantCulture) + " accession and sequence pairs");

        int done = 0, retries = 0;
        using HttpClient client = handler == null ? new HttpClient() : new HttpClient(handler, disposeHandler: false);
        client.Timeout = TimeSpan.FromSeconds(100);
        client.DefaultRequestHeaders.UserAgent.ParseAdd("FamilyQuant");
        await Parallel.ForEachAsync(remaining, new ParallelOptions
        {
            MaxDegreeOfParallelism = ParallelRequests, CancellationToken = cancellationToken,
        }, async (i, token) =>
        {
            // Detached: nothing reaches the project until every protein has answered.
            var positions = new ProteinPositionEvidence
            {
                Accession = groups[i].Accession, SequenceLength = groups[i].Sequence.Length,
                SequenceSha256 = ProteinPositionFetcher.SequenceHash(groups[i].Sequence),
            };
            try
            {
                await ProteinPositionFetcher.FetchDomainsAsync(positions, client, token, options,
                    _ => Interlocked.Increment(ref retries), Attempts).ConfigureAwait(false);
                fetched[i] = (positions, positions.Pfam.Count > 0 ? Fetched : FetchedNoPfam);
            }
            catch (InvalidDataException error) when (error.Data.Contains(ProteinPositionFetcher.SequenceMismatchKey)) { fetched[i] = (null, SequenceDiffers); }
            catch (HttpRequestException error) when (error.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.NoContent) { fetched[i] = (null, NotInInterPro); }
            int count = Interlocked.Increment(ref done);
            if (count % 100 == 0 || count == remaining.Count)
                progress?.Report("Domain positions " + count.ToString(CultureInfo.InvariantCulture) + " of " + remaining.Count.ToString(CultureInfo.InvariantCulture)
                    + " (InterPro retries " + Volatile.Read(ref retries).ToString(CultureInfo.InvariantCulture) + ")");
        }).ConfigureAwait(false);

        var sources = fetched.Where(f => f.Positions?.DomainSource != null).Select(f => f.Positions!.DomainSource!).ToArray();
        var releases = sources.Select(s => s.Release).Where(r => !string.IsNullOrWhiteSpace(r))
            .Distinct(StringComparer.Ordinal).ToList();
        if (releases.Count > 1)
            throw new InvalidDataException("The InterPro release changed between proteins (" + string.Join(", ", releases) + ")."
                + (reuse != null ? " Reused positions may come from an older release; fetch without reuse." : string.Empty) + " No positions were applied.");

        // POS2 (D168): positions feed no grouping decision, so the stamps over what grouping reads stay current.
        var stamps = PanelAssignmentEvidenceStore.PrepareForPositions(file);
        string grouping = string.Join("; ", new[] { stamps.Facts ? "assignment facts re-stamped" : "", stamps.SubclassLabels ? "subclass labels re-stamped" : "",
            stamps.Tasks ? "confirmed task bound" : "" }.Where(text => text.Length > 0));

        for (int i = 0; i < groups.Count; i++)
        {
            var (positions, status) = fetched[i];
            foreach (FastaItemExtended item in groups[i].Items)
            {
                if (positions != null)
                {
                    ProteinPositionEvidence? stored = item.Evidence!.Positions;
                    if (stored != null && string.Equals(stored.SequenceSha256, positions.SequenceSha256, StringComparison.OrdinalIgnoreCase)
                        && stored.SequenceLength == positions.SequenceLength)
                    {
                        // The UniProt feature part already stored for this sequence stays; the domain part is replaced.
                        stored.Pfam = EvidenceApply.Clone(positions.Pfam)!;
                        stored.DomainSource = EvidenceApply.Clone(positions.DomainSource);
                    }
                    else item.Evidence.Positions = new ProteinPositionEvidence
                    {
                        Accession = positions.Accession, SequenceLength = positions.SequenceLength, SequenceSha256 = positions.SequenceSha256,
                        Pfam = EvidenceApply.Clone(positions.Pfam)!, DomainSource = EvidenceApply.Clone(positions.DomainSource),
                    };
                }
                outcomes.Add(new(item.SequenceIdentifier, groups[i].Accession, status, positions?.Pfam.Count ?? 0,
                    positions?.DomainSource?.Release ?? string.Empty, positions?.DomainSource?.RetrievedAtUtc, positions?.DomainSource?.Responses.Count ?? 0));
            }
        }
        return new DomainPositionFetchResult
        {
            Release = sources.All(s => !string.IsNullOrWhiteSpace(s.Release)) ? releases.SingleOrDefault() ?? string.Empty : string.Empty,
            StartedUtc = started, FinishedUtc = DateTimeOffset.UtcNow, Retries = retries,
            GroupingStamps = grouping.Length > 0 ? grouping : "already without positions",
            Outcomes = outcomes.OrderBy(o => o.Protein, StringComparer.Ordinal).ToList(),
        };
    }
}
