using FamilyQuant.DeNovo;
using FamilyQuant.Evidence;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace FamilyQuant.Homology;

/// <summary>Public-source preparation only. Does not run calibration, choose a form or change
/// defaults. Source selection is supplied externally. Reuses the reviewed reference-panel fetch/parser
/// and WithholdingLadder's taxonomy fetch/parser; no biological names are built into this loader.</summary>
public static partial class ShortWindowCalibrationSource
{
    public static async Task<ShortWindowCalibrationInput> LoadReviewedAsync(IReadOnlyList<string> families,
        HttpMessageHandler? handler = null, CancellationToken cancellationToken = default)
    {
        if (families == null || families.Count == 0 || families.Any(string.IsNullOrWhiteSpace))
            throw new ArgumentException("Supply the reviewed family annotations in scope.", nameof(families));
        using var recording = new QueryRecorder(handler);
        var panel = await ReferencePanelFetcher.FetchAsync(families, recording, cancellationToken: cancellationToken).ConfigureAwait(false);
        if (!panel.IsComplete || string.IsNullOrWhiteSpace(panel.Release))
            throw new InvalidDataException("A complete reviewed reference panel with a recorded release is required.");
        var input = new ShortWindowCalibrationInput
        {
            Source = "UniProtKB reviewed proteins; UniProt family annotations and taxonomy; in-silico tryptic source peptides (7-25 residues, at most one missed cleavage). "
                + ShortWindowCalibration.PendingStatus,
            Release = panel.Release,
        };
        var wanted = families.ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in panel.Entries.OrderBy(p => p.Accession, StringComparer.Ordinal))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var labels = ReferencePanelFetcher.FamiliesOf(entry.Evidence).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            if (labels.Length != 1 || !wanted.Contains(labels[0])) { Exclude("Ambiguous or out-of-scope family annotation"); continue; }
            if (entry.TaxonId is not int taxon || taxon <= 0) { Exclude("Missing organism taxon"); continue; }
            if (!DeNovoReconciler.TryNormalizeSequenceIgnoringPtm(entry.Sequence, false, out string sequence) || sequence != entry.Sequence)
            { Exclude("Noncanonical protein sequence"); continue; }
            input.Proteins.Add(new() { Id = entry.Accession, Family = labels[0], Sequence = sequence, TaxonId = taxon });
        }
        if (input.Proteins.Count == 0) throw new InvalidDataException("No reviewed, unambiguously labelled targets with taxonomy were returned.");
        input.Lineages = await WithholdingLadder.FetchLineagesAsync(input.Proteins.Select(p => p.TaxonId), recording, cancellationToken).ConfigureAwait(false);
        input.TaxonomyRelease = input.Lineages.Release;
        if (input.Lineages.Release != input.Release)
            throw new InvalidDataException("The protein and taxonomy releases differ; prepare a consistent source snapshot.");
        foreach (var protein in input.Proteins.ToArray())
        {
            if (input.Lineages.Find(protein.TaxonId)?.Path.Any(n => n.Rank == input.Rank) != true)
            { input.Proteins.Remove(protein); Exclude("Missing recorded genus lineage"); continue; }
            input.Peptides.AddRange(TrypticPeptides(protein.Sequence).Select(sequence =>
                new ShortWindowCalibrationPeptide { SourceProtein = protein.Id, Sequence = sequence }));
        }
        if (input.Peptides.Count == 0) throw new InvalidDataException("No known-answer source peptides remain after sequence and lineage checks.");
        input.Queries = recording.Queries.Distinct(StringComparer.Ordinal).ToList();
        return input;

        void Exclude(string reason) => input.Excluded[reason] = input.Excluded.GetValueOrDefault(reason) + 1;
    }

    /// <summary>Unmodified fully tryptic peptides, cleavage after K/R except before P, both protein
    /// termini included. Zero or one missed cleavage; distinct sequence per source protein.</summary>
    public static IReadOnlyList<string> TrypticPeptides(string sequence)
    {
        ArgumentNullException.ThrowIfNull(sequence);
        var cuts = new List<int> { 0 };
        for (int i = 0; i < sequence.Length; i++)
            if (sequence[i] is 'K' or 'R' && (i + 1 == sequence.Length || sequence[i + 1] != 'P')) cuts.Add(i + 1);
        if (cuts[^1] != sequence.Length) cuts.Add(sequence.Length);
        var peptides = new SortedSet<string>(StringComparer.Ordinal);
        for (int start = 0; start + 1 < cuts.Count; start++)
        for (int missed = 0; missed <= 1 && start + missed + 1 < cuts.Count; missed++)
        {
            int length = cuts[start + missed + 1] - cuts[start];
            if (length is >= 7 and <= 25) peptides.Add(sequence.Substring(cuts[start], length));
        }
        return peptides.ToArray();
    }

    private sealed class QueryRecorder : HttpMessageHandler
    {
        private readonly HttpMessageHandler transport;
        private readonly bool ownsTransport;
        private readonly HttpMessageInvoker invoker;
        internal List<string> Queries { get; } = new();
        internal QueryRecorder(HttpMessageHandler? handler)
        {
            ownsTransport = handler == null;
            transport = handler ?? new HttpClientHandler();
            invoker = new HttpMessageInvoker(transport, disposeHandler: false);
        }
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Queries.Add(request.RequestUri!.AbsoluteUri);
            return await invoker.SendAsync(request, token).ConfigureAwait(false);
        }
        protected override void Dispose(bool disposing)
        {
            if (disposing) { invoker.Dispose(); if (ownsTransport) transport.Dispose(); }
            base.Dispose(disposing);
        }
    }
}
