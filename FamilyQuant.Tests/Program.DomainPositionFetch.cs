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

    /// <summary>--fetch-domain-positions project.fqproj fresh-outdir [--scope hit-targets|neighbourhood|all|list FILE]. POS1:
    /// InterPro Pfam domain positions on a copy of the project; the input is never written. Scopes: hit-targets (default),
    /// the targets the production search reaches at the full database under the stored mapping; neighbourhood, every target
    /// any stored peptide reaches past the identity gate (all targets when broader experimental gates are recorded);
    /// all, every target; list, the protein identifiers
    /// in FILE (one per line, or a CSV with a "protein" column, such as a ladder's rule_position_sources.csv, so every
    /// withholding step's homology targets are covered). hit-targets and neighbourhood read the stored quantitation, so a
    /// project not yet quantified has an empty scope there; an empty scope is refused, never written as a fetch.
    /// --reuse EARLIER.fqproj copies the positions an earlier fetch stored for the same accession and sequence, with their
    /// original source record, and fetches only the rest. Writes positions.fqproj, positions_fetch.csv and summary.json.</summary>
    private static int FetchDomainPositionsCommand(string[] args, HttpMessageHandler? handler = null, UniProtFetchOptions? options = null)
    {
        const string usage = "Use --fetch-domain-positions <project.fqproj> <fresh-outdir> [--scope hit-targets|neighbourhood|all|list <file>] [--reuse <earlier.fqproj>].";
        if (args.Length < 3) throw new ArgumentException(usage);
        string scope = "hit-targets", listPath = string.Empty, reusePath = string.Empty;
        bool scoped = false;
        for (int i = 3; i < args.Length; i++)
        {
            if (args[i] == "--scope" && i + 1 < args.Length && !scoped)
            {
                scoped = true;
                scope = args[++i];
                if (scope == "list") { if (++i >= args.Length) throw new ArgumentException(usage); listPath = Path.GetFullPath(args[i]); }
                else if (scope is not ("hit-targets" or "neighbourhood" or "all")) throw new ArgumentException(usage);
            }
            else if (args[i] == "--reuse" && i + 1 < args.Length && reusePath.Length == 0) reusePath = Path.GetFullPath(args[++i]);
            else throw new ArgumentException(usage);
        }
        string input = Path.GetFullPath(args[1]), output = Path.GetFullPath(args[2]);
        if (Directory.Exists(output) && Directory.EnumerateFileSystemEntries(output).Any()) throw new IOException("Use a fresh, empty output directory.");
        string before = TestFileHash.Upper(input);
        var (file, rows, manifest) = ProjectStore.ReadFqproj(input);
        var watch = System.Diagnostics.Stopwatch.StartNew();
        double identity = manifest.FamilyMapping?.MinIdentity ?? Homology.HomologyOptions.DefaultMinIdentity;
        var storedOptions = Homology.HomologyDefaults.ForStoredMapping(manifest.FamilyMapping);
        IReadOnlyList<string> targets = file.MyExtendedFastaItems.Where(p => p != null && !SequenceLabels.IsDecoy(p.SequenceIdentifier ?? string.Empty))
            .Select(p => p.SequenceIdentifier).ToArray();
        IReadOnlyList<string> proteins = scope switch
        {
            "all" => targets,
            "neighbourhood" => PositionFetchScope.HomologyNeighbourhood(rows, file, identity, productionOptions: storedOptions),
            "list" => ProteinList(listPath),
            _ => PositionFetchScope.ReachedTargets(FamilyEnvelopeQuant.SearchCuration(rows, file, storedOptions), file),
        };
        double scopeSeconds = watch.Elapsed.TotalSeconds;
        var present = targets.ToHashSet(StringComparer.Ordinal);
        int notInProject = proteins.Count(p => !present.Contains(p));
        Console.WriteLine("Scope " + scope + ": " + proteins.Count.ToString(CultureInfo.InvariantCulture) + " target proteins, "
            + notInProject.ToString(CultureInfo.InvariantCulture) + " of them not in this project ("
            + scopeSeconds.ToString("0", CultureInfo.InvariantCulture) + " s)");
        if (proteins.Count == notInProject)
            throw new InvalidOperationException("The " + scope + " scope holds no protein of this project"
                + (rows.Count == 0 && scope is "hit-targets" or "neighbourhood"
                    ? ": the project has no stored quantitation yet, and this scope reads its peptides. Use --scope list <file> or all." : ".")
                + " Nothing was written.");
        Directory.CreateDirectory(output);
        string reuseHash = reusePath.Length == 0 ? string.Empty : TestFileHash.Upper(reusePath);
        FamilyClusterFile? earlier = reusePath.Length == 0 ? null : ProjectStore.ReadFqproj(reusePath).fcf;
        var progress = new Progress<string>(Console.WriteLine);
        DomainPositionFetchResult result = DomainPositionFetch.FetchAsync(file, proteins, handler, progress: progress, options: options, reuse: earlier)
            .GetAwaiter().GetResult();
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
            Input = input, InputSha256 = before, Copy = copy, Scope = scope, ScopeList = listPath, ScopeIdentity = identity, ScopeProteins = proteins.Count,
            ScopeNotInProject = notInProject, ScopeExpandedForExperimentalGates = scope == "neighbourhood" && PositionFetchScope.NeedsAllTargets(storedOptions),
            Reuse = reusePath, ReuseSha256 = reuseHash,
            result.Provider, result.Release, StartedUtc = result.StartedUtc.ToString("O", CultureInfo.InvariantCulture),
            FinishedUtc = result.FinishedUtc.ToString("O", CultureInfo.InvariantCulture), ScopeSeconds = scopeSeconds, FetchSeconds = fetchSeconds,
            Endpoints = new[] { "https://www.ebi.ac.uk/interpro/api/protein/uniprot/{accession}/", "https://www.ebi.ac.uk/interpro/api/entry/pfam/protein/uniprot/{accession}/" },
            ParallelRequests = DomainPositionFetch.ParallelRequests, AttemptsPerRequest = DomainPositionFetch.Attempts, result.Retries, result.GroupingStamps,
            Outcomes = counts, PfamInstances = result.Outcomes.Sum(o => o.PfamInstances),
        }, new JsonSerializerOptions { WriteIndented = true }), new UTF8Encoding(false));
        if (TestFileHash.Upper(input) != before) throw new InvalidOperationException("The input project changed during the position fetch.");
        Console.WriteLine("InterPro release " + result.Release + "; " + string.Join("; ", counts.Select(c => c.Key + " " + c.Value.ToString(CultureInfo.InvariantCulture)))
            + "; fetch " + fetchSeconds.ToString("0", CultureInfo.InvariantCulture) + " s; InterPro retries " + result.Retries.ToString(CultureInfo.InvariantCulture)
            + "; grouping stamps: " + result.GroupingStamps);
        Console.WriteLine("Output: " + output);
        return 0;
    }

    /// <summary>Protein identifiers from a list file: one per line, or the "protein" column of a CSV with a header.</summary>
    private static IReadOnlyList<string> ProteinList(string path)
        => PositionFetchScope.ReadProteinList(System.IO.File.ReadAllText(path));

    /// <summary>InterPro refusing its first request with HTTP 429, then answering through the inner handler.</summary>
    private sealed class ThrottleOnceHandler(HttpMessageHandler inner) : DelegatingHandler(inner)
    {
        private int calls;
        protected override System.Threading.Tasks.Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, System.Threading.CancellationToken token) =>
            System.Threading.Interlocked.Increment(ref calls) == 1
                ? System.Threading.Tasks.Task.FromResult(new HttpResponseMessage((HttpStatusCode)429))
                : base.SendAsync(request, token);
    }

    /// <summary>InterPro holding no record of P00009 (an empty 204 for its metadata), answering everything else through
    /// the inner handler.</summary>
    private sealed class NoRecordHandler(HttpMessageHandler inner) : DelegatingHandler(inner)
    {
        protected override System.Threading.Tasks.Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, System.Threading.CancellationToken token) =>
            request.RequestUri!.AbsolutePath.Equals("/interpro/api/protein/uniprot/P00009/", StringComparison.OrdinalIgnoreCase)
                ? System.Threading.Tasks.Task.FromResult(new HttpResponseMessage(HttpStatusCode.NoContent))
                : base.SendAsync(request, token);
    }

    /// <summary>Records every requested path, then answers through the inner handler.</summary>
    private sealed class RecordingHandler(HttpMessageHandler inner, List<string> paths) : DelegatingHandler(inner)
    {
        protected override System.Threading.Tasks.Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, System.Threading.CancellationToken token)
        {
            lock (paths) paths.Add(request.RequestUri!.AbsolutePath);
            return base.SendAsync(request, token);
        }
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

    private sealed class MissingReleaseForOneHandler(HttpMessageHandler inner) : DelegatingHandler(inner)
    {
        protected override async System.Threading.Tasks.Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, System.Threading.CancellationToken token)
        {
            var response = await base.SendAsync(request, token);
            if (request.RequestUri!.AbsolutePath.Contains("/P00004/", StringComparison.OrdinalIgnoreCase)) response.Headers.Remove("InterPro-Version");
            return response;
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
        // A busy InterPro (HTTP 429) is waited out through the shared retry schedule and counted; the wait is stubbed.
        var throttled = File();
        var waits = new List<TimeSpan>();
        using var throttle = new ThrottleOnceHandler(new PositionHandler());
        var noWait = new UniProtFetchOptions { DelayAsync = (wait, _) => { lock (waits) waits.Add(wait); return System.Threading.Tasks.Task.CompletedTask; } };
        DomainPositionFetchResult retried = DomainPositionFetch.FetchAsync(throttled, new[] { "sp|P00001|MATCH" }, throttle, options: noWait).GetAwaiter().GetResult();
        Check("POS1 a busy InterPro is retried after the shared wait, counted, and the positions still apply",
            retried.Retries == 1 && waits.SequenceEqual(new[] { TimeSpan.FromSeconds(5) })
            && retried.Outcomes.Single().Status == DomainPositionFetch.Fetched && throttled.MyExtendedFastaItems[0].Evidence!.Positions?.Pfam.Count == 2,
            retried.Retries + " retries; waits " + string.Join(", ", waits));
        // InterPro's empty 204 for an accession it does not hold is that protein's status, not a failed fetch.
        var unheld = File();
        unheld.MyExtendedFastaItems.Add(new() { SequenceIdentifier = "tr|P00009|UNHELD", Sequence = "ACDEFGHIKL", UserID = 6, Evidence = new ProteinEvidence { Accession = "P00009" } });
        using var noRecord = new NoRecordHandler(new PositionHandler());
        DomainPositionFetchResult unheldResult = DomainPositionFetch.FetchAsync(unheld, new[] { "sp|P00001|MATCH", "tr|P00009|UNHELD" }, noRecord).GetAwaiter().GetResult();
        Check("POS1 an accession InterPro holds no record of (empty 204) is reported as not in InterPro, and the others still apply",
            unheldResult.Outcomes.Single(o => o.Protein == "tr|P00009|UNHELD").Status == DomainPositionFetch.NotInInterPro
            && unheld.MyExtendedFastaItems[5].Evidence!.Positions == null
            && unheldResult.Outcomes.Single(o => o.Protein == "sp|P00001|MATCH").Status == DomainPositionFetch.Fetched
            && unheld.MyExtendedFastaItems[0].Evidence!.Positions?.Pfam.Count == 2,
            string.Join("; ", unheldResult.Outcomes.Select(o => o.Protein + " " + o.Status)));
        // Reuse: the first fetch above is the earlier project. A matching accession and sequence is copied with its
        // source record and never requested; a changed sequence is fetched again.
        var reused = File();
        reused.MyExtendedFastaItems[1].Sequence = "ACDEFGHIKM";
        var asked = new List<string>();
        using var recording = new RecordingHandler(new PositionHandler(), asked);
        DomainPositionFetchResult reuseResult = DomainPositionFetch.FetchAsync(reused, new[] { "sp|P00001|MATCH", "sp|P00001|COPY" }, recording, reuse: file)
            .GetAwaiter().GetResult();
        var copied = reused.MyExtendedFastaItems[0].Evidence!.Positions;
        Check("POS1 earlier positions for the same accession and sequence are reused with their original source, without a request",
            reuseResult.Outcomes.Single(o => o.Protein == "sp|P00001|MATCH").Status == DomainPositionFetch.Reused
            && copied != null && JsonSerializer.Serialize(copied.Pfam) == JsonSerializer.Serialize(matched!.Pfam)
            && JsonSerializer.Serialize(copied.DomainSource) == JsonSerializer.Serialize(matched.DomainSource)
            && reuseResult.Outcomes.Single(o => o.Protein == "sp|P00001|MATCH").RetrievedUtc == matched.DomainSource!.RetrievedAtUtc,
            reuseResult.Outcomes.Select(o => o.Protein + " " + o.Status).Aggregate("", (a, b) => a + b + "; ") + string.Join(" ", asked));
        Check("POS1 a protein whose sequence differs from the earlier one is fetched again, not reused",
            reuseResult.Outcomes.Single(o => o.Protein == "sp|P00001|COPY").Status == DomainPositionFetch.SequenceDiffers
            && reused.MyExtendedFastaItems[1].Evidence!.Positions == null && asked.Count == 1 && asked[0] == "/interpro/api/protein/uniprot/P00001/",
            string.Join(" ", asked));
        var mixed = new FamilyClusterFile
        {
            MyExtendedFastaItems = new()
            {
                new() { SequenceIdentifier = "sp|P00001|MATCH", Sequence = "ACDEFGHIKL", UserID = 1, Evidence = new ProteinEvidence { Accession = "P00001" } },
                new() { SequenceIdentifier = "sp|P00004|TWO", Sequence = "ACDEFGHIKL", UserID = 2, Evidence = new ProteinEvidence { Accession = "P00004" } },
            },
        };
        using var newer = new PerAccessionPositionHandler();
        bool refusedMixed = Throws<InvalidDataException>(() =>
            DomainPositionFetch.FetchAsync(mixed, new[] { "sp|P00001|MATCH", "sp|P00004|TWO" }, newer, reuse: file).GetAwaiter().GetResult());
        Check("POS1 reused positions from one release and fetched positions from another apply nothing",
            refusedMixed && mixed.MyExtendedFastaItems.All(i => i.Evidence?.Positions == null));
        // The command refuses an empty scope: a project without stored quantitation reaches no hit target.
        string folder = Path.Combine(Path.GetTempPath(), "pos1-empty-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        string unquantified = Path.Combine(folder, "unquantified.fqproj"), refusedOut = Path.Combine(folder, "out");
        ProjectStore.WriteFqproj(unquantified, File(), new List<QuantRow>(), new QuantManifest());
        bool emptyRefused = Throws<InvalidOperationException>(() => FetchDomainPositionsCommand(new[] { "--fetch-domain-positions", unquantified, refusedOut }));
        Check("POS1 the command refuses an empty scope (a project not yet quantified has no hit targets) and writes nothing",
            emptyRefused && !Directory.Exists(refusedOut));
        Directory.Delete(folder, true);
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
        Check("POS1 the neighbourhood scope reaches every target past the identity gate, not decoys or unrelated targets",
            reach.SequenceEqual(new[] { "sp|Q00001|A", "sp|Q00002|B" }), string.Join(", ", reach));
        var noDecoy = new FamilyClusterFile { MyExtendedFastaItems = scoped.MyExtendedFastaItems.Where(i => !SequenceLabels.IsDecoy(i.SequenceIdentifier)).ToList() };
        var reachedTargets = PositionFetchScope.ReachedTargets(FamilyEnvelopeQuant.SearchCuration(rows, noDecoy, new Homology.HomologyOptions()), noDecoy);
        string list = Path.Combine(Path.GetTempPath(), "pos1-list-" + Guid.NewGuid().ToString("N") + ".csv");
        System.IO.File.WriteAllLines(list, new[] { "rule,step,protein", "HR1+A,0,sp|Q00002|B", "HR1+A,1,sp|Q00002|B", "HR1+A,2,\"sp|Q00003|C\"" });
        var listed = ProteinList(list);
        System.IO.File.Delete(list);
        Check("POS1 the hit-target scope is what the production search reached (the identified best-score hit), and a list scope reads a protein column",
            reachedTargets.SequenceEqual(new[] { "sp|Q00001|A" }) && listed.SequenceEqual(new[] { "sp|Q00002|B", "sp|Q00003|C" }),
            string.Join(", ", reachedTargets) + " | " + string.Join(", ", listed));
        DomainPositionReviewTests();
    }

    private static void DomainPositionReviewTests()
    {
        string directory = Path.Combine(Path.GetTempPath(), "FamilyQuant.Tests", "pos1-review-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        string list = Path.Combine(directory, "quoted.csv");
        System.IO.File.WriteAllText(list, "\"note\",\"protein\"\r\n\"comma, and \"\"quote\"\"\",\"sp|P00001|ONE\"\r\n\"two\nlines\",\"sp|P00004|TWO\"\r\n");
        Check("POS1 list scope reads quoted native CSV fields and multiline cells", ProteinList(list).SequenceEqual(new[] { "sp|P00001|ONE", "sp|P00004|TWO" }));
        string invalidList = Path.Combine(directory, "invalid.csv");
        System.IO.File.WriteAllText(invalidList, "note,protein\nmissing-column\n");
        Check("POS1 malformed list rows are refused instead of selecting the wrong protein", Throws<InvalidDataException>(() => ProteinList(invalidList)));

        var mixed = new FamilyClusterFile { MyExtendedFastaItems = new()
        {
            new() { SequenceIdentifier = "sp|P00001|ONE", Sequence = "ACDEFGHIKL", UserID = 1, Evidence = new ProteinEvidence { Accession = "P00001" } },
            new() { SequenceIdentifier = "sp|P00004|TWO", Sequence = "ACDEFGHIKL", UserID = 2, Evidence = new ProteinEvidence { Accession = "P00004" } },
        } };
        DomainPositionFetchResult? mixedResult = null;
        using (var handler = new MissingReleaseForOneHandler(new PerAccessionPositionHandler()))
            try { mixedResult = DomainPositionFetch.FetchAsync(mixed, mixed.MyExtendedFastaItems.Select(p => p.SequenceIdentifier).ToArray(), handler).GetAwaiter().GetResult(); }
            catch (InvalidDataException) { }
        Check("POS1 an unreported release uses dated receipts without inventing a batch-wide release",
            mixedResult != null && mixedResult.Release == "" && mixedResult.Outcomes.All(o => o.Status == DomainPositionFetch.Fetched)
            && mixed.MyExtendedFastaItems[0].Evidence?.Positions?.DomainSource?.Release == "101.0"
            && mixed.MyExtendedFastaItems[1].Evidence?.Positions?.DomainSource is { Release.Length: 0 } dated
            && dated.RetrievedAtUtc != default && dated.Responses.All(r => r.Url.Length > 0 && r.Sha256.Length > 0));

        const string query = "ACDEYGH";
        var file = new FamilyClusterFile { MyExtendedFastaItems = new()
        {
            new() { SequenceIdentifier = "sp|P00001|WINDOW", Sequence = "ACDEFGHIKL", UserID = 1,
                Evidence = new() { Accession = "P00001", Pfam = new() { new() { Accession = "PF12345" } } } },
            new() { SequenceIdentifier = "sp|P00002|CARRIER", Sequence = "WWWWWWWWWW", UserID = 2,
                Evidence = new() { Accession = "P00002", Pfam = new() { new() { Accession = "PF12345" } } } },
        } };
        var rows = new[] { NativeQuantFractions.SideIdentified, NativeQuantFractions.SideDeNovo }.Select((side, i) => new QuantRow
            { Side = side, Sequence = query, Run = "fixture", Scan = i + 1, Charge = 2, EnvelopeSum = 10, IsotopeAreas = new[] { 10d } }).ToList();
        var settings = new Homology.HomologyOptions { SharedDomainAttribution = new() { Scope = Homology.HomologyShortWindowEvidenceScope.IdentifiedOnly } };
        var before = FamilyEnvelopeQuant.BuildAttributionFromCuration(rows, file, settings);
        var rewrittenGate = new Homology.HomologyOptions { Science = new() { QueryRole = Homology.HomologyQueryRole.DeNovo,
            TagErrors = new() { Enabled = true } } };
        Check("POS1 experimental gates use a conservative target superset rather than a raw-identity omission",
            PositionFetchScope.HomologyNeighbourhood(rows, file, 1, productionOptions: rewrittenGate)
                .SequenceEqual(new[] { "sp|P00001|WINDOW", "sp|P00002|CARRIER" }));
        var manifest = new QuantManifest { FamilyMapping = FamilyEnvelopeQuant.ProvenanceForScience(file, .8, null,
            sharedDomainAttribution: settings.SharedDomainAttribution, sharedDomainCoverage: before.SharedDomainAudit) };
        FamilyCompositionStudy.StoreRunShares(manifest, FamilyEnvelopeQuant.AttributePeptides(FamilyEnvelopeQuant.PreparePeptides(rows), before));
        string project = Path.Combine(directory, "input.fqproj"), output = Path.Combine(directory, "native");
        ProjectStore.WriteFqproj(project, file, rows, manifest); string hash = TestFileHash.Upper(project);
        string proteins = Path.Combine(directory, "targets.txt"); System.IO.File.WriteAllText(proteins, "sp|P00001|WINDOW\n");
        using (var handler = new PositionHandler())
            FetchDomainPositionsCommand(new[] { "--fetch-domain-positions", project, output, "--scope", "list", proteins }, handler);
        var loaded = ProjectStore.ReadFqproj(Path.Combine(output, "positions.fqproj"));
        var afterOptions = Homology.HomologyDefaults.ForStoredMapping(loaded.manifest.FamilyMapping);
        var after = FamilyEnvelopeQuant.BuildAttributionFromCuration(loaded.quant, loaded.fcf, afterOptions);
        Check("POS1 native copy feeds verified coordinates to identified-only A and its eligible coverage audit",
            TestFileHash.Upper(project) == hash && after.IdentifiedBySequence[query].SequenceEqual(new[] { 1, 2 })
            && after.DeNovoBySequence[query].SequenceEqual(new[] { 1 })
            && before.SharedDomainAudit?.NoPositionsTargetHits == 1 && after.SharedDomainAudit is { HomologyTargetHits: 1, NoPositionsTargetHits: 0 }
            && loaded.fcf.MyExtendedFastaItems[0].Evidence?.Positions?.DomainSource?.Release == "101.0");
        afterOptions.SharedDomainAttribution = afterOptions.SharedDomainAttribution!.WithScope(Homology.HomologyShortWindowEvidenceScope.AllRoutes);
        Check("POS1 the same fetched coordinates support the recorded all-routes A alternative",
            FamilyEnvelopeQuant.BuildAttributionFromCuration(loaded.quant, loaded.fcf, afterOptions).DeNovoBySequence[query].Count == 2);
        Check("POS1 a position refresh cannot silently reuse old A-derived study values",
            FamilyStudyMembership.Problem(loaded.fcf, loaded.manifest)?.Contains("domain positions", StringComparison.Ordinal) == true);
    }
}
