using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.Json;
using FamilyQuant.Homology;

namespace FamilyQuant.Tests;

internal static partial class Program
{
    [TestCommandTable]
    private static IEnumerable<TestCommand> ShortWindowEvidenceCommands() =>
    [new("--rebuild-short-window-source", 100, TestCommandPhase.Normalized,
        args => args.Length > 0 && args[0] == "--rebuild-short-window-source", (args, _) =>
        {
            if (args.Length != 3) throw new ArgumentException("Use --rebuild-short-window-source <retained-input.json> <fresh-outdir>.");
            if (Directory.Exists(args[2])) throw new IOException("Choose a fresh replay folder.");
            var input = JsonSerializer.Deserialize<ShortWindowCalibrationInput>(File.ReadAllText(args[1]), ShortWindowCalibration.JsonOptions)!;
            ShortWindowCalibrationSource.RebuildKnownAnswers(input); Directory.CreateDirectory(args[2]);
            File.WriteAllText(Path.Combine(args[2], "input.json"), JsonSerializer.Serialize(input, ShortWindowCalibration.JsonOptions));
            Console.WriteLine("Replayed retained source without fetching: " + input.Proteins.Count + " targets, " + input.FamilySizes.Count + " family labels, " + input.Peptides.Count + " source pairs");
            return 0;
        }),
    new("--short-window-share-change", 100, TestCommandPhase.Normalized,
        args => args.Length > 0 && args[0] == "--short-window-share-change", (args, _) =>
        {
            if (args.Length != 3) throw new ArgumentException("Use --short-window-share-change <computed.fqproj> <fresh-outdir>.");
            ShortWindowShareChange(args[1], args[2], HomologyShortWindowEvidenceDefaults.Create()
                ?? throw new InvalidOperationException("No D154 minimum has been frozen."));
            return 0;
        }),
    new("--prepare-short-window-calibration", 100, TestCommandPhase.Normalized,
        args => args.Length > 0 && args[0] == "--prepare-short-window-calibration", (args, _) =>
        {
            if (args.Length != 3) throw new ArgumentException("Use --prepare-short-window-calibration <approved-request.json> <fresh-outdir>.");
            if (Directory.Exists(args[2])) throw new IOException("Choose a fresh public source output folder.");
            var request = JsonSerializer.Deserialize<ShortWindowCalibrationRequest>(File.ReadAllText(args[1]), ShortWindowCalibration.JsonOptions)
                ?? throw new InvalidDataException("The approved source request is empty.");
            var input = ShortWindowCalibrationSource.LoadApprovedAsync(request).GetAwaiter().GetResult();
            Directory.CreateDirectory(args[2]);
            File.WriteAllText(Path.Combine(args[2], "input.json"), JsonSerializer.Serialize(input, ShortWindowCalibration.JsonOptions));
            File.WriteAllText(Path.Combine(args[2], "request.json"), JsonSerializer.Serialize(request, ShortWindowCalibration.JsonOptions));
            Console.WriteLine("Reviewed source: " + input.Proteins.Count + " targets, " + input.Peptides.Count + " known-answer source pairs; release " + input.Release);
            return 0;
        }),
    new("--calibrate-short-window-evidence", 100, TestCommandPhase.Normalized,
        args => args.Length > 0 && args[0] == "--calibrate-short-window-evidence", (args, _) =>
        {
            if (args.Length is not (3 or 4 or 6) || args.Length > 3 && args[3] != "--sensitivity"
                || args.Length == 6 && args[4] != "--reference-record")
                throw new ArgumentException("Use --calibrate-short-window-evidence <known-answers.json[.gz]> <fresh-outdir> [--sensitivity [--reference-record provenance.json]].");
            return ShortWindowCalibrationCommand(args[1], args[2], args.Length > 3, args.Length == 6 ? args[5] : null);
        }),
    new("--test-short-window-evidence", 100, TestCommandPhase.Normalized,
        args => args is ["--test-short-window-evidence"], (_, _) =>
        {
            ShortWindowEvidenceTests();
            Console.WriteLine($"===== {passed} passed, {failed} failed, {skipped} skipped =====");
            return failed == 0 ? 0 : 1;
        })];

    private static void ShortWindowEvidenceTests()
    {
        Check("LX1-B offers one optional short-window evidence rule", typeof(HomologyOptions).GetProperty("ShortWindowEvidence") != null);
        const string query = "YHGSDWMKFT", weak = "FHGSDWMKYT", strong = "YHGSDWMKYT";
        var identity = SwRule(HomologyShortWindowEvidenceForm.ShortWindowIdentity, .9);
        HomologyResult Search(string q, IEnumerable<(string, string)> entries, HomologyShortWindowEvidenceOptions? rule) =>
            HomologySearch.Search(new[] { q }, HomologyDatabase.Build(entries), new HomologyOptions { ShortWindowEvidence = rule }).Single();
        var windows = new[] { ("weak", weak), ("strong", strong) };
        Check("LX1-B a short weak window is rejected and a strong window kept at the identity floor",
            Search(query, windows, identity).Hits.Select(h => h.ProteinId).SequenceEqual(new[] { "strong" })
            && Search(query, windows, null).Hits.Count == 2);
        var longHit = Search("A" + query, new[] { ("long", "A" + weak) }, SwRule(HomologyShortWindowEvidenceForm.ShortWindowIdentity, 1));
        Check("LX1-B the identity form leaves windows above ten residues alone", longHit.Hits.Count == 1);
        var pam = SwRule(HomologyShortWindowEvidenceForm.Pam30MsPerResidue, 100);
        Check("LX1-B PAM30MS per residue rejects a weak window but exact and I/L containment remain",
            Search(query, windows, pam).Hits.Count == 0 && Search(query, new[] { ("exact", query) }, pam).Hits.Count == 1
            && Search("ILGSDWMKFT", new[] { ("folded", "LLGSDWMKFT") }, pam).Hits.Count == 1);
        double boundary = Search(query, new[] { ("strong", strong) }, null).Hits.Single().Score / 10d;
        Check("LX1-B the PAM form uses score divided by the full aligned length at its boundary",
            Search(query, new[] { ("strong", strong) }, SwRule(HomologyShortWindowEvidenceForm.Pam30MsPerResidue, boundary)).Hits.Count == 1
            && Search(query, new[] { ("strong", strong) }, SwRule(HomologyShortWindowEvidenceForm.Pam30MsPerResidue, boundary + .000001)).Hits.Count == 0);
        var competing = new[] { ("target", "YHGSDDMKFT"), (SequenceLabels.DecoyPrefix + "weak", weak) };
        var competition = Search(query, competing, identity);
        Check("LX1-B rejection occurs before target-decoy competition and accepts an eligible target",
            Search(query, competing, null).Hits.All(h => h.IsDecoy) && competition.Hits.Count == 1
            && !competition.Hits[0].IsDecoy && !competition.TargetsSuppressedByDecoyCompetition);
        Check("LX1-B empty accepted target and decoy sets are a valid unattributed result",
            Search(query, new[] { ("target", weak), (SequenceLabels.DecoyPrefix + "weak", weak) }, pam).Hits.Count == 0);
        var equivalent = HomologySearch.Search(new[] { query }, HomologyDatabase.Build(new[]
            { ("literal", query), (SequenceLabels.DecoyPrefix + "equivalent", "YHGSDWMQFT") }),
            new HomologyOptions { KQEquivalent = true, BestScoreOnly = true, ShortWindowEvidence = pam }).Single();
        Check("LX1-B a K/Q-equivalent gate hit cannot bypass acceptance or suppress literal containment",
            equivalent.Hits.Count == 1 && equivalent.Hits[0].ProteinId == "literal");
        Check("LX1-B invalid thresholds cannot become a configured rule and new Compute uses the frozen evidence",
            Throws<ArgumentOutOfRangeException>(() => SwRule(HomologyShortWindowEvidenceForm.ShortWindowIdentity, 1.01).Validate())
            && Throws<ArgumentOutOfRangeException>(() => SwRule(HomologyShortWindowEvidenceForm.Pam30MsPerResidue,
                double.NaN).Validate())
            && HomologyDefaults.ForNewCompute().ShortWindowEvidence?.Minimum == .89
            && HomologyDefaults.ForNewCompute().ShortWindowEvidence?.Calibration?.HomologyNeededPeptideCount == 70951);

        string root = Path.Combine(Path.GetTempPath(), "FamilyQuant.Tests", "short-window-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        var file = new FamilyClusterFile { MyExtendedFastaItems = new() { new() { SequenceIdentifier = "weak", Sequence = weak, UserID = 1 } } };
        var rows = new[] { DeNovo.NativeQuantFractions.SideIdentified, DeNovo.NativeQuantFractions.SideDeNovo }.Select((side, i) => new QuantRow
            { Side = side, Run = "synthetic", Scan = i + 1, Sequence = query, Charge = 2, EnvelopeSum = 100, IsotopeAreas = new[] { 100d } }).ToList();
        var old = FamilyEnvelopeQuant.AttributeHits(FamilyEnvelopeQuant.SearchCuration(rows, file), file);
        var options = new HomologyOptions { MinimumHomologyLength = 7, ShortWindowEvidence = identity };
        var current = FamilyEnvelopeQuant.AttributeHits(FamilyEnvelopeQuant.SearchCuration(rows, file, options), file);
        Check("LX1-B the acceptance rule covers identified rescue and de novo credit through HR1's seam",
            rows.All(r => old.Resolve(r.Side, query).Count == 1 && current.Resolve(r.Side, query).Count == 0));
        string cache = Path.Combine(root, "cache");
        var offOptions = new HomologyOptions { MinimumHomologyLength = 7 };
        CurationHomologyCache.GetOrSearch(rows, file, cache, offOptions);
        bool? firstRule = null, repeatRule = null, otherForm = null, otherMinimum = null, oldAgain = null;
        CurationHomologyCache.GetOrSearch(rows, file, cache, options, progress: hit => firstRule = hit);
        CurationHomologyCache.GetOrSearch(rows, file, cache, options, progress: hit => repeatRule = hit);
        CurationHomologyCache.GetOrSearch(rows, file, cache, new HomologyOptions { MinimumHomologyLength = 7,
            ShortWindowEvidence = SwRule(HomologyShortWindowEvidenceForm.Pam30MsPerResidue, .9) }, progress: hit => otherForm = hit);
        CurationHomologyCache.GetOrSearch(rows, file, cache, new HomologyOptions { MinimumHomologyLength = 7,
            ShortWindowEvidence = SwRule(HomologyShortWindowEvidenceForm.ShortWindowIdentity, 1) }, progress: hit => otherMinimum = hit);
        CurationHomologyCache.GetOrSearch(rows, file, cache, offOptions, progress: hit => oldAgain = hit);
        Check("LX1-B the hits cache separates both forms, minima and OFF while reusing the identical rule",
            firstRule == false && repeatRule == true && otherForm == false && otherMinimum == false && oldAgain == true && Directory.GetFiles(cache, "*.fqhits").Length == 4);
        var clone = options.Clone(); clone.ShortWindowEvidence!.Minimum = .99;
        Check("LX1-B options snapshot the rule rather than sharing a mutable policy", options.ShortWindowEvidence!.Minimum == .9);
        var calibration = new ShortWindowEvidenceCalibrationRecord { Form = identity.Form, Minimum = identity.Minimum,
            Source = "Synthetic known answers", Release = "synthetic", Query = "supplied public query", FamilySizes = new() { ["alpha"] = 1 },
            Curve = new() { new(identity.Form, identity.Minimum, 2, 1, 0, 0, 1) } };
        identity.Calibration = calibration;
        var provenance = FamilyEnvelopeQuant.ProvenanceForScience(file, .8, null, 7, identity)!;
        calibration.FamilySizes["alpha"] = 2;
        var legacy = FamilyEnvelopeQuant.ProvenanceFor(file, .8)!;
        string stored = Path.Combine(root, "recorded.fqproj"), legacyPath = Path.Combine(root, "legacy.fqproj");
        ProjectStore.WriteFqproj(stored, file, rows, new QuantManifest { FamilyMapping = provenance });
        ProjectStore.WriteFqproj(legacyPath, file, rows, new QuantManifest { FamilyMapping = legacy });
        var reopened = ProjectStore.ReadFqproj(stored).manifest.FamilyMapping;
        var reopenedLegacy = ProjectStore.ReadFqproj(legacyPath).manifest.FamilyMapping;
        Check("LX1-B reopen restores the recorded rule and method while legacy has no invented policy",
            HomologyDefaults.ForStoredMapping(reopened).ShortWindowEvidence?.Minimum == .9
            && reopened!.Method.Contains("D154", StringComparison.Ordinal)
            && reopened.ShortWindowEvidence!.Calibration?.FamilySizes["alpha"] == 1
            && reopened.ShortWindowEvidence.Calibration.Curve.Count == 1
            && HomologyDefaults.ForStoredMapping(reopenedLegacy).ShortWindowEvidence == null
            && !JsonSerializer.Serialize(reopenedLegacy).Contains("ShortWindowEvidence", StringComparison.Ordinal));
        var inconsistent = identity.Clone(); inconsistent.Minimum = .8;
        Check("LX1-B calibration evidence is copied and cannot claim a different numeric policy",
            Throws<ArgumentException>(() => inconsistent.Validate()) && provenance.ShortWindowEvidence!.Calibration!.FamilySizes["alpha"] == 1);
        string comparison = Path.Combine(root, "share-change");
        ShortWindowShareChange(legacyPath, comparison, identity);
        using (var summary = JsonDocument.Parse(File.ReadAllText(Path.Combine(comparison, "summary.json"))))
            Check("LX1-B full-database share comparison reads only the project and uses the same measured base",
                summary.RootElement.GetProperty("InputUnchanged").GetBoolean()
                && summary.RootElement.GetProperty("LargestMeanChange").GetProperty("Delta").GetDouble() == -100);
        string stale = Path.Combine(root, "stale-audit.fqproj"); File.Copy(legacyPath, stale);
        using (var zip = System.IO.Compression.ZipFile.Open(stale, System.IO.Compression.ZipArchiveMode.Update))
        {
            var entry = zip.GetEntry(ProjectStore.ManifestEntryName)!;
            System.Text.Json.Nodes.JsonObject manifestRoot;
            using (var reader = new StreamReader(entry.Open())) manifestRoot = System.Text.Json.Nodes.JsonNode.Parse(reader.ReadToEnd())!.AsObject();
            manifestRoot["IdentificationConcordance"] = JsonSerializer.SerializeToNode(new DeNovo.IdentificationConcordanceSummary { SharedDatabaseSearchScanKeys = 1 });
            entry.Delete(); using var writer = new StreamWriter(zip.CreateEntry(ProjectStore.ManifestEntryName).Open()); writer.Write(manifestRoot.ToJsonString());
        }
        string staleHash = TestFileHash.Upper(stale);
        bool refused = Throws<InvalidDataException>(() => ProjectStore.ReadFqproj(stale));
        string staleOutput = Path.Combine(root, "stale-comparison"); ShortWindowShareChange(stale, staleOutput, identity);
        using (var summary = JsonDocument.Parse(File.ReadAllText(Path.Combine(staleOutput, "summary.json"))))
            Check("LX1-B unrelated stale audit stays refused by the product reader and is omitted only from a payload-identical analysis copy",
                refused && staleHash == TestFileHash.Upper(stale) && summary.RootElement.GetProperty("OmittedUnrelatedAudit").GetString()!.Contains("payload hashes match", StringComparison.Ordinal));

        var input = SwInput();
        var result = ShortWindowCalibration.Run(input);
        var off = result.Curve.Single(p => p.Population == "all" && p.Rule == null);
        var ninety = result.Curve.Single(p => p.Population == "all" && p.Rule?.Form == HomologyShortWindowEvidenceForm.ShortWindowIdentity && p.Rule.Minimum == .9);
        Check("LX1-B known-answer genus withholding has the expected wrong-family leak and recovery",
            result.Folds.Count == 1 && result.Folds[0].WithheldTargets == 1 && off.Peptides == 2
            && off.OtherFamily == 1 && off.SameFamily == 1 && ninety.OtherFamily == 0 && ninety.SameFamily == 1 && ninety.Unattributed == 1);
        var caseAlias = SwInput(); caseAlias.Proteins.Single(p => p.Id == "same").Family = "ALPHA";
        Check("LX1-B family annotation case follows the existing case-insensitive reference-panel identity",
            ShortWindowCalibration.Run(caseAlias).Curve.Single(p => p.Population == "all" && p.Rule == null).SameFamily == 1);
        var unplaced = SwInput();
        unplaced.Proteins.Add(new() { Id = "unplaced", Family = "beta", TaxonId = 0, Sequence = "FWYHCDFMNE" });
        unplaced.Proteins[0].Sequence += "X";
        Check("LX1-B unknown-genus and ambiguous-residue targets stay searched rather than being dropped",
            ShortWindowCalibration.Run(unplaced).Curve.Single(p => p.Population == "all" && p.Rule == null).OtherFamily == 1);
        Check("LX1-B calibration closes both curves and selects recovery at one-percent accepted homology error",
            result.Curve.All(p => p.Peptides == p.SameFamily + p.OtherFamily + p.Shared + p.Unattributed)
            && result.Selected?.AcceptedWrongFraction == 0 && result.Selected.Population == "homology_needed" && result.Selected.RecoveryFraction == .5);
        var weighted = SwInput(); weighted.Proteins.Single(p => p.Id == "wrong").TaxonId = 1001;
        weighted.Proteins.Add(new() { Id = "copy-one", Family = "alpha", TaxonId = 2001, Sequence = "WWYHCDFMGE" });
        weighted.Proteins.Add(new() { Id = "copy-two", Family = "alpha", TaxonId = 2002, Sequence = "WWYHCDFMGE" });
        weighted.Peptides.Add(new() { SourceProtein = "copy-one", Sequence = "WWYHCDFMGE" });
        weighted.Peptides.Add(new() { SourceProtein = "copy-two", Sequence = "WWYHCDFMGE" });
        weighted.Lineages.Lineages.Add(new() { TaxonId = 2001, Path = SwPath(2001, 2000) });
        weighted.Lineages.Lineages.Add(new() { TaxonId = 2002, Path = SwPath(2002, 2000) });
        var weightedResult = ShortWindowCalibration.Run(weighted);
        var weightedAll = weightedResult.Curve.Single(p => p.Population == "all" && p.Rule == null);
        var weightedHomology = weightedResult.Curve.Single(p => p.Population == "homology_needed" && p.Rule == null);
        Check("LX1-B M16 averages source genera once per peptide and reports both population counts",
            weightedAll.Peptides == 2 && weightedAll.GenusPairs == 3 && weightedAll.SameFamily == 1.5m && weightedAll.Shared == .5m
            && weightedHomology.Peptides == 1 && weightedHomology.GenusPairs == 1 && weightedHomology.SameFamily == 1
            && weightedResult.Selected?.Population == "homology_needed");
        weighted.Proteins.RemoveAll(p => p.Id == "copy-two"); weighted.Peptides.RemoveAll(p => p.SourceProtein == "copy-two");
        var withoutDuplicate = ShortWindowCalibration.Run(weighted);
        Check("LX1-B another same-family source entry in the same genus adds no calibration weight",
            weightedResult.Curve.Select(p => (p.Population, p.Peptides, p.GenusPairs, p.SameFamily, p.OtherFamily, p.Shared, p.Unattributed))
                .SequenceEqual(withoutDuplicate.Curve.Select(p => (p.Population, p.Peptides, p.GenusPairs, p.SameFamily, p.OtherFamily, p.Shared, p.Unattributed))));
        string inputPath = Path.Combine(root, "input.json"), output = Path.Combine(root, "curve");
        File.WriteAllText(inputPath, JsonSerializer.Serialize(input, ShortWindowCalibration.JsonOptions));
        Check("LX1-B the calibration command writes the full curve, selection, folds and reproducible input",
            ShortWindowCalibrationCommand(inputPath, output) == 0 && File.ReadAllLines(Path.Combine(output, "curve.csv")).Length == result.Curve.Count + 1
            && File.Exists(Path.Combine(output, "selection.json")) && File.Exists(Path.Combine(output, "folds.json"))
            && File.Exists(Path.Combine(output, "input.json")) && result.InputSha256.Length == 64);
        var badSource = SwInput(); badSource.Peptides[0].Sequence = "AAAAAAAAAA";
        Check("LX1-B known answers refuse a peptide absent from its recorded source",
            Throws<ArgumentException>(() => ShortWindowCalibration.Run(badSource)));
        var missing = SwInput(); missing.Lineages.Lineages.Clear();
        Check("LX1-B calibration refuses missing chosen-rank taxonomy rather than inventing a withholding",
            Throws<ArgumentException>(() => ShortWindowCalibration.Run(missing)));
        var irreducible = SwInput(); irreducible.Proteins.Single(p => p.Id == "wrong").Sequence = irreducible.Peptides[0].Sequence;
        var exactContext = ShortWindowCalibration.Run(irreducible);
        Check("LX1-B exact survivors stay in the context curve and cannot dilute the selection denominator",
            exactContext.Curve.Single(p => p.Population == "all" && p.Rule == null).OtherFamily == 1
            && exactContext.Selected?.Population == "homology_needed" && exactContext.Selected.Peptides == 1);
        var none = SwInput(); none.Proteins.RemoveAll(p => p.Id == "same");
        var noneResult = ShortWindowCalibration.Run(none);
        Check("LX1-B no accepted homology or zero true recovery cannot satisfy M17 by rejecting everything",
            noneResult.Selected == null && noneResult.Curve.Any(p => p.Population == "homology_needed" && p.AcceptedWrongFraction == null));

        var ladderFile = SwCuration(input);
        var ladderRows = input.Peptides.Select((p, i) => new QuantRow { Side = "identified", Run = "known", Scan = i + 1,
            Sequence = p.Sequence, Charge = 2, EnvelopeSum = 100, IsotopeAreas = new[] { 100d } }).ToList();
        var plan = WithholdingLadder.Plan(ladderFile, 1001, input.Lineages);
        int genus = plan.Steps.Single(s => s.Rank == "genus").Index;
        var baselineRules = WithholdingLadder.Run(ladderRows, new QuantManifest(), ladderFile, plan);
        var ladderOld = WithholdingLadder.RuleResults(baselineRules).Single(r => r.RuleKey == "HR1");
        var ladderNew = WithholdingLadder.Run(ladderRows, new QuantManifest
            { FamilyMapping = FamilyEnvelopeQuant.ProvenanceForScience(ladderFile, .8, null, 7, identity) }, ladderFile, plan);
        Check("LX1-B the ladder search after withholding uses the recorded acceptance rule",
            KoLeak(ladderOld, genus, 1, WithholdingDestination.Family(2), 0) == .5
            && KoLeak(ladderNew, genus, 1, WithholdingDestination.Family(2), 0) == 0
            && KoLeak(ladderNew, genus, 1, WithholdingDestination.Family(1), 0) == .5);
        Check("LX1-B exact full-database identified credit is unchanged by the recorded rule",
            KoLeak(ladderOld, 0, 1, WithholdingDestination.Family(1), 0) == 1
            && KoLeak(ladderNew, 0, 1, WithholdingDestination.Family(1), 0) == 1);
        ShortWindowSourceTests();
        var violations = new[] { "HomologyShortWindowEvidence.cs", "HomologyShortWindowEvidenceDefaults.cs", "HomologyShortWindowEvidenceScope.cs", "ShortWindowCalibration.cs", "ShortWindowCalibrationSource.cs", "ShortWindowCalibrationSource.Approved.cs", "ShortWindowCalibrationSource.Replay.cs" }
            .SelectMany(name => EvidenceRuleGuard.Violations(File.ReadAllText(Path.Combine(GoldenNumbers.FindRepository(), "FamilyQuant.Core", "Homology", name)), new[] { "alpha", "beta" })).ToArray();
        Check("LX1-B evidence rules contain no supplied family names, accessions or fixed biological scope", violations.Length == 0, string.Join(";", violations));
    }

    private static HomologyShortWindowEvidenceOptions SwRule(HomologyShortWindowEvidenceForm form, double minimum) => new() { Form = form, Minimum = minimum };

    private static ShortWindowCalibrationInput SwInput() => new()
    {
        Source = "Synthetic known answers", Release = "synthetic", TaxonomyRelease = "synthetic",
        PamMinimums = new() { -100, 100 }, IdentityMinimums = new() { .8, .9, 1 },
        Proteins = new()
        {
            new() { Id = "source", Family = "alpha", TaxonId = 1001, Sequence = "WWYHCDFMGEPPPPPYHGSDWMKFT" },
            new() { Id = "same", Family = "alpha", TaxonId = 3001, Sequence = "YHGSDWMKYT" },
            new() { Id = "wrong", Family = "beta", TaxonId = 3001, Sequence = "FWYHCDFMNE" },
        },
        Peptides = new() { new() { SourceProtein = "source", Sequence = "WWYHCDFMGE" }, new() { SourceProtein = "source", Sequence = "YHGSDWMKFT" } },
        Lineages = new TaxonLineageCache { Release = "synthetic", Lineages = new()
        {
            new() { TaxonId = 1001, Path = SwPath(1001, 1000) }, new() { TaxonId = 3001, Path = SwPath(3001, 3000) },
        } },
    };

    private static List<TaxonLineageNode> SwPath(int taxon, int genus) => new()
    {
        new() { TaxonId = 1, ScientificName = "root", Rank = "no rank" },
        new() { TaxonId = 900, ScientificName = "Synthetic group", Rank = "subfamily" },
        new() { TaxonId = genus, ScientificName = "Synthetic genus " + genus, Rank = "genus" },
        new() { TaxonId = taxon, ScientificName = "Synthetic species " + taxon, Rank = "species" },
    };

    private static FamilyClusterFile SwCuration(ShortWindowCalibrationInput input) => new()
    {
        MyExtendedFastaItems = input.Proteins.Select(p => new FastaItemExtended
        { SequenceIdentifier = p.Id, Sequence = p.Sequence, UserID = p.Family == "alpha" ? 1 : 2,
            Description = "OS=Synthetic species OX=" + p.TaxonId }).ToList(),
    };

    private static int ShortWindowCalibrationCommand(string inputPath, string output, bool sensitivity = false, string? referencePath = null)
    {
        if (Directory.Exists(output) || File.Exists(output)) throw new IOException("Choose a fresh calibration output folder.");
        string inputHash = FileFingerprint.Sha256(inputPath);
        using var inputFile = File.OpenRead(inputPath);
        using var inputStream = inputPath.EndsWith(".gz", StringComparison.OrdinalIgnoreCase) ? new GZipStream(inputFile, CompressionMode.Decompress) : (Stream)inputFile;
        var input = JsonSerializer.Deserialize<ShortWindowCalibrationInput>(inputStream, ShortWindowCalibration.JsonOptions)
            ?? throw new InvalidDataException("The known-answer calibration input is empty.");
        var result = sensitivity ? ShortWindowCalibration.RunSensitivity(input, Console.WriteLine) : ShortWindowCalibration.Run(input, Console.WriteLine);
        string? agreement = referencePath == null ? null : SensitivityReferenceAgreement(result, referencePath);
        if (FileFingerprint.Sha256(inputPath) != inputHash) throw new IOException("The calibration input changed during the study.");
        ShortWindowCalibration.Write(input, result, output);
        if (agreement != null) File.WriteAllText(Path.Combine(output, "reference_agreement.csv"), agreement);
        File.WriteAllText(Path.Combine(output, "study_provenance.json"), JsonSerializer.Serialize(new
        {
            Command = "--calibrate-short-window-evidence", IdentitySensitivity = sensitivity,
            Source = Path.GetFullPath(inputPath), SourceSha256 = inputHash, SourceUnchanged = true,
            ReferenceRecord = referencePath == null ? null : Path.GetFullPath(referencePath),
            ReferenceSha256 = referencePath == null ? null : FileFingerprint.Sha256(referencePath),
            FrozenMinimum = HomologyShortWindowEvidenceDefaults.Minimum,
            AppliedScope = HomologyShortWindowEvidenceDefaults.DefaultScope,
            CoreAssemblySha256 = FileFingerprint.Sha256(typeof(ShortWindowCalibration).Assembly.Location),
        }, ShortWindowCalibration.JsonOptions));
        Console.WriteLine(ShortWindowCalibration.PendingStatus);
        Console.WriteLine(result.Selected == null ? "No configured rule meets the leak criterion."
            : (sensitivity ? "Frozen selected row (unchanged): " : "Suggested from this input only: ") + result.Selected.Rule!.Method);
        return result.Selected == null ? 2 : 0;
    }

    private static void ShortWindowSourceTests()
    {
        string Protein(string id, string family, int taxon, string sequence) => PanelEntryJson(id, "Belongs to the " + family + " family.", sequence)[..^1]
            + ",\"organism\":{\"taxonId\":" + taxon + ",\"scientificName\":\"Synthetic species\"}}";
        var handler = new StreamPanelHandler { Reply = uri => uri.AbsolutePath.StartsWith("/taxonomy/", StringComparison.Ordinal)
            ? (JsonSerializer.Serialize(new { results = SwInput().Lineages.Lineages.Select(l => new
            {
                taxonId = l.TaxonId, scientificName = "Synthetic species", rank = "species", active = true,
                lineage = l.Path.Where(n => n.TaxonId != l.TaxonId).Select(n => new { taxonId = n.TaxonId, scientificName = n.ScientificName, rank = n.Rank }),
            }) }), "2026_04", 2)
            : (PanelPage(Protein("P00001", "alpha", 1001, "ACDEFGKLMNPQR"), Protein("P00002", "beta", 3001, "QRSTVWYKACDEFGHIK")), "2026_04", 2) };
        var source = ShortWindowCalibrationSource.LoadReviewedAsync(new[] { "alpha family", "beta family" }, handler).GetAwaiter().GetResult();
        Check("LX1-B public-source loader uses reviewed family annotations, stored taxonomy and recorded releases/queries on stub responses",
            source.Proteins.Count == 2 && source.Proteins.Select(p => p.Family).SequenceEqual(new[] { "alpha family", "beta family" })
            && source.Release == "2026_04" && source.TaxonomyRelease == "2026_04" && source.Lineages.Lineages.Count == 2
            && source.Queries.Any(q => q.Contains("/taxonomy/", StringComparison.Ordinal)) && source.Queries.Any(q => Uri.UnescapeDataString(q).Contains("reviewed:true", StringComparison.Ordinal)));
        Check("LX1-B loader digests only known sources into seven-to-twenty-five residue peptides",
            source.Peptides.Count > 0 && source.Peptides.All(p => p.Sequence.Length is >= 7 and <= 25
                && source.Proteins.Single(s => s.Id == p.SourceProtein).Sequence.Contains(p.Sequence, StringComparison.Ordinal)));
        var digest = ShortWindowCalibrationSource.TrypticPeptides("AAAAAAKCCCCCCRDDDDDDK");
        Check("LX1-B tryptic source peptides permit one missed cleavage but not two and respect proline",
            digest.Count == 5 && !digest.Contains("AAAAAAKCCCCCCRDDDDDDK")
            && ShortWindowCalibrationSource.TrypticPeptides("AAAAAAKPAAAAAAK").SequenceEqual(new[] { "AAAAAAKPAAAAAAK" }));
        var reply = handler.Reply;
        handler.Reply = uri => uri.AbsolutePath.StartsWith("/taxonomy/", StringComparison.Ordinal)
            && Uri.UnescapeDataString(uri.Query).Contains("tax_id:9999", StringComparison.Ordinal)
            ? (JsonSerializer.Serialize(new { results = new[] { new { taxonId = 9999, scientificName = "Excluded synthetic genus",
                rank = "genus", active = true, lineage = new[] { new { taxonId = 1, scientificName = "root", rank = "no rank" } } } } }), "2026_04", 1)
            : reply(uri);
        var approved = ShortWindowCalibrationSource.LoadApprovedAsync(new ShortWindowCalibrationRequest
        {
            Query = "reviewed:true", KeywordQuery = "reviewed:true AND route:one", TissueQuery = "reviewed:true AND route:two",
            ExcludedTaxonId = 9999, ExcludedTaxonName = "Excluded synthetic genus",
        }, handler).GetAwaiter().GetResult();
        Check("LX1-B approved-query loader verifies excluded taxonomy and exact component-route membership using stub clients",
            approved.VerifiedExcludedTaxon?.TaxonId == 9999 && approved.VerifiedExcludedTaxon.Rank == "genus"
            && approved.Proteins.Count == 2 && approved.RoutesBeforeExclusions["both"] == 2
            && approved.RoutesAfterExclusions["both"] == 2 && approved.FamilySizes.Count == 2 && approved.Query == "reviewed:true");
        Check("LX1-B approved source drops cross-family ambiguity using full protein containment",
            approved.Excluded["Cross-family exact peptide sequences"] == 0 && approved.Peptides.Count > 0);
        var aliasInput = SwInput(); aliasInput.Proteins = new()
        {
            new() { Id = "one", Family = "alpha", TaxonId = 1001, Sequence = "ACDEFGKLMNPQR" },
            new() { Id = "two", Family = "ALPHA", TaxonId = 3001, Sequence = "ACDEFGKLMNPQR" },
        };
        ShortWindowCalibrationSource.RebuildKnownAnswers(aliasInput);
        int preparedPairs = aliasInput.Peptides.Count;
        ShortWindowCalibrationSource.RebuildKnownAnswers(aliasInput);
        Check("LX1-B offline source replay preserves same-family case aliases and is idempotent",
            preparedPairs == 4 && aliasInput.Peptides.Count == 4 && aliasInput.FamilySizes.Count == 1
            && aliasInput.FamilyLabelAliases.Count == 1 && aliasInput.Excluded["Cross-family exact peptide sequences"] == 0);
    }
}
