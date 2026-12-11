using FamilyQuant.Evidence;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace FamilyQuant.Homology;

/// <summary>Approval data, not biological rules embedded in source. The component queries allow
/// exact route counts using UniProt's own query membership rather than a second text matcher.</summary>
public sealed class ShortWindowCalibrationRequest
{
    public string Query { get; set; } = string.Empty;
    public string KeywordQuery { get; set; } = string.Empty;
    public string TissueQuery { get; set; } = string.Empty;
    public int ExcludedTaxonId { get; set; }
    public string ExcludedTaxonName { get; set; } = string.Empty;
}

public static partial class ShortWindowCalibrationSource
{
    public static async Task<ShortWindowCalibrationInput> LoadApprovedAsync(ShortWindowCalibrationRequest request,
        HttpMessageHandler? handler = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (new[] { request.Query, request.KeywordQuery, request.TissueQuery, request.ExcludedTaxonName }.Any(string.IsNullOrWhiteSpace)
            || request.ExcludedTaxonId <= 0) throw new ArgumentException("Supply the approved union, component queries and excluded genus identity.");
        using var recording = new QueryRecorder(handler);
        var excluded = await WithholdingLadder.FetchLineagesAsync(new[] { request.ExcludedTaxonId }, recording, cancellationToken).ConfigureAwait(false);
        var verified = excluded.Find(request.ExcludedTaxonId)?.Path.SingleOrDefault(n => n.TaxonId == request.ExcludedTaxonId);
        if (verified?.Rank != "genus" || !string.Equals(verified.ScientificName, request.ExcludedTaxonName, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("The excluded taxonomy identifier did not verify as the approved genus.");
        var panel = await ReferencePanelFetcher.FetchReviewedQueryAsync(request.Query, recording, cancellationToken).ConfigureAwait(false);
        var keyword = await ReferencePanelFetcher.FetchReviewedQueryAsync(request.KeywordQuery, recording, cancellationToken).ConfigureAwait(false);
        var tissue = await ReferencePanelFetcher.FetchReviewedQueryAsync(request.TissueQuery, recording, cancellationToken).ConfigureAwait(false);
        if (panel.Release != keyword.Release || panel.Release != tissue.Release || panel.Release != excluded.Release)
            throw new InvalidDataException("The approved source queries and taxonomy verification differ in release.");
        var byKeyword = keyword.Entries.Select(p => p.Accession).ToHashSet(StringComparer.Ordinal);
        var byTissue = tissue.Entries.Select(p => p.Accession).ToHashSet(StringComparer.Ordinal);
        if (!panel.Entries.Select(p => p.Accession).ToHashSet(StringComparer.Ordinal).SetEquals(byKeyword.Union(byTissue)))
            throw new InvalidDataException("The recorded union query differs from its two component sets.");
        var input = new ShortWindowCalibrationInput
        {
            Source = "D154 approved reviewed public known-answer source; family annotations and taxonomy from UniProt; tryptic 7-25 residues, at most one missed cleavage",
            Release = panel.Release, Query = request.Query, RetrievedAtUtc = panel.RetrievedAtUtc, VerifiedExcludedTaxon = verified,
        };
        string Route(string id) => byKeyword.Contains(id) ? byTissue.Contains(id) ? "both" : "keyword_only" : "tissue_only";
        void Count(Dictionary<string, int> counts, string key, int amount = 1) => counts[key] = counts.GetValueOrDefault(key) + amount;
        foreach (var entry in panel.Entries)
        {
            Count(input.RoutesBeforeExclusions, Route(entry.Accession));
            var labels = ReferencePanelFetcher.FamiliesOf(entry.Evidence).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            if (labels.Length == 0) { Count(input.Excluded, "No family annotation"); continue; }
            if (labels.Length != 1) { Count(input.Excluded, "Multiple family annotations"); continue; }
            int taxon = entry.TaxonId ?? 0;
            if (entry.Sequence.Length == 0 || entry.Sequence.Any(c => c is < 'A' or > 'Z'))
                throw new InvalidDataException("A reviewed target has a missing or malformed protein sequence.");
            input.Proteins.Add(new() { Id = entry.Accession, Family = labels[0], Sequence = entry.Sequence, TaxonId = taxon });
        }
        if (input.Proteins.Count == 0) throw new InvalidDataException("No eligible labelled targets remain.");
        input.Lineages = await WithholdingLadder.FetchLineagesAsync(input.Proteins.Select(p => p.TaxonId), recording, cancellationToken).ConfigureAwait(false);
        input.TaxonomyRelease = input.Lineages.Release;
        if (input.TaxonomyRelease != input.Release) throw new InvalidDataException("Protein and taxonomy source releases differ.");
        foreach (var protein in input.Proteins)
        {
            var lineage = input.Lineages.Find(protein.TaxonId);
            if (lineage?.Path.Any(n => n.TaxonId == request.ExcludedTaxonId) == true)
                throw new InvalidDataException("The approved exclusion query returned a member of the excluded genus.");
            Count(input.RoutesAfterExclusions, Route(protein.Id));
        }
        RebuildKnownAnswers(input);
        if (input.Peptides.Count == 0) throw new InvalidDataException("No known-answer source peptides remain.");
        input.Queries = recording.Queries.Distinct(StringComparer.Ordinal).ToList();
        return input;
    }
}
