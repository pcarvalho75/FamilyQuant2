using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace FamilyQuant
{
    /// <summary>One taxon of a lineage, as UniProt's taxonomy service names it.</summary>
    public sealed class TaxonLineageNode
    {
        public int TaxonId { get; set; }
        public string ScientificName { get; set; } = string.Empty;
        public string Rank { get; set; } = string.Empty;
    }

    /// <summary>A taxon and every ancestor UniProt lists for it, the taxon itself included.</summary>
    public sealed class TaxonLineage
    {
        public int TaxonId { get; set; }
        public List<TaxonLineageNode> Path { get; set; } = new();
    }

    /// <summary>The lineages a withholding ladder was planned from, kept in the project so a later run
    /// reads them instead of asking UniProt again. Taxa UniProt did not return are listed, not guessed.</summary>
    public sealed class TaxonLineageCache
    {
        public string Source { get; set; } = WithholdingLadder.LineageSource;
        public string Release { get; set; } = string.Empty;
        public DateTime RetrievedUtc { get; set; }
        public List<TaxonLineage> Lineages { get; set; } = new();
        public List<int> NotReturned { get; set; } = new();

        /// <summary>Whether every requested taxon was asked for before, returned or not.</summary>
        public bool Covers(IEnumerable<int> taxa) =>
            taxa.All(t => Lineages.Any(l => l.TaxonId == t) || NotReturned.Contains(t));

        public TaxonLineage? Find(int taxon) => Lineages.FirstOrDefault(l => l.TaxonId == taxon);
    }

    /// <summary>One rung of the ladder: what it withholds and on what basis.</summary>
    public sealed class WithholdingStep
    {
        public int Index { get; set; }
        public string Label { get; set; } = string.Empty;
        public string Rank { get; set; } = string.Empty;
        public int? TaxonId { get; set; }
        public string TaxonName { get; set; } = string.Empty;
        public string Basis { get; set; } = string.Empty;
        public int WithheldTargets { get; set; }
        public int WithheldDecoys { get; set; }
        public int WithheldContaminants { get; set; }
        /// <summary>Targets decided by the OX=/OS= fallback because UniProt returned no lineage for their taxon.</summary>
        public int FallbackDecidedTargets { get; set; }
        /// <summary>Targets that could not be placed (no OX=, or no lineage and no fallback at this rank); they stay.</summary>
        public int UndeterminedTargets { get; set; }
        public int RemainingTargets { get; set; }
        [System.Text.Json.Serialization.JsonIgnore]
        public IReadOnlySet<string> WithheldIdentifiers { get; internal set; } = new HashSet<string>(StringComparer.Ordinal);
    }

    /// <summary>The ladder for one sample taxon over one curation.</summary>
    public sealed class WithholdingLadderPlan
    {
        public int SampleTaxonId { get; set; }
        public string SampleName { get; set; } = string.Empty;
        public string LineageSource { get; set; } = string.Empty;
        public string UniProtRelease { get; set; } = string.Empty;
        public bool UsedFallback { get; set; }
        public List<string> Notes { get; set; } = new();
        public List<WithholdingStep> Steps { get; set; } = new();
    }

    public static partial class WithholdingLadder
    {
        public const string LineageSource = "UniProt taxonomy REST service (rest.uniprot.org/taxonomy)";
        public static readonly IReadOnlyList<string> Ranks = new[] { "species", "genus", "subfamily" };

        private const string TaxonomySearchEndpoint = "https://rest.uniprot.org/taxonomy/search?format=json&size=500&query=";
        private const int MaximumTaxaPerBatch = 100;
        private const int MaximumTaxonomyUrlLength = 7000;
        private static readonly Regex Organism = new(@"(?:^|\s)OS=(?<name>.+?)\sOX=(?<id>[1-9][0-9]*)(?=\s|$)",
            RegexOptions.CultureInvariant | RegexOptions.Compiled);

        /// <summary>Every taxon the ladder needs: the sample's and each OX= of the curation's proteins.</summary>
        public static IReadOnlyList<int> RequiredTaxa(FamilyClusterFile curation, int sampleTaxon)
        {
            ArgumentNullException.ThrowIfNull(curation);
            return curation.MyExtendedFastaItems.Where(p => p != null)
                .SelectMany(p => TaxaOf(p.Description))
                .Append(sampleTaxon).Where(t => t > 0).Distinct().OrderBy(t => t).ToArray();
        }

        /// <summary>The distinct positive OX= taxa of a header, joined entries included.</summary>
        public static IReadOnlyList<int> TaxaOf(string? description) =>
            FamilyWorld.TaxaOf(description).Select(t => int.Parse(t, NumberStyles.None, CultureInfo.InvariantCulture))
                .OrderBy(t => t).ToArray();

        /// <summary>OX= taxon to its OS= name, from one header; joined entries carry several.</summary>
        private static Dictionary<int, string> OrganismNames(string? description)
        {
            var names = new Dictionary<int, string>();
            foreach (Match match in Organism.Matches(description ?? string.Empty))
                names.TryAdd(int.Parse(match.Groups["id"].Value, NumberStyles.None, CultureInfo.InvariantCulture), match.Groups["name"].Value.Trim());
            return names;
        }

        private static string FirstWord(string? name) =>
            (name ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? string.Empty;

        /// <summary>
        /// Asks UniProt's taxonomy service for the lineage of every taxon, in batches, and records its release.
        /// A taxon UniProt does not return (merged, deleted or unknown) is listed in NotReturned rather than
        /// failing the whole request; the ladder decides such proteins by the OX=/OS= fallback and counts them.
        /// A missing release or a release change between batches fails the fetch.
        /// </summary>
        public static async Task<TaxonLineageCache> FetchLineagesAsync(IEnumerable<int> taxa,
            HttpMessageHandler? handler = null, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(taxa);
            List<int> wanted = taxa.Where(t => t > 0).Distinct().OrderBy(t => t).ToList();
            using HttpClient client = handler == null ? new HttpClient() : new HttpClient(handler, disposeHandler: false);
            client.Timeout = TimeSpan.FromSeconds(100);
            client.DefaultRequestHeaders.UserAgent.ParseAdd("FamilyQuant");
            var cache = new TaxonLineageCache { RetrievedUtc = DateTime.UtcNow };
            string? release = null;
            foreach (List<int> batch in Batches(wanted))
            {
                cancellationToken.ThrowIfCancellationRequested();
                using HttpResponseMessage response = await Evidence.UniProtHttp.GetWithRetryAsync(client, TaxonomyUrl(batch), 5,
                    status => "UniProt refused the taxonomy request (HTTP " + status.ToString(CultureInfo.InvariantCulture) + ").",
                    cancellationToken).ConfigureAwait(false);
                string current = Evidence.UniProtHttp.Release(response);
                if (current.Length == 0) throw new InvalidDataException("UniProt omitted its release in the taxonomy reply.");
                if (release != null && release != current)
                    throw new InvalidDataException("UniProt changed releases between taxonomy batches.");
                release = current;
                string json = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
                cache.Lineages.AddRange(ReadBatch(json, batch));
            }
            cache.Release = release ?? string.Empty;
            cache.Lineages = cache.Lineages.OrderBy(l => l.TaxonId).ToList();
            cache.NotReturned = wanted.Where(t => cache.Lineages.All(l => l.TaxonId != t)).ToList();
            return cache;
        }

        private static List<TaxonLineage> ReadBatch(string json, List<int> requested)
        {
            using JsonDocument document = JsonDocument.Parse(json);
            if (document.RootElement.ValueKind != JsonValueKind.Object
                || !document.RootElement.TryGetProperty("results", out JsonElement results) || results.ValueKind != JsonValueKind.Array)
                throw new InvalidDataException("UniProt omitted the taxonomy results.");
            var wanted = requested.ToHashSet();
            var lineages = new List<TaxonLineage>();
            foreach (JsonElement entry in results.EnumerateArray())
            {
                TaxonLineageNode self = ReadNode(entry);
                if (!wanted.Contains(self.TaxonId) || lineages.Any(l => l.TaxonId == self.TaxonId)) continue;
                if (!entry.TryGetProperty("active", out JsonElement active) || active.ValueKind != JsonValueKind.True) continue;
                if (!entry.TryGetProperty("lineage", out JsonElement lineage) || lineage.ValueKind != JsonValueKind.Array)
                    throw new InvalidDataException("UniProt omitted a taxonomic lineage.");
                List<TaxonLineageNode> path = lineage.EnumerateArray().Select(ReadNode).Append(self).ToList();
                if (path.Select(n => n.TaxonId).Distinct().Count() != path.Count)
                    throw new InvalidDataException("UniProt returned a repeated taxon in a lineage.");
                lineages.Add(new TaxonLineage { TaxonId = self.TaxonId, Path = path });
            }
            return lineages;
        }

        private static TaxonLineageNode ReadNode(JsonElement item)
        {
            if (item.ValueKind != JsonValueKind.Object || !item.TryGetProperty("taxonId", out JsonElement id)
                || id.ValueKind != JsonValueKind.Number || !id.TryGetInt32(out int number) || number <= 0
                || !item.TryGetProperty("scientificName", out JsonElement name) || name.ValueKind != JsonValueKind.String
                || string.IsNullOrWhiteSpace(name.GetString()))
                throw new InvalidDataException("UniProt returned an incomplete taxon.");
            string rank = item.TryGetProperty("rank", out JsonElement value) && value.ValueKind == JsonValueKind.String
                ? value.GetString() ?? string.Empty : string.Empty;
            return new TaxonLineageNode { TaxonId = number, ScientificName = name.GetString()!, Rank = rank };
        }

        private static IEnumerable<List<int>> Batches(List<int> taxa)
        {
            var batch = new List<int>();
            foreach (int id in taxa)
            {
                if (batch.Count > 0 && (batch.Count >= MaximumTaxaPerBatch
                    || TaxonomyUrl(batch.Append(id)).Length > MaximumTaxonomyUrlLength))
                {
                    yield return batch;
                    batch = new List<int>();
                }
                batch.Add(id);
            }
            if (batch.Count > 0) yield return batch;
        }

        private static string TaxonomyUrl(IEnumerable<int> taxa) => TaxonomySearchEndpoint + Uri.EscapeDataString(
            string.Join(" OR ", taxa.Select(id => "(tax_id:" + id.ToString(CultureInfo.InvariantCulture) + ")")));

        /// <summary>
        /// Plans the ladder: the full database, then the sample's ancestors at rank species, genus and subfamily
        /// when its UniProt lineage has them. A step withholds every target whose taxa all lie inside the step's
        /// taxon (a joined entry also recorded from an outside taxon would stay in a database without the clade),
        /// and each withheld target's reversed decoy. Without lineages (service unavailable, or the sample's taxon
        /// not returned) the ladder falls back to species by OX= and genus by the first word of OS=, and the plan
        /// says so. A rank missing from the sample's lineage falls back the same way, or is skipped (subfamily).
        /// </summary>
        public static WithholdingLadderPlan Plan(FamilyClusterFile curation, int sampleTaxon,
            TaxonLineageCache? lineages, string? lineageUnavailableReason = null)
        {
            ArgumentNullException.ThrowIfNull(curation);
            if (sampleTaxon <= 0) throw new ArgumentOutOfRangeException(nameof(sampleTaxon), "Give a positive NCBI/UniProt taxon id.");
            List<FastaItemExtended> items = curation.MyExtendedFastaItems.Where(p => p != null).ToList();
            List<FastaItemExtended> targets = items.Where(p => !SequenceLabels.IsDecoy(p.SequenceIdentifier ?? string.Empty)).ToList();

            // The sample's own OS= name from the curation, when any target carries its OX=; else from UniProt.
            string sampleName = targets.Select(p => OrganismNames(p.Description).GetValueOrDefault(sampleTaxon))
                .FirstOrDefault(n => !string.IsNullOrEmpty(n)) ?? string.Empty;
            TaxonLineage? sample = lineages?.Find(sampleTaxon);
            if (sampleName.Length == 0 && sample != null) sampleName = sample.Path[^1].ScientificName;

            var plan = new WithholdingLadderPlan
            {
                SampleTaxonId = sampleTaxon,
                SampleName = sampleName,
                LineageSource = lineages == null ? string.Empty : lineages.Source,
                UniProtRelease = lineages?.Release ?? string.Empty,
            };
            if (lineages == null)
                plan.Notes.Add("UniProt lineages unavailable" + (string.IsNullOrWhiteSpace(lineageUnavailableReason) ? "" : " (" + lineageUnavailableReason.Trim() + ")")
                    + "; the ladder falls back to species by OX= and genus by the first word of OS=.");
            else if (sample == null)
                plan.Notes.Add("UniProt returned no lineage for the sample taxon " + sampleTaxon.ToString(CultureInfo.InvariantCulture)
                    + "; the ladder falls back to species by OX= and genus by the first word of OS=.");
            if (lineages != null && lineages.NotReturned.Count > 0)
                plan.Notes.Add("UniProt returned no lineage for " + lineages.NotReturned.Count.ToString(CultureInfo.InvariantCulture)
                    + " taxa; their proteins are placed by OX= (species) and the first word of OS= (genus), and stay at other ranks.");

            plan.Steps.Add(Build(0, "Full database", string.Empty, null, string.Empty, "nothing withheld", items, _ => Membership.Outside));
            string genusWord = FirstWord(sampleName);
            foreach (string rank in Ranks)
            {
                TaxonLineageNode? node = sample?.Path.LastOrDefault(n => string.Equals(n.Rank, rank, StringComparison.Ordinal));
                int index = plan.Steps.Count;
                string label = char.ToUpperInvariant(rank[0]) + rank.Substring(1);
                if (node != null)
                {
                    plan.Steps.Add(Build(index, label, rank, node.TaxonId, node.ScientificName, "UniProt lineage", items,
                        taxon => LineageMembership(lineages!, taxon, rank, node)));
                    continue;
                }
                plan.Notes.Add(sample != null
                    ? "The sample's UniProt lineage has no " + rank + " rank" + (rank == "subfamily" ? "; that step is skipped." : "; that step uses the fallback.")
                    : rank == "subfamily" ? "Without the sample's UniProt lineage there is no subfamily step." : "The " + rank + " step uses the fallback.");
                if (rank == "species")
                {
                    plan.UsedFallback = true;
                    plan.Steps.Add(Build(index, label, rank, sampleTaxon, sampleName, "fallback: OX= equals the sample taxon", items,
                        taxon => taxon.Taxon == sampleTaxon ? Membership.Inside : Membership.Outside));
                }
                else if (rank == "genus")
                {
                    plan.UsedFallback = true;
                    if (genusWord.Length == 0)
                    {
                        plan.Notes.Add("No OS= name is known for the sample taxon, so the genus fallback step is skipped.");
                        continue;
                    }
                    plan.Steps.Add(Build(index, label, rank, null, genusWord, "fallback: first word of OS= equals the sample's genus", items,
                        taxon => taxon.GenusWord.Length == 0 ? Membership.Unknown
                            : string.Equals(taxon.GenusWord, genusWord, StringComparison.Ordinal) ? Membership.Inside : Membership.Outside));
                }
            }
            return plan;
        }

        private enum Membership { Outside, Inside, Unknown, FallbackInside, FallbackOutside }

        private readonly record struct ProteinTaxon(int Taxon, string GenusWord);

        private static Membership LineageMembership(TaxonLineageCache lineages, ProteinTaxon taxon, string rank,
            TaxonLineageNode step)
        {
            TaxonLineage? lineage = lineages.Find(taxon.Taxon);
            if (lineage != null)
                return lineage.Path.Any(n => n.TaxonId == step.TaxonId) ? Membership.Inside : Membership.Outside;
            // No lineage for this protein's taxon: species by OX= identity, genus by the OS= word; other ranks unknown.
            if (rank == "species") return taxon.Taxon == step.TaxonId ? Membership.FallbackInside : Membership.FallbackOutside;
            if (rank == "genus" && taxon.GenusWord.Length > 0)
                return string.Equals(taxon.GenusWord, step.ScientificName, StringComparison.Ordinal) ? Membership.FallbackInside : Membership.FallbackOutside;
            return Membership.Unknown;
        }

        private static WithholdingStep Build(int index, string label, string rank, int? taxonId, string taxonName, string basis,
            List<FastaItemExtended> items, Func<ProteinTaxon, Membership> member)
        {
            var step = new WithholdingStep { Index = index, Label = label, Rank = rank, TaxonId = taxonId, TaxonName = taxonName, Basis = basis };
            var withheld = new HashSet<string>(StringComparer.Ordinal);
            var targetDecision = new Dictionary<string, bool>(StringComparer.Ordinal);

            // A header is withheld when every taxon of it lies inside the step's taxon; one taxon outside keeps it,
            // and a taxon that cannot be placed keeps it as undetermined.
            (bool Withheld, bool Fallback, bool Undetermined) Decide(string? description)
            {
                IReadOnlyList<int> taxa = TaxaOf(description);
                if (taxa.Count == 0) return (false, false, true);
                Dictionary<int, string> names = OrganismNames(description);
                var decisions = taxa.Select(taxon => member(new ProteinTaxon(taxon, FirstWord(names.GetValueOrDefault(taxon))))).ToList();
                bool fallback = decisions.Any(m => m is Membership.FallbackInside or Membership.FallbackOutside);
                if (decisions.Any(m => m is Membership.Outside or Membership.FallbackOutside)) return (false, fallback, false);
                if (decisions.Contains(Membership.Unknown)) return (false, fallback, true);
                return (true, fallback, false);
            }

            foreach (FastaItemExtended item in items)
            {
                string id = item.SequenceIdentifier ?? string.Empty;
                if (SequenceLabels.IsDecoy(id)) continue;
                var (isWithheld, fallback, undetermined) = Decide(item.Description);
                targetDecision.TryAdd(id, isWithheld);
                if (fallback) step.FallbackDecidedTargets++;
                if (undetermined) step.UndeterminedTargets++;
                if (!isWithheld) { step.RemainingTargets++; continue; }
                withheld.Add(id);
                step.WithheldTargets++;
                if (SequenceLabels.IsContaminant(id)) step.WithheldContaminants++;
            }
            foreach (FastaItemExtended item in items)
            {
                string id = item.SequenceIdentifier ?? string.Empty;
                if (!SequenceLabels.IsDecoy(id)) continue;
                // A reversed decoy leaves with its target; a decoy without its target in the file is judged by its own header.
                string target = id.Substring(SequenceLabels.DecoyPrefix.Length);
                bool isWithheld = targetDecision.TryGetValue(target, out bool decided) ? decided : Decide(item.Description).Withheld;
                if (!isWithheld) continue;
                withheld.Add(id);
                step.WithheldDecoys++;
            }
            step.WithheldIdentifiers = withheld;
            return step;
        }
    }
}
