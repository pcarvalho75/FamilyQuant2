using FamilyQuant.Evidence;
using FamilyQuant.Evidence.Positions;
using FamilyQuant.Panels;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace FamilyQuant.Tests;

internal static partial class Program
{
    [TestCommandTable]
    private static IEnumerable<TestCommand> PositionsGroupingCommands() =>
    [
        new("--test-positions-grouping", 100, TestCommandPhase.Raw, args => args is ["--test-positions-grouping"], (_, _) =>
        {
            PositionsGroupingTests();
            Console.WriteLine($"===== {passed} passed, {failed} failed, {skipped} skipped =====");
            return failed == 0 ? 0 : 1;
        }),
    ];

    /// <summary>InterPro answering each accession with that protein's own database sequence and one Pfam instance over the
    /// whole sequence, under the given accession.</summary>
    private sealed class OwnSequenceInterPro(FamilyClusterFile file, string pfam) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            string path = request.RequestUri!.AbsolutePath.TrimEnd('/');
            string accession = path[(path.LastIndexOf('/') + 1)..].ToUpperInvariant();
            string sequence = file.MyExtendedFastaItems.First(p => FamilyNaming.Accession(p.SequenceIdentifier).ToUpperInvariant() == accession).Sequence;
            string body = path.StartsWith("/interpro/api/protein/", StringComparison.Ordinal)
                ? JsonSerializer.Serialize(new { metadata = new { accession, sequence } })
                : JsonSerializer.Serialize(new
                {
                    count = 1, next = (string?)null, results = new[] { new
                    {
                        metadata = new { accession = pfam, name = "Position-only domain", source_database = "pfam" },
                        proteins = new[] { new { accession, protein_length = sequence.Length, entry_protein_locations = new[] { new
                        {
                            model = pfam, fragments = new[] { new Dictionary<string, object> { ["start"] = 1, ["end"] = sequence.Length, ["dc-status"] = "CONTINUOUS" } },
                        } } } },
                    } },
                });
            var response = new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body) };
            response.Headers.Add("InterPro-Version", "fixture-1");
            return Task.FromResult(response);
        }
    }

    /// <summary>POS2 (D168): stored positions feed no grouping or assignment decision, so the stamps over what grouping reads
    /// (the family-assignment facts, the subclass labels and the stored UniProt family world's task) stay current when
    /// positions are stored, and every other evidence change still makes them out of date.</summary>
    private static void PositionsGroupingTests()
    {
        Section("POS2 stored positions feed no grouping decision; the grouping stamps stay current");
        static FamilyClusterFile Grouped()
        {
            var file = WorldGrouped();
            if (!FetchWorldForTest(file)) throw new InvalidOperationException("The synthetic world fetch failed.");
            file.FamilyPanel!.Families[0].Subclasses.Add(new() { Key = "part", DisplayName = "A part", RequiredPfam = new() { "domain-a" } });
            SubclassAssignment.CommitCandidate(file, SubclassAssignment.ComputeCurrent(file));
            return file;
        }
        static string Decisions(FamilyClusterFile file)
        {
            var recipe = file.EvidenceRecipe!;
            var proposal = ManualFamilyChoices.Overlay(PanelEvidenceClassifier.Propose(file, recipe.Options, recipe.SessionSearch, recipe.SessionReferences,
                recipe.FamilyPanel), recipe.ManualChoices ?? new(), file);
            // Two provenance stamps hash the complete evidence and are compared nowhere: the proposal's source and the
            // references used. Everything else (families, reasons, facts, links, panel stamps) is compared.
            var node = JsonSerializer.SerializeToNode(proposal)!.AsObject();
            node.Remove(nameof(EvidenceProposal.SourceFingerprint));
            node[nameof(EvidenceProposal.PanelContext)]?.AsObject().Remove(nameof(PanelEvidenceContext.ReferenceFingerprint));
            return node.ToJsonString();
        }
        static bool WorldValid(FamilyClusterFile file)
        {
            try { FamilyWorldFetcher.Stored(file); return true; }
            catch (InvalidOperationException) { return false; }
        }
        static bool AllCurrent(FamilyClusterFile file) => PanelAssignmentEvidenceStore.Current(file) != null && SubclassAssignment.IsCurrent(file) && WorldValid(file);
        static string[] Targets(FamilyClusterFile file) => file.MyExtendedFastaItems.Where(p => !NearestReviewed.IsDecoy(p)).Select(p => p.SequenceIdentifier).ToArray();
        static DomainPositionFetchResult StorePositions(FamilyClusterFile file, string pfam)
        {
            using var interpro = new OwnSequenceInterPro(file, pfam);
            return DomainPositionFetch.FetchAsync(file, Targets(file), interpro).GetAwaiter().GetResult();
        }

        var file = Grouped();
        bool before = AllCurrent(file);
        string decisions = Decisions(file), facts = JsonSerializer.Serialize(file.PanelProteinAssignments),
            labels = JsonSerializer.Serialize(file.ProteinSubclassLabels);
        var fetched = StorePositions(file, "domain-b");
        Check("POS2 fixture: grouped with a stored world and subclass labels, all current; then positions stored on every target, each naming a domain the panel uses",
            before && fetched.Outcomes.All(o => o.Status == DomainPositionFetch.Fetched)
            && file.MyExtendedFastaItems.Where(p => !NearestReviewed.IsDecoy(p)).All(p => p.Evidence?.Positions?.Pfam.Any(d => d.Accession == "domain-b") == true),
            string.Join("; ", fetched.Outcomes.Select(o => o.Protein + " " + o.Status)));
        static string FirstDifference(string left, string right)
        {
            int at = 0; while (at < Math.Min(left.Length, right.Length) && left[at] == right[at]) at++;
            return at == left.Length && at == right.Length ? "" : "at " + at + ": " + left.Substring(Math.Max(0, at - 160), Math.Min(320, left.Length - Math.Max(0, at - 160)))
                + " | after: " + right.Substring(Math.Max(0, at - 160), Math.Min(320, right.Length - Math.Max(0, at - 160)));
        }
        string decisionsAfter = Decisions(file), factsAfter = JsonSerializer.Serialize(file.PanelProteinAssignments), labelsAfter = JsonSerializer.Serialize(file.ProteinSubclassLabels);
        Check("POS2 precondition: the grouping proposal's decisions, the applied assignments and the subclass labels are byte-identical after positions",
            decisionsAfter == decisions && factsAfter == facts && labelsAfter == labels,
            "decisions " + FirstDifference(decisions, decisionsAfter) + " || facts " + FirstDifference(facts, factsAfter) + " || labels " + FirstDifference(labels, labelsAfter));
        Check("POS2 the family-assignment facts stay current after positions are stored", PanelAssignmentEvidenceStore.Current(file) != null);
        Check("POS2 the subclass labels stay current after positions are stored", SubclassAssignment.IsCurrent(file));
        Check("POS2 the stored UniProt family world stays valid after positions are stored", WorldValid(file));
        StorePositions(file, "domain-c");
        Check("POS2 positions stored again, with other domains, keep every grouping stamp current", AllCurrent(file) && Decisions(file) == decisions);

        // Stamps written before POS2 hashed stored positions (the UniProt evidence fetch stores processing features).
        static void OlderPositions(FamilyClusterFile file)
        {
            foreach (var protein in file.MyExtendedFastaItems.Where(p => !NearestReviewed.IsDecoy(p)))
                protein.Evidence!.Positions = new ProteinPositionEvidence { Accession = FamilyNaming.Accession(protein.SequenceIdentifier),
                    SequenceLength = protein.Sequence.Length, SequenceSha256 = ProteinPositionFetcher.SequenceHash(protein.Sequence) };
        }
        static void StampAsBeforePos2(FamilyClusterFile file)
        {
            const BindingFlags any = BindingFlags.Static | BindingFlags.NonPublic;
            var state = ((IReadOnlyList<PanelProteinAssignment>)file.PanelProteinAssignments!, (Func<int, int>)(index => file.MyExtendedFastaItems[index].UserID), false);
            file.PanelProteinAssignmentsFingerprint = file.EvidenceRecipe!.PanelProteinAssignmentsFingerprint = ((string[])typeof(PanelAssignmentEvidenceStore)
                .GetMethod("StampFingerprints", any)!.Invoke(null, new object?[] { file, file.EvidenceRecipe, file.EvidenceSource, true, false, true, new[] { state } })!)[0];
            string source = (string)typeof(SubclassAssignment).GetMethod("PositionsSourceFingerprint", any)!
                .Invoke(null, new object?[] { file, file.EvidenceRecipe.Options, PanelDerivedDataCurrentness.Fingerprint(file.FamilyPanel!) })!;
            file.ProteinSubclassLabelsFingerprint = file.EvidenceRecipe.ProteinSubclassLabelsFingerprint = (string)typeof(SubclassAssignment)
                .GetMethod("LabelFingerprint", any)!.Invoke(null, new object?[] { source, file.ProteinSubclassLabels })!;
            var world = file.EvidenceSource!.FamilyWorld!;
            world.Task.Proposal.SourceFingerprint = (string)typeof(EvidenceTaskDiscovery).GetMethod("PositionsSourceFingerprint", any)!.Invoke(null, new object?[] { file })!;
            world.ContentSha256 = FamilyWorldFetcher.ContentHash(world);
        }
        var legacy = Grouped(); OlderPositions(legacy); StampAsBeforePos2(legacy);
        bool legacyCurrent = AllCurrent(legacy);
        var carried = StorePositions(legacy, "domain-b");
        Check("POS2 stamps written before POS2, which hashed stored positions, still verify, and storing positions carries all three over and keeps them current",
            legacyCurrent && AllCurrent(legacy) && carried.GroupingStamps == "assignment facts re-stamped; subclass labels re-stamped; confirmed task bound"
            && Decisions(legacy) == decisions, carried.GroupingStamps);
        var unprepared = Grouped(); OlderPositions(unprepared); StampAsBeforePos2(unprepared);
        unprepared.MyExtendedFastaItems[0].Evidence!.Positions!.Pfam.Add(new PfamDomainPosition { Accession = "domain-b", Start = 1, End = 2 });
        Check("POS2 control: such old stamps would go out of date if positions changed without that preparation",
            AllCurrent(Grouped()) && !(PanelAssignmentEvidenceStore.Current(unprepared) != null || SubclassAssignment.IsCurrent(unprepared) || WorldValid(unprepared)));

        foreach (var (name, change) in new (string Name, Action<FamilyClusterFile> Change)[]
        {
            ("a keyword", f => f.MyExtendedFastaItems[3].Evidence!.Keywords.Add("Leading scope")),
            ("a Pfam cross-reference", f => f.MyExtendedFastaItems[3].Evidence!.Pfam.Add(new EvidenceDomain { Accession = "domain-b" })),
            ("the UniProt family", f => f.MyExtendedFastaItems[0].Evidence!.Family = "Another family"),
        })
        {
            var changed = Grouped();
            StorePositions(changed, "domain-b");
            change(changed);
            Check("POS2 any other evidence change, here " + name + ", still makes the facts, the subclass labels and the world task out of date",
                PanelAssignmentEvidenceStore.Current(changed) == null && !SubclassAssignment.IsCurrent(changed) && !WorldValid(changed));
        }
    }
}
