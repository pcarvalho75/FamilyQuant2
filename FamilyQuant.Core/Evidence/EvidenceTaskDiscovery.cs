using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace FamilyQuant.Evidence;

public sealed class EvidenceTaxon
{
    public int TaxonId { get; set; }
    public string ScientificName { get; set; } = string.Empty;
    public string Rank { get; set; } = string.Empty;
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? Entries { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? MarkedSp { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? MarkedTr { get; set; }
}

public sealed class EvidenceKeywordCount
{
    public string Keyword { get; set; } = string.Empty;
    public string KeywordId { get; set; } = string.Empty;
    public string CategoryId { get; set; } = string.Empty;
    public string CategoryName { get; set; } = string.Empty;
    public int ReviewedProteins { get; set; }
}

public sealed class EvidenceTaskProposal
{
    public string SourceFingerprint { get; set; } = string.Empty;
    public string Provider { get; set; } = string.Empty;
    public string Release { get; set; } = string.Empty;
    public List<string> KeywordEvidenceReleases { get; set; } = new();
    public int TargetProteins { get; set; }
    public int IgnoredContaminants { get; set; }
    public int ReviewedProteins { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? FastaSpEntries { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<string>? ReviewStatusReleases { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<string>? FastaTrNowReviewed { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<string>? FastaSpNowUnreviewed { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<string>? FastaSpUnresolved { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<string>? RepeatedSpAccessions { get; set; }
    public List<EvidenceTaxon> Taxa { get; set; } = new();
    public EvidenceTaxon Clade { get; set; } = new();
    public List<EvidenceKeywordCount> Keywords { get; set; } = new();
    public List<string> ProposedScopeTerms { get; set; } = new();
}

public sealed class EvidenceTaskChoice
{
    public EvidenceTaskProposal Proposal { get; set; } = new();
    public List<string> ScopeTerms { get; set; } = new();
}

public static partial class EvidenceTaskDiscovery
{
    // UniProt's ontology category identifier for molecular function, not a list of biological terms.
    // Functional scope is suggested independently of location, structure and technical annotation.
    public const string FunctionalScopeCategoryId = "KW-9992";
    // UniProt's ten keyword categories. Fetch evidence stores each keyword's category name from the same
    // entries, so the vocabulary is read only for keywords without a stored category.
    private static readonly Dictionary<string, string> CategoryIds = new(StringComparer.Ordinal)
    {
        ["Technical term"] = "KW-9990", ["PTM"] = "KW-9991", ["Molecular function"] = FunctionalScopeCategoryId,
        ["Ligand"] = "KW-9993", ["Domain"] = "KW-9994", ["Disease"] = "KW-9995", ["Developmental stage"] = "KW-9996",
        ["Coding sequence diversity"] = "KW-9997", ["Cellular component"] = "KW-9998", ["Biological process"] = "KW-9999",
    };
    // Paged search, not the stream endpoint: on 2026-11-09 UniProt's keyword and taxonomy streams
    // answered 502 for hours while its search pages answered normally.
    private const string KeywordVocabularyEndpoint = "https://rest.uniprot.org/keywords/search?query=*&format=json&size=500";
    private static readonly Regex Organism = new(@"(?:^|\s)OS=(?<name>.+?)\sOX=(?<id>[1-9][0-9]*)(?=\s|$)",
        RegexOptions.CultureInvariant | RegexOptions.Compiled);

    /// <summary>Read-only discovery. The nearest common taxonomic family is preferred; otherwise the
    /// deepest common ancestor is offered. Keyword counts use distinct reviewed accessions in the file,
    /// each counted once per keyword. The most frequent keyword in UniProt's molecular-function
    /// category is offered as functional scope, followed by a phrase from reviewed tissue evidence.
    /// No scope is applied until a person confirms it. The per-taxon route is retained for
    /// proposal comparison checks.</summary>
    public static async Task<EvidenceTaskProposal> DiscoverAsync(FamilyClusterFile file, HttpMessageHandler? handler = null,
        IProgress<FetchProgress>? progress = null, CancellationToken cancellationToken = default, UniProtFetchOptions? options = null,
        bool usePerTaxonComparison = false)
    {
        ArgumentNullException.ThrowIfNull(file);
        string fingerprint = SourceFingerprint(file);
        var targets = file.MyExtendedFastaItems.Where(p => !NearestReviewed.IsDecoy(p)).ToList();
        var proteins = targets.Where(p => !IsContaminant(p)).ToList();
        if (proteins.Count == 0) throw new InvalidDataException("There are no non-contaminant target proteins to read.");
        var headers = proteins.SelectMany(Header).ToList();
        var taxa = headers.GroupBy(h => h.TaxonId).OrderBy(g => g.Key).Select(g => new EvidenceTaxon
        {
            TaxonId = g.Key, ScientificName = string.Join("; ", g.Select(h => h.ScientificName).Distinct(StringComparer.Ordinal).OrderBy(n => n, StringComparer.Ordinal)),
            Entries = g.Count(), MarkedSp = g.Sum(h => h.MarkedSp.GetValueOrDefault()), MarkedTr = g.Sum(h => h.MarkedTr.GetValueOrDefault()),
        }).ToList();
        using HttpClient client = handler == null ? new HttpClient() : new HttpClient(handler, disposeHandler: false);
        client.Timeout = TimeSpan.FromSeconds(100);
        client.DefaultRequestHeaders.UserAgent.ParseAdd("FamilyQuant");
        var (paths, release) = await FetchTaxonomyAsync(taxa.Select(t => t.TaxonId).ToList(), client, handler,
            progress, cancellationToken, options, usePerTaxonComparison).ConfigureAwait(false);
        var lineages = new List<List<EvidenceTaxon>>();
        foreach (EvidenceTaxon taxon in taxa)
        {
            List<EvidenceTaxon> path = paths[taxon.TaxonId];
            lineages.Add(path);
            taxon.Rank = path[^1].Rank;
        }
        var common = lineages[0].Where(t => lineages.All(path => path.Any(p => p.TaxonId == t.TaxonId))).ToList();
        EvidenceTaxon clade = common.LastOrDefault(t => t.Rank == "family") ?? common.LastOrDefault()
            ?? throw new InvalidDataException("The file's taxa have no shared lineage in UniProt. No clade was guessed.");
        var reviewedGroups = proteins.Where(p => p.Evidence?.Reviewed == true
                && p.Evidence.Accession == FamilyNaming.Accession(p.SequenceIdentifier).Split('-')[0])
            .GroupBy(p => p.Evidence!.Accession, StringComparer.Ordinal).ToList();
        var reviewed = reviewedGroups.Select(g => g.First()).ToList();
        // Duplicate accessions cannot silently select contradictory keyword observations.
        foreach (var group in proteins.Where(p => p.Evidence?.Reviewed == true).GroupBy(p => p.Evidence!.Accession, StringComparer.Ordinal))
            if (group.Select(p => JsonSerializer.Serialize(p.Evidence!.Keywords.OrderBy(k => k, StringComparer.Ordinal))).Distinct().Count() > 1)
                throw new InvalidDataException("Duplicate reviewed accessions have conflicting keyword evidence. Fetch evidence again.");
        var storedCategories = reviewed.SelectMany(p => p.Evidence!.KeywordCategories?.AsEnumerable()
                ?? Enumerable.Empty<KeyValuePair<string, string>>())
            .GroupBy(pair => pair.Key, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.Select(pair => pair.Value).Distinct(StringComparer.Ordinal).ToArray(), StringComparer.Ordinal);
        var keywords = reviewed.SelectMany(p => p.Evidence!.Keywords.Where(k => !string.IsNullOrWhiteSpace(k)).Distinct(StringComparer.Ordinal))
            .GroupBy(k => k, StringComparer.Ordinal).Select(g => new EvidenceKeywordCount
            {
                Keyword = g.Key, ReviewedProteins = g.Count(),
                CategoryName = storedCategories.TryGetValue(g.Key, out var categories) && categories.Length == 1 ? categories[0] : string.Empty,
            })
            .OrderByDescending(k => k.ReviewedProteins).ThenBy(k => k.Keyword, StringComparer.Ordinal).ToList();
        foreach (var count in keywords)
            if (CategoryIds.TryGetValue(count.CategoryName, out string? categoryId)) count.CategoryId = categoryId;
        string? page = keywords.Any(k => k.CategoryId.Length == 0) ? KeywordVocabularyEndpoint : null;
        var byName = keywords.ToDictionary(k => k.Keyword, StringComparer.Ordinal);
        var visited = new HashSet<string>(StringComparer.Ordinal);
        while (page != null)
        {
            if (!visited.Add(page)) throw new InvalidDataException("UniProt repeated a keyword vocabulary page. No task was proposed.");
            using HttpResponseMessage response = await UniProtHttp.GetWithRetryAsync(client, page, 5,
                status => "UniProt refused the keyword vocabulary (HTTP " + status.ToString(CultureInfo.InvariantCulture) + "). No task was proposed.", cancellationToken,
                options, message => progress?.Report(new FetchProgress
                { Message = message, CompletedBatches = paths.Count, TotalBatches = taxa.Count, Asked = taxa.Count, Found = paths.Count })).ConfigureAwait(false);
            if (UniProtHttp.Release(response) != release)
                throw new InvalidDataException("The UniProt keyword vocabulary and taxonomy releases differ. No task was proposed.");
            using JsonDocument vocabulary = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false));
            foreach (var entry in vocabulary.RootElement.GetProperty("results").EnumerateArray())
            {
                var term = entry.GetProperty("keyword");
                string name = term.GetProperty("name").GetString() ?? string.Empty;
                if (!byName.TryGetValue(name, out var count)) continue;
                count.KeywordId = term.GetProperty("id").GetString() ?? string.Empty;
                if (!entry.TryGetProperty("category", out var category)) continue;
                count.CategoryId = category.GetProperty("id").GetString() ?? string.Empty;
                count.CategoryName = category.GetProperty("name").GetString() ?? string.Empty;
            }
            page = ReferencePanelFetcher.NextPage(response);
        }
        cancellationToken.ThrowIfCancellationRequested();
        if (fingerprint != SourceFingerprint(file)) throw new InvalidDataException("The file changed during task discovery. No task was proposed.");
        var proposedScope = keywords.Where(k => k.CategoryId == FunctionalScopeCategoryId).Take(1).Select(k => k.Keyword).ToList();
        string? tissue = CommonTissuePhrase(reviewedGroups);
        if (tissue != null && !proposedScope.Contains(tissue, StringComparer.OrdinalIgnoreCase)) proposedScope.Add(tissue);
        var spHeaders = proteins.Where(p => p.SequenceIdentifier.StartsWith("sp|", StringComparison.Ordinal)).ToList();
        var resolvedStatus = proteins.Where(p => p.Evidence?.Reviewed != null
            && p.Evidence.Accession == FamilyNaming.Accession(p.SequenceIdentifier).Split('-')[0]).ToList();
        var releases = resolvedStatus.Select(p => p.Evidence!.Source?.Release ?? file.EvidenceSource?.Release ?? string.Empty)
            .Where(r => !string.IsNullOrWhiteSpace(r)).Distinct(StringComparer.Ordinal).OrderBy(r => r, StringComparer.Ordinal).ToList();
        if (releases.Count == 0 && !string.IsNullOrWhiteSpace(file.EvidenceSource?.Release)) releases.Add(file.EvidenceSource.Release);
        static List<string> Accessions(IEnumerable<FastaItemExtended> rows) => rows.Select(p => FamilyNaming.Accession(p.SequenceIdentifier))
            .Distinct(StringComparer.Ordinal).OrderBy(accession => accession, StringComparer.Ordinal).ToList();
        return new EvidenceTaskProposal
        {
            SourceFingerprint = fingerprint, Provider = "UniProt", Release = release ?? string.Empty,
            KeywordEvidenceReleases = reviewed.Select(p => p.Evidence!.Source?.Release ?? file.EvidenceSource?.Release ?? string.Empty)
                .Distinct(StringComparer.Ordinal).OrderBy(r => r, StringComparer.Ordinal).ToList(),
            TargetProteins = proteins.Count, IgnoredContaminants = targets.Count - proteins.Count,
            ReviewedProteins = reviewed.Count, Taxa = taxa, Clade = clade, Keywords = keywords,
            FastaSpEntries = spHeaders.Count, ReviewStatusReleases = releases,
            FastaTrNowReviewed = Accessions(reviewedGroups.SelectMany(group => group).Where(p => p.SequenceIdentifier.StartsWith("tr|", StringComparison.Ordinal))),
            FastaSpNowUnreviewed = Accessions(resolvedStatus.Where(p => p.SequenceIdentifier.StartsWith("sp|", StringComparison.Ordinal) && p.Evidence!.Reviewed == false)),
            FastaSpUnresolved = Accessions(spHeaders.Except(resolvedStatus)),
            RepeatedSpAccessions = spHeaders.GroupBy(p => FamilyNaming.Accession(p.SequenceIdentifier).Split('-')[0], StringComparer.Ordinal)
                .Where(group => group.Count() > 1).Select(group => group.Key).OrderBy(accession => accession, StringComparer.Ordinal).ToList(),
            ProposedScopeTerms = proposedScope,
        };
    }

    public static EvidenceTaskChoice Confirm(FamilyClusterFile file, EvidenceTaskProposal proposal, IReadOnlyList<string> scopeTerms)
    {
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(proposal);
        ArgumentNullException.ThrowIfNull(scopeTerms);
        var choice = new EvidenceTaskChoice { Proposal = EvidenceApply.Clone(proposal),
            ScopeTerms = scopeTerms.Select(s => s.Trim()).Where(s => s.Length > 0).Distinct(StringComparer.Ordinal).OrderBy(s => s, StringComparer.Ordinal).ToList() };
        Validate(file, choice, choice.ScopeTerms);
        return choice;
    }

    internal static void Validate(FamilyClusterFile file, EvidenceTaskChoice choice, IReadOnlyList<string> scope)
    {
        string current = SourceFingerprint(file);
        string recorded = choice.Proposal.SourceFingerprint;
        bool sourceMatches = recorded == current || recorded == LegacySourceFingerprint(file)
            || EvidenceClassifier.AnyPositions(file.MyExtendedFastaItems) && recorded == PositionsSourceFingerprint(file)
            || file.LegacyTaskSourceFingerprints?.TryGetValue(recorded, out string? migrated) == true && migrated == current;
        if (!sourceMatches || choice.Proposal.Provider != "UniProt"
            || choice.Proposal.Release.Length == 0 || choice.Proposal.Clade.TaxonId <= 0 || choice.Proposal.Clade.ScientificName.Length == 0
            || choice.ScopeTerms.Count == 0 || choice.ScopeTerms.Any(string.IsNullOrWhiteSpace)
            || !choice.ScopeTerms.OrderBy(s => s, StringComparer.Ordinal).SequenceEqual(scope.OrderBy(s => s, StringComparer.Ordinal)))
            throw new InvalidOperationException("The confirmed task does not match this file and the reviewed scope. Discover and confirm the task again.");
    }

    // Group numbers and annotations are intentionally absent: applying a grouping must not invalidate
    // the source task. Descriptions are present because OS/OX can change independently of the sequence.
    // POS2 (D168): stored positions are not part of what grouping reads and are left out; PositionsSourceFingerprint keeps
    // them, to verify a task recorded before POS2. With no positions stored both forms are the same.
    private static string SourceFingerprint(FamilyClusterFile file) => SourceFingerprintCore(file, positions: false);
    private static string PositionsSourceFingerprint(FamilyClusterFile file) => SourceFingerprintCore(file, positions: true);

    private static string SourceFingerprintCore(FamilyClusterFile file, bool positions)
    {
        using var hash = new LengthPrefixedSha256();
        // Sort the complete source tuple, including evidence, and retain duplicates. Neither a
        // family edit nor a display refresh changes the task's protein multiset.
        var rows = file.MyExtendedFastaItems.Select(p => new[] { p.SequenceIdentifier ?? string.Empty,
            p.Description ?? string.Empty, p.Sequence ?? string.Empty,
            positions ? JsonSerializer.Serialize(p.Evidence) : EvidenceClassifier.GroupingJson(p.Evidence) });
        foreach (var row in rows.OrderBy(r => r[0], StringComparer.Ordinal).ThenBy(r => r[1], StringComparer.Ordinal)
            .ThenBy(r => r[2], StringComparer.Ordinal).ThenBy(r => r[3], StringComparer.Ordinal))
            foreach (string field in row) hash.Append(field);
        return "set-v2:" + hash.Finish();
    }

    private static string LegacySourceFingerprint(FamilyClusterFile file)
    {
        using var hash = new LengthPrefixedSha256();
        foreach (var protein in file.MyExtendedFastaItems)
        {
            hash.Append(protein.SequenceIdentifier ?? string.Empty); hash.Append(protein.Description ?? string.Empty);
            hash.Append(protein.Sequence ?? string.Empty); hash.Append(JsonSerializer.Serialize(protein.Evidence));
        }
        return hash.Finish();
    }

    // Bind a legacy task only while its original ordered source is still available on load.
    // Keep this outside the world snapshot: its task and content hash also identify stored results.
    internal static void BindLegacySources(FamilyClusterFile file)
    {
        var tasks = new[] { file.EvidenceRecipe?.ConfirmedTask, file.EvidenceSource?.FamilyWorld?.Task }
            .Where(t => t != null && !t.Proposal.SourceFingerprint.StartsWith("set-v2:", StringComparison.Ordinal)).ToArray();
        if (tasks.Length == 0) return;
        string legacy = LegacySourceFingerprint(file);
        foreach (var task in tasks)
            if (task!.Proposal.SourceFingerprint == legacy)
            {
                file.LegacyTaskSourceFingerprints ??= new Dictionary<string, string>(StringComparer.Ordinal);
                file.LegacyTaskSourceFingerprints[legacy] = SourceFingerprint(file);
            }
    }

    /// <summary>POS2 (D168): a confirmed task (the recipe's, or the stored family world's) recorded over evidence that included
    /// stored positions, and still matching it, is bound to the source fingerprint without positions, so storing positions
    /// later leaves it valid. Call before positions are stored; true when a binding was added.</summary>
    public static bool BindWithoutPositions(FamilyClusterFile file)
    {
        ArgumentNullException.ThrowIfNull(file);
        string current = SourceFingerprint(file);
        string[] earlier = { PositionsSourceFingerprint(file), LegacySourceFingerprint(file) };
        bool bound = false;
        foreach (var task in new[] { file.EvidenceRecipe?.ConfirmedTask, file.EvidenceSource?.FamilyWorld?.Task })
        {
            string? recorded = task?.Proposal.SourceFingerprint;
            if (recorded == null || recorded == current || !earlier.Contains(recorded, StringComparer.Ordinal)) continue;
            file.LegacyTaskSourceFingerprints ??= new Dictionary<string, string>(StringComparer.Ordinal);
            if (file.LegacyTaskSourceFingerprints.TryGetValue(recorded, out string? mapped) && mapped == current) continue;
            file.LegacyTaskSourceFingerprints[recorded] = current;
            bound = true;
        }
        return bound;
    }

    private static bool IsContaminant(FastaItemExtended protein) =>
        SequenceLabels.IsContaminant(protein.SequenceIdentifier);

    private static IReadOnlyList<EvidenceTaxon> Header(FastaItemExtended protein)
    {
        string identifier = protein.SequenceIdentifier ?? string.Empty;
        MatchCollection matches = Organism.Matches(protein.Description ?? string.Empty);
        if (!(identifier.StartsWith("sp|", StringComparison.Ordinal) || identifier.StartsWith("tr|", StringComparison.Ordinal))
            || !FamilyNaming.IsUniProtAccession(FamilyNaming.Accession(identifier)) || matches.Count == 0
            || matches.Cast<Match>().Any(match => !int.TryParse(match.Groups["id"].Value, NumberStyles.None,
                CultureInfo.InvariantCulture, out _)))
            throw new InvalidDataException("Cannot read a UniProt OS= and OX= header for '" + identifier + "'. No task was guessed; use UniProt headers or choose the scope manually.");
        // One sequence may retain several joined UniProt entries. Every distinct taxon participates
        // in discovery, while duplicate same-taxon aliases keep the first source name as before.
        return matches.Cast<Match>().Select(match => new EvidenceTaxon
        {
            TaxonId = int.Parse(match.Groups["id"].Value, NumberStyles.None, CultureInfo.InvariantCulture),
            ScientificName = match.Groups["name"].Value.Trim(),
            Entries = 1, MarkedSp = identifier.StartsWith("sp|", StringComparison.Ordinal) ? 1 : 0,
            MarkedTr = identifier.StartsWith("tr|", StringComparison.Ordinal) ? 1 : 0,
        }).GroupBy(taxon => taxon.TaxonId).Select(group => group.First()).ToArray();
    }

    private static EvidenceTaxon ReadTaxon(JsonElement item)
    {
        if (item.ValueKind != JsonValueKind.Object || !item.TryGetProperty("taxonId", out var id)
            || id.ValueKind != JsonValueKind.Number || !id.TryGetInt32(out int number) || number <= 0
            || !item.TryGetProperty("scientificName", out var name) || name.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(name.GetString())
            || !item.TryGetProperty("rank", out var rank) || rank.ValueKind != JsonValueKind.String)
            throw new InvalidDataException("UniProt returned an incomplete taxon. No task was proposed.");
        return new EvidenceTaxon { TaxonId = number, ScientificName = name.GetString()!, Rank = rank.GetString()! };
    }
}
