using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using FamilyQuant.DeNovo;
using FamilyQuant.Evidence;
using FamilyQuant.Evidence.Positions;

namespace FamilyQuant.Tests;

internal static partial class Program
{
    [TestCommandTable]
    private static IEnumerable<TestCommand> DomainPositionFetchCommands() =>
    [
        new("--fetch-domain-positions", 100, TestCommandPhase.Raw, args => args.Length > 0 && args[0] == "--fetch-domain-positions",
            (args, _) => FetchDomainPositionsCommand(args)),
        new("--test-domain-position-fetch", 100, TestCommandPhase.Raw, args => args is ["--test-domain-position-fetch"], (_, _) =>
        {
            DomainPositionFetchTests();
            Console.WriteLine($"===== {passed} passed, {failed} failed, {skipped} skipped =====");
            return failed == 0 ? 0 : 1;
        }),
    ];

    /// <summary>--fetch-domain-positions project.fqproj fresh-outdir [--scope hit-targets|all]. POS1: InterPro Pfam domain
    /// positions for the proteins homology credits can reach (hit-targets, the default) or for every target (all), on a
    /// copy of the project; the input is never written. Writes positions.fqproj, positions_fetch.csv and summary.json.</summary>
    private static int FetchDomainPositionsCommand(string[] args)
    {
        const string usage = "Use --fetch-domain-positions <project.fqproj> <fresh-outdir> [--scope hit-targets|all].";
        string scope = "hit-targets";
        int at = Array.IndexOf(args, "--scope");
        if (at >= 0)
        {
            if (at + 1 >= args.Length || at != 3 || args.Length != 5) throw new ArgumentException(usage);
            scope = args[at + 1];
        }
        else if (args.Length != 3) throw new ArgumentException(usage);
        if (scope is not ("hit-targets" or "all")) throw new ArgumentException(usage);
        string input = Path.GetFullPath(args[1]), output = Path.GetFullPath(args[2]);
        if (Directory.Exists(output) && Directory.EnumerateFileSystemEntries(output).Any()) throw new IOException("Use a fresh, empty output directory.");
        string before = TestFileHash.Upper(input);
        var (file, rows, manifest) = ProjectStore.ReadFqproj(input);
        Directory.CreateDirectory(output);
        var watch = System.Diagnostics.Stopwatch.StartNew();
        double identity = manifest.FamilyMapping?.MinIdentity ?? Homology.HomologyOptions.DefaultMinIdentity;
        IReadOnlyList<string> proteins = scope == "all"
            ? file.MyExtendedFastaItems.Where(p => p != null && !SequenceLabels.IsDecoy(p.SequenceIdentifier ?? string.Empty)).Select(p => p.SequenceIdentifier).ToArray()
            : PositionFetchScope.HomologyNeighbourhood(rows, file, identity);
        double scopeSeconds = watch.Elapsed.TotalSeconds;
        Console.WriteLine("Scope " + scope + ": " + proteins.Count.ToString(CultureInfo.InvariantCulture) + " target proteins ("
            + scopeSeconds.ToString("0", CultureInfo.InvariantCulture) + " s)");
        var progress = new Progress<string>(Console.WriteLine);
        DomainPositionFetchResult result = DomainPositionFetch.FetchAsync(file, proteins, progress: progress).GetAwaiter().GetResult();
        double fetchSeconds = watch.Elapsed.TotalSeconds - scopeSeconds;
        string copy = Path.Combine(output, "positions.fqproj");
        ProjectStore.WriteFqproj(copy, file, rows, manifest);
        var csv = new StringBuilder("protein,accession,status,pfam_instances,release,retrieved_utc,responses\r\n");
        foreach (var o in result.Outcomes)
            csv.Append(string.Join(",", new[] { o.Protein, o.Accession, o.Status, o.PfamInstances.ToString(CultureInfo.InvariantCulture), o.Release,
                o.RetrievedUtc?.ToString("O", CultureInfo.InvariantCulture) ?? string.Empty, o.Responses.ToString(CultureInfo.InvariantCulture) }
                .Select(v => v.Contains(',', StringComparison.Ordinal) ? "\"" + v.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"" : v))).Append("\r\n");
        File.WriteAllText(Path.Combine(output, "positions_fetch.csv"), csv.ToString(), new UTF8Encoding(false));
        var counts = result.Outcomes.GroupBy(o => o.Status).OrderBy(g => g.Key, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.Count());
        File.WriteAllText(Path.Combine(output, "summary.json"), JsonSerializer.Serialize(new
        {
            Input = input, InputSha256 = before, Copy = copy, Scope = scope, ScopeIdentity = identity, ScopeProteins = proteins.Count,
            result.Provider, result.Release, StartedUtc = result.StartedUtc.ToString("O", CultureInfo.InvariantCulture),
            FinishedUtc = result.FinishedUtc.ToString("O", CultureInfo.InvariantCulture), ScopeSeconds = scopeSeconds, FetchSeconds = fetchSeconds,
            Endpoints = new[] { "https://www.ebi.ac.uk/interpro/api/protein/uniprot/{accession}/", "https://www.ebi.ac.uk/interpro/api/entry/pfam/protein/uniprot/{accession}/" },
            Outcomes = counts, PfamInstances = result.Outcomes.Sum(o => o.PfamInstances),
        }, new JsonSerializerOptions { WriteIndented = true }), new UTF8Encoding(false));
        if (TestFileHash.Upper(input) != before) throw new InvalidOperationException("The input project changed during the position fetch.");
        Console.WriteLine("InterPro release " + result.Release + "; " + string.Join("; ", counts.Select(c => c.Key + " " + c.Value.ToString(CultureInfo.InvariantCulture)))
            + "; fetch " + fetchSeconds.ToString("0", CultureInfo.InvariantCulture) + " s");
        Console.WriteLine("Output: " + output);
        return 0;
    }

    /// <summary>InterPro answering each accession about itself (sequence ACDEFGHIKL, one Pfam instance), from release
    /// 101.0 for P00001 and 102.0 for any other accession.</summary>
    private sealed class PerAccessionPositionHandler : HttpMessageHandler
    {
        protected override System.Threading.Tasks.Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, System.Threading.CancellationToken token)
        {
            string path = request.RequestUri!.AbsolutePath.TrimEnd('/');
            string accession = path.Substring(path.LastIndexOf('/') + 1).ToUpperInvariant();
            bool metadata = path.StartsWith("/interpro/api/protein/", StringComparison.Ordinal);
            string body = metadata ? "{\"metadata\":{\"accession\":\"" + accession + "\",\"sequence\":\"ACDEFGHIKL\"}}"
                : PositionInterProReply.Replace("p00001", accession.ToLowerInvariant(), StringComparison.Ordinal);
            var response = new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body) };
            response.Headers.Add("InterPro-Version", accession == "P00001" ? "101.0" : "102.0");
            return System.Threading.Tasks.Task.FromResult(response);
        }
    }

    /// <summary>POS1 known answers with a stubbed InterPro (the J4a position handler): a matching protein gets its Pfam
    /// coordinates and the source record; one InterPro holds with another sequence, one without evidence and one outside
    /// UniProt are reported and left alone; a refused request applies nothing; the scope reaches homologs, not decoys.</summary>
    private static void DomainPositionFetchTests()
    {
        Section("POS1 domain positions fetched for chosen proteins, without a UniProt evidence refresh");
        FamilyClusterFile File() => new()
        {
            MyExtendedFastaItems = new()
            {
                new() { SequenceIdentifier = "sp|P00001|MATCH", Sequence = "ACDEFGHIKL", UserID = 1, Evidence = new ProteinEvidence { Accession = "P00001" } },
                new() { SequenceIdentifier = "sp|P00001|COPY", Sequence = "ACDEFGHIKL", UserID = 2, Evidence = new ProteinEvidence { Accession = "P00001" } },
                new() { SequenceIdentifier = "sp|P00002|OTHER", Sequence = "MMMMMMMMMM", UserID = 3, Evidence = new ProteinEvidence { Accession = "P00002" } },
                new() { SequenceIdentifier = "sp|P00003|BARE", Sequence = "ACDEFGHIKL", UserID = 4 },
                new() { SequenceIdentifier = "LOCAL_7", Sequence = "ACDEFGHIKL", UserID = 5, Evidence = new ProteinEvidence() },
            },
        };
        var all = new[] { "sp|P00001|MATCH", "sp|P00001|COPY", "sp|P00002|OTHER", "sp|P00003|BARE", "LOCAL_7" };
        var file = File();
        using var handler = new PositionHandler();
        DomainPositionFetchResult result = DomainPositionFetch.FetchAsync(file, all, handler).GetAwaiter().GetResult();
        string Status(string protein) => result.Outcomes.Single(o => o.Protein == protein).Status;
        var matched = file.MyExtendedFastaItems[0].Evidence!.Positions;
        Check("POS1 a protein whose database sequence InterPro holds gets its Pfam coordinates, verified against that sequence",
            Status("sp|P00001|MATCH") == DomainPositionFetch.Fetched && matched != null && matched.Pfam.Count == 2
            && matched.SequenceSha256 == ProteinPositionFetcher.SequenceHash("ACDEFGHIKL")
            && ProteinPositionFetcher.MatchesSequence(matched, file.MyExtendedFastaItems[0].Sequence)
            && file.MyExtendedFastaItems[1].Evidence!.Positions?.Pfam.Count == 2 && Status("sp|P00001|COPY") == DomainPositionFetch.Fetched,
            string.Join("; ", result.Outcomes.Select(o => o.Protein + " " + o.Status + " " + o.PfamInstances)));
        Check("POS1 the source is recorded: provider, release, retrieval time and every endpoint with its reply hash",
            matched?.DomainSource is { Provider: "InterPro/Pfam", Release: "101.0" } source && source.RetrievedAtUtc != default
            && source.Responses.Count == 2 && source.Responses.All(r => r.Url.StartsWith("https://www.ebi.ac.uk/interpro/api/", StringComparison.Ordinal) && r.Sha256.Length == 64)
            && result.Release == "101.0" && result.Provider == "InterPro/Pfam");
        Check("POS1 another InterPro sequence, a protein without evidence and a non-UniProt identifier are reported and left without positions",
            Status("sp|P00002|OTHER") == DomainPositionFetch.SequenceDiffers && file.MyExtendedFastaItems[2].Evidence!.Positions == null
            && Status("sp|P00003|BARE") == DomainPositionFetch.NoEvidence && file.MyExtendedFastaItems[3].Evidence == null
            && Status("LOCAL_7") == DomainPositionFetch.NotUniProt && file.MyExtendedFastaItems[4].Evidence!.Positions == null);
        Check("POS1 the UniProt evidence fields are untouched", file.MyExtendedFastaItems[0].Evidence!.Accession == "P00001"
            && file.MyExtendedFastaItems[0].Evidence!.Pfam.Count == 0 && file.MyExtendedFastaItems[0].Evidence!.Positions!.Features.Count == 0);
        var refused = File();
        string beforeRefused = JsonSerializer.Serialize(refused.MyExtendedFastaItems.Select(i => i.Evidence?.Positions));
        using var failing = new PositionHandler { FailInterPro = true };
        bool threw = Throws<HttpRequestException>(() => DomainPositionFetch.FetchAsync(refused, all, failing).GetAwaiter().GetResult());
        Check("POS1 a refused request applies nothing", threw
            && JsonSerializer.Serialize(refused.MyExtendedFastaItems.Select(i => i.Evidence?.Positions)) == beforeRefused);
        // Two proteins answered from two InterPro releases: nothing is applied.
        var twoReleases = new FamilyClusterFile
        {
            MyExtendedFastaItems = new()
            {
                new() { SequenceIdentifier = "sp|P00001|ONE", Sequence = "ACDEFGHIKL", UserID = 1, Evidence = new ProteinEvidence { Accession = "P00001" } },
                new() { SequenceIdentifier = "sp|P00004|TWO", Sequence = "ACDEFGHIKL", UserID = 2, Evidence = new ProteinEvidence { Accession = "P00004" } },
            },
        };
        using var releases = new PerAccessionPositionHandler();
        bool refusedReleases = Throws<InvalidDataException>(() =>
            DomainPositionFetch.FetchAsync(twoReleases, new[] { "sp|P00001|ONE", "sp|P00004|TWO" }, releases).GetAwaiter().GetResult());
        Check("POS1 two InterPro releases in one fetch apply nothing",
            refusedReleases && twoReleases.MyExtendedFastaItems.All(i => i.Evidence?.Positions == null));

        // The scope: a peptide contained in one target and 9 of 10 like another reaches both; decoys and unrelated targets stay out.
        var scoped = new FamilyClusterFile
        {
            MyExtendedFastaItems = new()
            {
                new() { SequenceIdentifier = "sp|Q00001|A", Sequence = "MAYHGSDWMKFTPPPPP", UserID = 1 },
                new() { SequenceIdentifier = "sp|Q00002|B", Sequence = "MAYHGSDWMKYTPPPPP", UserID = 2 },
                new() { SequenceIdentifier = "sp|Q00003|C", Sequence = "MAWWWWWWWWWWPPPPP", UserID = 3 },
                new() { SequenceIdentifier = SequenceLabels.DecoyPrefix + "sp|Q00001|A", Sequence = "PPPPPTFKMWDSGHYAMYHGSDWMKFT", UserID = 1 },
            },
        };
        var rows = new List<QuantRow> { new() { Side = NativeQuantFractions.SideIdentified, Run = "r", Sequence = "YHGSDWMKFT", EnvelopeSum = 1, IsotopeAreas = new[] { 1.0 } } };
        var reach = PositionFetchScope.HomologyNeighbourhood(rows, scoped, .8);
        Check("POS1 the hit-target scope reaches every target past the identity gate, not decoys or unrelated targets",
            reach.SequenceEqual(new[] { "sp|Q00001|A", "sp|Q00002|B" }), string.Join(", ", reach));
    }
}
