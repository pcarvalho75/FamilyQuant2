using FamilyQuant.DeNovo;
using FamilyQuant.Evidence;
using FamilyQuant.Panels;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace FamilyQuant.Tests;

internal static partial class Program
{
    [TestCommandTable]
    private static IEnumerable<TestCommand> CurationLeaveOneOutCommands() =>
    [
        new("--curation-leave-one-out", 100, TestCommandPhase.Raw,
            a => a.Length > 0 && a[0] == "--curation-leave-one-out", (a, _) => RunCurationLeaveOneOut(a)),
        new("--test-curation-leave-one-out", 100, TestCommandPhase.Normalized,
            a => a is ["--test-curation-leave-one-out"], (_, workDir) =>
            {
                CurationLeaveOneOutTests(Path.Combine(workDir, "curation-loo"));
                Console.WriteLine($"===== {passed} passed, {failed} failed, {skipped} skipped =====");
                return failed == 0 ? 0 : 1;
            }),
    ];

    private static int RunCurationLeaveOneOut(string[] args)
    {
        if (args.Length != 3) throw new ArgumentException("--curation-leave-one-out <project.fqproj> <new-output-directory>");
        string source = Path.GetFullPath(args[1]), output = Path.GetFullPath(args[2]);
        if (!source.EndsWith(ProjectStore.Extension, StringComparison.OrdinalIgnoreCase)) throw new ArgumentException("Choose a .fqproj project.");
        if (Directory.Exists(output) || File.Exists(output)) throw new IOException("Choose a new output directory.");
        string hash = TestFileHash.Upper(source);
        Directory.CreateDirectory(output);
        string copy = Path.Combine(output, Path.GetFileNameWithoutExtension(source) + "-loo-copy" + ProjectStore.Extension);
        File.Copy(source, copy);
        var (file, quant, manifest) = ProjectStore.ReadFqproj(copy);
        var result = CurationLeaveOneOut.Run(file, quant, manifest, (done, total) =>
        {
            if (done % 20 == 0 || done == total) Console.WriteLine($"Leave one out: {done.ToString(CultureInfo.InvariantCulture)}/{total.ToString(CultureInfo.InvariantCulture)}");
        });
        if (TestFileHash.Upper(source) != hash || TestFileHash.Upper(copy) != hash)
            throw new IOException("The input project changed during the check; the result cannot be published.");
        foreach (var table in CurationLeaveOneOut.Tables(result))
            File.WriteAllText(Path.Combine(output, table.FileName), table.Csv(), new UTF8Encoding(false));
        File.WriteAllBytes(Path.Combine(output, "leave_one_out.xlsx"), CurationLeaveOneOut.Workbook(result));
        var json = new JsonSerializerOptions { WriteIndented = true, Converters = { new JsonStringEnumConverter() } };
        File.WriteAllText(Path.Combine(output, "summary.json"), JsonSerializer.Serialize(result, json), new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(output, "provenance.json"), JsonSerializer.Serialize(new
        {
            Input = source, InputSha256 = hash, Copy = Path.GetFileName(copy),
            CoreAssemblySha256 = TestFileHash.Upper(typeof(CurationLeaveOneOut).Assembly.Location),
            file.SourceSha256, file.DomainSource, EvidenceProvider = file.EvidenceSource?.Provider,
            EvidenceRelease = file.EvidenceSource?.Release, result.Options, manifest.FamilyMapping,
        }, json), new UTF8Encoding(false));
        Console.WriteLine(FormattableString.Invariant($"{result.Counts.Right} right; {result.Counts.Wrong} wrong; {result.Counts.Abstained} abstained; {result.Counts.Unscorable} unscorable; {result.Counts.Scorable} scorable."));
        if (result.Counts.WeightedRightFraction is double right)
            Console.WriteLine(FormattableString.Invariant($"Signal-weighted fractions: right {right:R}; wrong {result.Counts.WeightedWrongFraction:R}; abstained {result.Counts.WeightedAbstainedFraction:R}; denominator {result.Counts.ScorableSignal:R}."));
        Console.WriteLine(result.SignalStatus);
        Console.WriteLine("Curation leave-one-out: " + output);
        return 0;
    }

    private static void CurationLeaveOneOutTests(string workDir)
    {
        string root = Path.Combine(workDir, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        var file = LooFixture();
        var quant = new List<QuantRow>();
        void Add(string sequence, double signal) => quant.Add(new QuantRow
        {
            Side = NativeQuantFractions.SideIdentified, Run = "loo_run", Scan = quant.Count + 1,
            Sequence = sequence, Charge = 2, PrecursorMz = 500 + quant.Count,
            EnvelopeSum = signal, IsotopeAreas = new[] { signal },
        });
        Add(LooRightTail, 100); Add(LooWrongTail, 200); Add(LooAbstainTail, 300); Add(LooSharedTail, 400);
        Add(LooMotifA[..12], 50); // Several proteins in one family: never duplicate or split it across proteins.
        Add("PPPPPGGGGGAAAAATTTTT", 500); // Unscorable protein signal cannot enter the known-answer denominator.
        var manifest = new QuantManifest { FamilyMapping = FamilyEnvelopeQuant.ProvenanceFor(file, .8) };
        string source = Path.Combine(root, "panel.fqproj"), output = Path.Combine(root, "result");
        ProjectStore.WriteFqproj(source, file, quant, manifest);
        string hash = TestFileHash.Upper(source);
        try { RunCurationLeaveOneOut(new[] { "--curation-leave-one-out", source, output }); }
        catch (Exception ex) { Check("LO1 native command computes the synthetic panel", false, ex.Message); return; }
        using var json = JsonDocument.Parse(File.ReadAllText(Path.Combine(output, "summary.json")));
        JsonElement result = json.RootElement, counts = result.GetProperty("Counts");
        Check("LO1 known answers include right, wrong, abstained and unscorable", counts.GetProperty("Right").GetInt32() == 8
            && counts.GetProperty("Wrong").GetInt32() == 2 && counts.GetProperty("Abstained").GetInt32() == 1
            && counts.GetProperty("Unscorable").GetInt32() == 1);
        using (var summaryCsv = new Microsoft.VisualBasic.FileIO.TextFieldParser(Path.Combine(output, "leave_one_out_summary.csv"))
            { HasFieldsEnclosedInQuotes = true })
        {
            summaryCsv.SetDelimiters(",");
            string[] headers = summaryCsv.ReadFields()!, values = summaryCsv.ReadFields()!;
            int scorable = Array.IndexOf(headers, "scorable");
            Check("STAT2 LO1 summary states the existing scorable count explicitly", counts.GetProperty("Scorable").GetInt32() == 11
                && scorable >= 0 && values[scorable] == "11");
        }
        Check("LO1 uses recorded grouping identity and coverage, not validation defaults",
            result.GetProperty("Options").GetProperty("AnnotatedIdentityPercent").GetDouble() == 83
            && result.GetProperty("Options").GetProperty("MinQueryAlignedPercent").GetInt32() == 75);
        var rows = result.GetProperty("Rows").EnumerateArray().ToArray();
        JsonElement Row(string accession) => rows.Single(r => r.GetProperty("Accession").GetString() == accession);
        Check("LO1 shared-domain wrong is marked from Pfam evidence", Row("P00110").GetProperty("SharedDomain").GetBoolean()
            && Row("P00110").GetProperty("SharedPfam").EnumerateArray().Single().GetString() == "PF-SHARED");
        Check("LO1 disjoint-domain wrong is not marked by a class name", !Row("P00109").GetProperty("SharedDomain").GetBoolean());
        Check("LO1 signal weighting pools attributable ion current", Math.Abs(counts.GetProperty("WeightedRightFraction").GetDouble() - .1) < 1e-12
            && Math.Abs(counts.GetProperty("WeightedWrongFraction").GetDouble() - .6) < 1e-12
            && Math.Abs(counts.GetProperty("WeightedAbstainedFraction").GetDouble() - .3) < 1e-12);
        Check("LO1 unscorable signal is reported outside the known-answer denominator",
            counts.GetProperty("ScorableSignal").GetDouble() == 1000 && counts.GetProperty("UnscorableSignal").GetDouble() == 500);
        Check("LO1 protein share retains unresolved within-family signal in its denominator",
            Math.Abs(Row("P00102").GetProperty("ShareOfFamilyUniqueSignal").GetDouble() - 100.0 / 650) < 1e-12);
        Check("LO1 ambiguous protein support carries no attributable signal",
            Row("P00101").GetProperty("AttributableSignal").GetDouble() == 0
            && Row("P00101").GetProperty("SignalStatus").GetString()!.Contains("no attributable signal", StringComparison.OrdinalIgnoreCase));
        Check("LO1 class counts and weighted fractions remain separate", result.GetProperty("PerClass").EnumerateArray()
            .Any(c => c.GetProperty("TrueClass").GetString() == "A" && c.GetProperty("Right").GetInt32() == 2
                && Math.Abs(c.GetProperty("WeightedWrongFraction").GetDouble() - 1.0 / 3) < 1e-12));
        Check("LO1 confusion table contains only wrong answers", result.GetProperty("Confusion").EnumerateArray()
            .Sum(c => c.GetProperty("Count").GetInt32()) == 2);
        Check("LO1 source project is unchanged and the working copy is byte identical", TestFileHash.Upper(source) == hash
            && TestFileHash.Upper(Path.Combine(output, "panel-loo-copy.fqproj")) == hash);
        string[] tables = { "leave_one_out.csv", "leave_one_out_summary.csv", "leave_one_out_confusion.csv" };
        Check("LO1 CSVs explain expectations and signal availability", tables.All(t => File.Exists(Path.Combine(output, t)))
            && File.ReadAllText(Path.Combine(output, tables[0])).Contains("shared_domain", StringComparison.Ordinal)
            && rows.All(r => r.GetProperty("Reason").GetString()!.Length > 0));
        using (var zip = ZipFile.OpenRead(Path.Combine(output, "leave_one_out.xlsx")))
        {
            string workbook = new StreamReader(zip.GetEntry("xl/workbook.xml")!.Open()).ReadToEnd();
            string sheet = new StreamReader(zip.GetEntry("xl/worksheets/sheet2.xml")!.Open()).ReadToEnd();
            Check("LO1 workbook includes the protein sheet and signal columns", workbook.Contains("Leave one out", StringComparison.Ordinal)
                && sheet.Contains("attributable_signal", StringComparison.Ordinal));
        }
        string noQuant = Path.Combine(root, "counts.fqproj"), countsOut = Path.Combine(root, "counts-result");
        ProjectStore.WriteFqproj(noQuant, file, new List<QuantRow>(), new QuantManifest());
        RunCurationLeaveOneOut(new[] { "--curation-leave-one-out", noQuant, countsOut });
        using var noQuantJson = JsonDocument.Parse(File.ReadAllText(Path.Combine(countsOut, "summary.json")));
        Check("LO1 without quantitation reports counts only and unavailable weights",
            !noQuantJson.RootElement.GetProperty("SignalAvailable").GetBoolean()
            && noQuantJson.RootElement.GetProperty("Counts").GetProperty("Right").GetInt32() == 8
            && noQuantJson.RootElement.GetProperty("Counts").GetProperty("WeightedRightFraction").ValueKind == JsonValueKind.Null
            && noQuantJson.RootElement.GetProperty("Rows").EnumerateArray().All(r => r.GetProperty("AttributableSignal").ValueKind == JsonValueKind.Null));
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("pt-BR");
            string repeat = Path.Combine(root, "repeat");
            RunCurationLeaveOneOut(new[] { "--curation-leave-one-out", source, repeat });
            Check("LO1 CSV and workbook bytes repeat across cultures", tables.Append("leave_one_out.xlsx").All(t =>
                File.ReadAllBytes(Path.Combine(output, t)).SequenceEqual(File.ReadAllBytes(Path.Combine(repeat, t)))));
        }
        finally { CultureInfo.CurrentCulture = previous; }
        CurationLeaveOneOutEdgeTests(file, quant, manifest);
        CurationLeaveOneOutFoldTests();
        CurationLeaveOneOutPartialOptionsTests(source, root);
        Console.WriteLine("LO1 fixture outputs: " + root);
    }

    private static void CurationLeaveOneOutFoldTests()
    {
        FamilyClusterFile Fixture(bool removedTie, bool eligibleConflict = false)
        {
            var file = LooFixture();
            var query = file.MyExtendedFastaItems[0];
            query.SequenceIdentifier = "stripped-query"; // Its entry is known only from Evidence.Accession.
            file.MyExtendedFastaItems = new() { query };
            ProteinEvidence Evidence(string accession, string family, string domain) => new()
            {
                Accession = accession, Family = family, Reviewed = true, Keywords = new() { "fixture" },
                Pfam = new() { new() { Accession = domain } },
            };
            var entries = new List<PanelEntry>
            {
                new() { Accession = "P00102", Sequence = removedTie ? query.Sequence : string.Concat(Enumerable.Repeat(LooMotifA, 7)) + LooRightTail,
                    Evidence = Evidence("P00102", "source-A", "PF-A") },
            };
            if (!removedTie) entries.Add(new() { Accession = "P00101", Sequence = query.Sequence,
                Evidence = Evidence("P00101", "source-A", "PF-A") });
            else entries.Add(new() { Accession = "P00103", Sequence = query.Sequence,
                Evidence = Evidence(eligibleConflict ? "P00103" : "P00101", "source-B", "PF-B") });
            file.EvidenceSource = new() { ReferencePanel = new() { Entries = entries } };
            return file;
        }
        var lower = CurationLeaveOneOut.Run(Fixture(false), Array.Empty<QuantRow>(), new());
        Check("LO1 stripped P1 query excludes external P1 and evaluates passing lower P2", lower.Rows.Single() is
            { Outcome: PanelLeaveOneOutOutcome.Right, NeighbourAccession: "P00102", IdentityPercent: > 83 and < 100 });
        var tied = Fixture(true);
        var full = NearestReviewed.Search(NearestReviewed.Targets(tied), PanelEvidenceClassifier.References(tied, tied.EvidenceRecipe!.Options), 83, 75);
        Check("LO1 removed-tie fixture has eligible P2 tied with an alias of held-out P1", full.Neighbours.Single().Accession == "P00102"
            && full.Neighbours.Single().TiedReferences!.Any(t => t.Accession == "P00103"));
        var removed = CurationLeaveOneOut.Run(tied, Array.Empty<QuantRow>(), new());
        Check("LO1 removes a held-out alias from the best-hit tie before prediction", removed.Rows.Single() is
            { Outcome: PanelLeaveOneOutOutcome.Right, NeighbourAccession: "P00102", IdentityPercent: 100 });
        var conflict = CurationLeaveOneOut.Run(Fixture(true, eligibleConflict: true), Array.Empty<QuantRow>(), new());
        Check("LO1 retains equally close conflicting eligible references after fold exclusion", conflict.Rows.Single().Outcome == PanelLeaveOneOutOutcome.Abstained
            && conflict.Rows.Single().Reason.Contains("Equally close", StringComparison.Ordinal));
    }

    private static void CurationLeaveOneOutPartialOptionsTests(string source, string root)
    {
        foreach (string missing in new[] { "AnnotatedIdentityPercent", "UnannotatedIdentityPercent", "MinQueryAlignedPercent", "MarkerVoteFraction", "ScopeTerms", "Options" })
        {
            string path = Path.Combine(root, "missing-" + missing + ".fqproj"), output = Path.Combine(root, "missing-" + missing + "-out");
            File.Copy(source, path);
            using (var zip = ZipFile.Open(path, ZipArchiveMode.Update))
            {
                var entry = zip.GetEntry(ProjectStore.CurationFormat2EntryName)!;
                JsonNode json;
                using (var reader = new StreamReader(entry.Open())) json = JsonNode.Parse(reader.ReadToEnd())!;
                var recipe = json[0]!["Curation"]!["EvidenceRecipe"]!.AsObject();
                if (missing == "Options") recipe.Remove(missing);
                else recipe["Options"]!.AsObject().Remove(missing);
                entry.Delete();
                using var writer = new StreamWriter(zip.CreateEntry(ProjectStore.CurationFormat2EntryName).Open(), new UTF8Encoding(false));
                writer.Write(json.ToJsonString());
            }
            string before = TestFileHash.Upper(path);
            bool refused = false;
            try { RunCurationLeaveOneOut(new[] { "--curation-leave-one-out", path, output }); }
            catch (Exception ex) when (ex is InvalidOperationException or ArgumentException) { refused = ex.Message.Contains(missing, StringComparison.Ordinal)
                && ex.Message.Contains("not recorded", StringComparison.Ordinal); }
            Check("LO1 refuses stored recipe with missing " + missing + " explicitly", refused
                && !File.Exists(Path.Combine(output, "summary.json")) && TestFileHash.Upper(path) == before);
        }
    }

    private static void CurationLeaveOneOutEdgeTests(FamilyClusterFile file, List<QuantRow> quant, QuantManifest manifest)
    {
        string before = file.ToJsonText();
        var high = FamilyClusterFile.FromJsonText(before);
        high.EvidenceRecipe!.Options = new() { ScopeTerms = new[] { "fixture" }, AnnotatedIdentityPercent = 97,
            UnannotatedIdentityPercent = 97, MinQueryAlignedPercent = 75 };
        var stricter = CurationLeaveOneOut.Run(high, Array.Empty<QuantRow>(), new());
        Check("LO1 recorded identity gate changes the calls", stricter.Counts.Right == 6 && stricter.Counts.Wrong == 0
            && stricter.Counts.Abstained == 5 && stricter.Counts.NoNeighbour == 5);
        var isoforms = FamilyClusterFile.FromJsonText(before);
        var isoform = FamilyClusterFile.FromJsonText(before).MyExtendedFastaItems[0];
        isoform.SequenceIdentifier = "sp|P00101-2|FIXTURE"; isoform.Evidence!.Accession = "P00101-2";
        isoforms.MyExtendedFastaItems.Add(isoform);
        var allProteins = CurationLeaveOneOut.Run(isoforms, Array.Empty<QuantRow>(), new());
        Check("LO1 tests every isoform sequence while excluding its own entry", allProteins.Rows.Count == 13
            && allProteins.Rows.Where(r => r.Accession.StartsWith("P00101", StringComparison.Ordinal)).All(r => r.NeighbourAccession == "P00102")
            && allProteins.Counts.Right == 9);
        var outside = FamilyClusterFile.FromJsonText(before);
        outside.FamilyPanel!.Families.Add(new() { Key = "E", UniProtFamilies = new() { "named-source" } });
        outside.MyExtendedFastaItems.Add(new() { SequenceIdentifier = "sp|P00999|OUTSIDE", Sequence = LooMotifA,
            Evidence = new() { Accession = "P00999", Reviewed = true, Family = "named-source" } });
        var outsideResult = CurationLeaveOneOut.Run(outside, Array.Empty<QuantRow>(), new());
        Check("LO1 does not silently omit reviewed known classes outside the scope words",
            outsideResult.Rows.Count == 13 && outsideResult.Rows.Single(r => r.Accession == "P00999").TrueClass == "E");
        var missing = CurationLeaveOneOut.Run(file, quant, new());
        Check("LO1 unrecorded quantitation mapping is counts only with a reason", !missing.SignalAvailable
            && missing.Counts.WeightedWrongFraction == null && missing.SignalStatus.Contains("not recorded", StringComparison.Ordinal));
        var zero = CurationLeaveOneOut.Run(file, quant.Select(q => new QuantRow { Side = q.Side, Sequence = q.Sequence,
            Run = q.Run, Charge = q.Charge, Scan = q.Scan, PrecursorMz = q.PrecursorMz, EnvelopeSum = 0, IsotopeAreas = new[] { 0.0 } }).ToArray(), manifest);
        Check("LO1 zero attributable signal never creates a zero accuracy fraction", zero.SignalAvailable
            && zero.Counts.WeightedRightFraction == null && zero.Counts.WeightedWrongFraction == null && zero.Counts.ScorableSignal == 0);
        var noRecipe = FamilyClusterFile.FromJsonText(before);
        noRecipe.EvidenceRecipe = null;
        bool refused = false;
        try { CurationLeaveOneOut.Run(noRecipe, Array.Empty<QuantRow>(), new()); }
        catch (InvalidOperationException ex) { refused = ex.Message.Contains("recorded", StringComparison.Ordinal); }
        Check("LO1 refuses missing grouping options instead of substituting defaults", refused);
        Check("LO1 leaves the in-memory curation unchanged", before == file.ToJsonText());
    }

    private const string LooMotifA = "ACDEFGHIKLMNPQRSTVWY", LooMotifB = "WTRHCMYFAKQDVNEPSGIL";
    private const string LooMotifC = "HPYDEWQTRNVKCMGAFSIL", LooMotifD = "NRQYHFPWCMVEKTADSGIL";
    private const string LooRightTail = "NQVTKCEHMWRDFYGASPIL", LooWrongTail = "HMTQVNCRYWEKDPFSGAIL";
    private const string LooAbstainTail = "YFNCQWEMTDHRKVGASPIL", LooSharedTail = "DMHQVCTNYWKREFGASPIL";

    private static FamilyClusterFile LooFixture()
    {
        var panel = new FamilyPanel { Families = new()
        {
            new() { Key = "A", DisplayName = "Same name", Pfam = new() { new() { Accession = "PF-A" } } },
            new() { Key = "B", DisplayName = "Same name", Pfam = new() { new() { Accession = "PF-B" } } },
            new() { Key = "C", Pfam = new() { new() { Accession = "PF-SHARED" } } },
            new() { Key = "D", Pfam = new() { new() { Accession = "PF-SHARED" } } },
        } };
        var options = new EvidenceClassificationOptions { ScopeTerms = new[] { "fixture" }, AnnotatedIdentityPercent = 83,
            UnannotatedIdentityPercent = 91, MinQueryAlignedPercent = 75 };
        var file = new FamilyClusterFile { FamilyPanel = panel, EvidenceRecipe = new() { Options = options } };
        void Protein(int n, string family, string motif, string tail, string? domain)
        {
            string accession = "P00" + n.ToString("000", CultureInfo.InvariantCulture);
            file.MyExtendedFastaItems.Add(new()
            {
                SequenceIdentifier = "sp|" + accession + "|FIXTURE", Sequence = string.Concat(Enumerable.Repeat(motif, 7)) + tail,
                UserID = family is "A" ? 1 : family is "B" ? 2 : family is "C" ? 3 : 4,
                Evidence = new() { Accession = accession, Reviewed = true, Family = "source-" + family,
                    Keywords = new() { "fixture" }, Pfam = domain == null ? new() : new() { new() { Accession = domain } } },
            });
        }
        Protein(101, "A", LooMotifA, LooMotifA, "PF-A");
        Protein(102, "A", LooMotifA, LooRightTail, "PF-A");
        Protein(103, "B", LooMotifB, LooMotifB, "PF-B");
        Protein(104, "B", LooMotifB, LooMotifB, "PF-B");
        Protein(105, "C", LooMotifC, LooMotifC, "PF-SHARED");
        Protein(106, "C", LooMotifC, LooMotifC, "PF-SHARED");
        Protein(107, "D", LooMotifD, LooMotifD, "PF-SHARED");
        Protein(108, "D", LooMotifD, LooMotifD, "PF-SHARED");
        Protein(109, "A", LooMotifB, LooWrongTail, null);
        Protein(110, "C", LooMotifD, LooSharedTail, "PF-SHARED");
        Protein(111, "A", "YYYYYWWWWWCCCCCHHHHH", LooAbstainTail, null);
        Protein(112, "unknown", "PPPPPGGGGGAAAAATTTTT", "SSSSSNNNNNQQQQQEEEEE", null);
        var links = PanelEvidenceClassifier.BuildLinks(panel, PanelEvidenceClassifier.References(file, options), options);
        file.FamilyPanel = PanelEvidenceClassifier.ConfirmLinks(panel, links, links.Where(l => l.SourceFamily is "source-C" or "source-D")
            .Select(l => new PanelFamilyLinkSelection { LinkKey = l.Key, PanelFamilyKey = l.SourceFamily[^1..] }).ToArray());
        return file;
    }
}
