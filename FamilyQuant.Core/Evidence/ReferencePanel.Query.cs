using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace FamilyQuant.Evidence;

public static partial class ReferencePanelFetcher
{
    /// <summary>Reviewed entries of an explicitly supplied public query, including entries without
    /// a family annotation so calibration can count its exclusions. Uses the existing UniProt
    /// transport, release checks, sequence parser and evidence parser; never infers family labels.</summary>
    public static async Task<ReferencePanel> FetchReviewedQueryAsync(string query, HttpMessageHandler? handler = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(query);
        using var client = handler == null ? new HttpClient() : new HttpClient(handler, disposeHandler: false);
        client.Timeout = TimeSpan.FromSeconds(100);
        client.DefaultRequestHeaders.UserAgent.ParseAdd("FamilyQuant");
        var entries = new SortedDictionary<string, PanelEntry>(StringComparer.Ordinal);
        string? release = null, url = Endpoint + Uri.EscapeDataString(query);
        int? announced = null;
        var visited = new HashSet<string>(StringComparer.Ordinal);
        while (url != null)
        {
            if (!visited.Add(url)) throw new InvalidDataException("The reviewed query repeated a page link.");
            using var response = await UniProtHttp.GetWithRetryAsync(client, url, 3,
                status => "UniProt refused the reviewed calibration query (HTTP " + status + ").", cancellationToken).ConfigureAwait(false);
            string current = UniProtHttp.Release(response);
            if (current.Length == 0 || release != null && release != current) throw new InvalidDataException("UniProt omitted or changed the query release.");
            release = current;
            if (!response.Headers.TryGetValues("x-total-results", out var totals)
                || !int.TryParse(totals.FirstOrDefault(), NumberStyles.None, CultureInfo.InvariantCulture, out int count)
                || count < 0 || announced != null && announced != count)
                throw new InvalidDataException("UniProt omitted or changed the reviewed query count.");
            announced = count;
            string json = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            var parsed = EvidenceFetcher.Parse(json);
            foreach (var (id, sequence) in Sequences(json))
            {
                if (!parsed.TryGetValue(id, out var evidence) || evidence.Reviewed != true || entries.ContainsKey(id))
                    throw new InvalidDataException("The reviewed query returned unreviewed, repeated or undescribed entries.");
                entries.Add(id, new PanelEntry { Accession = id, Sequence = sequence, Evidence = evidence });
            }
            url = NextPage(response);
        }
        if (announced != entries.Count) throw new InvalidDataException("The reviewed query is incomplete.");
        return new ReferencePanel { Provider = "UniProt", Release = release ?? string.Empty, RetrievedAtUtc = DateTimeOffset.UtcNow,
            Entries = entries.Values.ToList(), Families = entries.Values.SelectMany(e => FamiliesOf(e.Evidence)).Distinct(StringComparer.Ordinal).ToList() };
    }
}
