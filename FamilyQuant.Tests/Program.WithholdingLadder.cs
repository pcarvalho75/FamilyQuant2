using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using FamilyQuant.DeNovo;

namespace FamilyQuant.Tests;

internal static partial class Program
{
    /// <summary>Set by the synthetic check so the command fetches lineages from a fixture instead of UniProt.</summary>
    private static HttpMessageHandler? withholdingLadderHandler;

    [TestCommandTable]
    private static IEnumerable<TestCommand> WithholdingLadderCommands() =>
    [
        new("--withholding-ladder", 100, TestCommandPhase.Raw,
            args => args.Length > 0 && args[0] == "--withholding-ladder", (args, _) => RunWithholdingLadder(args)),
        new("--test-withholding-ladder", 100, TestCommandPhase.Normalized, args => args is ["--test-withholding-ladder"], (_, workDir) =>
        {
            WithholdingLadderTests(Path.Combine(workDir, "withholding-ladder"));
            Console.WriteLine($"===== {passed} passed, {failed} failed, {skipped} skipped =====");
            return failed == 0 ? 0 : 1;
        }),
    ];

    /// <summary>--withholding-ladder project.fqproj taxon-id new-output-directory [--no-fetch]. Works on a copy of the
    /// project in the output directory; the lineages UniProt returns, and family colours assigned for the figures,
    /// are stored in that copy.</summary>
    private static int RunWithholdingLadder(string[] args)
    {
        bool noFetch = args.Contains("--no-fetch", StringComparer.Ordinal);
        Homology.HomologyShortWindowEvidenceScope? evidenceScope = null;
        Homology.SharedDomainAttributionScope? domainScope = null;
        var positionals = new List<string>();
        for (int i = 1; i < args.Length; i++)
        {
            if (args[i] == "--no-fetch") continue;
            if (args[i] == "--shared-domain-attribution-scope")
            {
                if (domainScope != null || ++i >= args.Length) throw new ArgumentException("Supply one SharedDomainAttributionScope value.");
                domainScope = Homology.SharedDomainAttributionScopes.Parse(args[i]);
                continue;
            }
            if (args[i] == "--short-window-evidence-scope")
            {
                if (evidenceScope != null || ++i >= args.Length) throw new ArgumentException("Supply one ShortWindowEvidenceScope value.");
                evidenceScope = Homology.HomologyShortWindowEvidenceScopes.Parse(args[i]);
            }
            else positionals.Add(args[i]);
        }
        string[] positional = positionals.ToArray();
        if (positional.Length != 3 || !int.TryParse(positional[1], NumberStyles.None, CultureInfo.InvariantCulture, out int taxon) || taxon <= 0)
            throw new ArgumentException("--withholding-ladder <project.fqproj> <taxon-id> <new-output-directory> [--no-fetch] [--short-window-evidence-scope AllRoutes|IdentifiedOnly] [--shared-domain-attribution-scope Off|AllRoutes|IdentifiedOnly]");
        string project = Path.GetFullPath(positional[0]);
        string output = Path.GetFullPath(positional[2]);
        if (Directory.Exists(output) || File.Exists(output)) throw new IOException("Use a new output directory.");
        string original = TestFileHash.Upper(project);
        Directory.CreateDirectory(output);
        string copy = Path.Combine(output, Path.GetFileNameWithoutExtension(project) + "-withholding-copy" + ProjectStore.Extension);
        File.Copy(project, copy);
        var (curation, rows, manifest) = ProjectStore.ReadFqproj(copy);

        IReadOnlyList<int> needed = WithholdingLadder.RequiredTaxa(curation, taxon);
        TaxonLineageCache? lineages = manifest.TaxonLineages is { } stored && stored.Covers(needed) ? stored : null;
        string lineageOrigin = lineages != null ? "read from the project" : string.Empty;
        string? unavailable = null;
        if (lineages == null && noFetch) unavailable = "fetching was not requested (--no-fetch)";
        else if (lineages == null)
        {
            try
            {
                lineages = WithholdingLadder.FetchLineagesAsync(needed, withholdingLadderHandler).GetAwaiter().GetResult();
                manifest.TaxonLineages = lineages;
                lineageOrigin = "fetched and stored in the project copy";
            }
            catch (Exception ex) when (ex is HttpRequestException or InvalidDataException or IOException or TaskCanceledException or JsonException)
            {
                unavailable = ex.Message;
                lineages = null;
            }
        }

        // The report's family names and colour keys when its composition basis is available; else the family names
        // and User ID keys.
        IReadOnlyDictionary<int, string>? labels = null;
        Func<int, string> colourKey = FamilyColours.UserKey;
        string basisNote = "report composition basis";
        try
        {
            var basis = FamilyQuant.Report.ReportCompositionBasis.Select(curation, manifest);
            labels = basis.Labels;
            colourKey = id => basis.Map?.UserFamilies.GetValueOrDefault(id)?.PanelFamilyKey is string key ? FamilyColours.PanelKey(key) : FamilyColours.UserKey(id);
        }
        catch (Exception ex) when (ex is InvalidOperationException or InvalidDataException or ArgumentException)
        {
            basisNote = "family names and User ID colours (" + ex.Message + ")";
        }

        WithholdingLadderPlan plan = WithholdingLadder.Plan(curation, taxon, lineages, unavailable);
        WithholdingLadderResult result = WithholdingLadder.Run(rows, manifest, curation, plan, log: Console.WriteLine, labels: labels,
            shortWindowEvidenceScope: evidenceScope, sharedDomainAttributionSelection: domainScope);

        // Colours are assigned once from the full-database headline and kept in the project; a family the headline does
        // not rank takes the next colours in this ladder's full-database order.
        bool coloured = false;
        try { coloured = FamilyColours.AssignFromHeadline(curation, manifest); }
        catch (Exception ex) when (ex is InvalidOperationException or InvalidDataException or ArgumentException) { basisNote += "; headline colours unavailable: " + ex.Message; }
        curation.FamilyColours ??= new FamilyColours();
        double total = result.Families.Sum(f => f.FullSignal);
        coloured |= curation.FamilyColours.Ensure(result.Families.Select(f => new FamilyColourRank(colourKey(f.FamilyUserId), total > 0 ? f.FullSignal / total : null))
            .Where(r => !curation.FamilyColours.ByFamily.ContainsKey(r.Key)).GroupBy(r => r.Key, StringComparer.Ordinal).Select(g => g.First()));
        if (coloured || lineageOrigin.StartsWith("fetched", StringComparison.Ordinal)) ProjectStore.WriteFqproj(copy, curation, rows, manifest);
        StoredAgreement storedShares = StoredRunSharesAgreement(result, manifest, curation);
        StoredAgreement storedWithout = result.WithoutMinimumLength is WithholdingLadderResult before
            ? StoredRunSharesAgreement(before, manifest, curation) : storedShares;
        WithholdingLadder.WithholdingRuleShare? largestRuleChange = WithholdingLadder.RuleFullDatabase(result).FirstOrDefault();
        var files = new List<string>();
        var exportTables = WithholdingLadder.Tables(result);
        foreach (WithholdingLadder.ExportTable table in exportTables)
        {
            File.WriteAllText(Path.Combine(output, table.FileName), table.Csv(), new UTF8Encoding(false));
            files.Add(table.FileName);
        }
        File.WriteAllText(Path.Combine(output, "ladder_summary.csv"), FamilyQuant.Report.LadderSummary.Csv(
            FamilyQuant.Report.LadderSummary.FromTables(exportTables, result.RuleKey)), new UTF8Encoding(false));
        files.Add("ladder_summary.csv");
        File.WriteAllBytes(Path.Combine(output, "withholding_ladder.xlsx"), WithholdingLadder.Workbook(result));
        files.Add("withholding_ladder.xlsx");
        // Figures at 175 and 85 mm, each with its caption beside it; graphics and a compact key only.
        WithholdingFigureUnits units = WithholdingLadder.FigureUnits(result, curation, manifest);
        File.WriteAllText(Path.Combine(output, "other_recovery_summary.csv"), WithholdingLadder.OtherRecoverySummaryCsv(result, units), new UTF8Encoding(false));
        files.Add("other_recovery_summary.csv");
        var figures = new List<FamilyQuant.Report.PublicationFigureFiles>();
        foreach (var (size, millimetres) in new[] { (FamilyQuant.Report.PublicationSize.DoubleColumn, "175mm"), (FamilyQuant.Report.PublicationSize.SingleColumn, "85mm") })
            figures.Add(FamilyQuant.Report.PublicationFigureWriter.Write(FamilyQuant.Report.WithholdingLadderFigures.Recovery(result, units, size),
                Path.Combine(output, "recovery_by_step_" + millimetres)));
        File.WriteAllText(Path.Combine(output, "recovery_by_step.caption.txt"), WithholdingLadder.RecoveryCaption(result, units), new UTF8Encoding(false));
        files.Add("recovery_by_step.caption.txt");
        if (plan.Steps.Count > 1)
        {
            var abbreviations = new Dictionary<int, string>();
            string Abbreviation(int family) => abbreviations.TryGetValue(family, out string? known) ? known
                : abbreviations[family] = WithholdingLadder.FamilyFigureName(curation, manifest, family);
            foreach (var (size, millimetres) in new[] { (FamilyQuant.Report.PublicationSize.DoubleColumn, "175mm"), (FamilyQuant.Report.PublicationSize.SingleColumn, "85mm") })
                figures.Add(FamilyQuant.Report.PublicationFigureWriter.Write(FamilyQuant.Report.WithholdingLadderFigures.LeakSteps(result, units, size, Abbreviation),
                    Path.Combine(output, "leak_by_step_" + millimetres)));
            File.WriteAllText(Path.Combine(output, "leak_by_step.caption.txt"), WithholdingLadder.LeakCaption(result, units,
                step => FamilyQuant.Report.WithholdingLadderFigures.LeakColumns(result, units, step), Abbreviation), new UTF8Encoding(false));
            files.Add("leak_by_step.caption.txt");
        }
        var beforeRules = WithholdingLadder.RuleResults(result).FirstOrDefault(r => r.RuleKey == "old")
            ?? WithholdingLadder.RuleResults(result).FirstOrDefault(r => r.RuleKey == "HR1");
        var compareStep = result.Plan.Steps.FirstOrDefault(s => s.Rank == "genus") ?? result.Plan.Steps.FirstOrDefault(s => s.Index > 0);
        if (beforeRules != null && compareStep != null)
        {
            var compareUnits = units;
            if (compareUnits.Units.Count > 0)
            {
                foreach (var (size, millimetres) in new[] { (FamilyQuant.Report.PublicationSize.DoubleColumn, ""), (FamilyQuant.Report.PublicationSize.SingleColumn, "_85mm") })
                    figures.Add(FamilyQuant.Report.PublicationFigureWriter.Write(FamilyQuant.Report.WithholdingLadderFigures.RuleComparison(
                        beforeRules, result, compareUnits, compareStep.Index, size), Path.Combine(output, "leak_rules_before_after" + millimetres)));
                File.WriteAllText(Path.Combine(output, "leak_rules_before_after.caption.txt"), WithholdingLadder.RuleComparisonCaption(beforeRules, result, compareStep.Index), new UTF8Encoding(false));
                files.Add("leak_rules_before_after.caption.txt");
            }
        }
        files.AddRange(figures.SelectMany(f => new[] { f.Svg, f.Png, f.Pdf }).Select(path => Path.GetFileName(path)));
        File.WriteAllText(Path.Combine(output, "summary.json"), JsonSerializer.Serialize(new
        {
            SourceProject = project, SourceSha256 = original, ProjectCopy = copy, SampleTaxon = taxon, plan.SampleName,
            Lineages = lineages == null ? "unavailable: " + unavailable : lineageOrigin, plan.LineageSource, plan.UniProtRelease,
            plan.UsedFallback, plan.Notes, Labels = basisNote, ColoursStoredInCopy = coloured, FigureFamilies = units.Basis,
            FigureUnits = units.Units.Select(u => u.Abbreviation + " (" + u.Members.Count.ToString(CultureInfo.InvariantCulture) + ")").ToArray(), FigureNotes = units.Skipped, NotRanked = units.NotRanked, OtherFamilies = units.Others.Count, result.Method, result.IdentityThreshold,
            Runs = result.Runs.Count, Families = result.Families.Count,
            result.RuleKey, SelectedShortWindowEvidenceScope = result.AppliedOptions?.ShortWindowEvidence?.Scope.ToString(),
            SelectedSharedDomainAttributionScope = Homology.SharedDomainAttributionScopes.Recorded(result.AppliedOptions)?.ToString(),
            Steps = plan.Steps, result.Counts, FullStepAgainstStoredRunShares = storedShares,
            result.MinimumHomologyLength, result.MinimumHomologyLengthSource, FullStepWithoutMinimumAgainstStoredRunShares = storedWithout,
            RuleSets = WithholdingLadder.RuleResults(result).Select(r => new { r.RuleKey, r.AppliedOptions, r.DomainCoverage }),
            FullDatabaseLargestRuleChange = largestRuleChange == null ? null : new { largestRuleChange.Run, largestRuleChange.Part,
                Family = largestRuleChange.Family is int lf ? result.Labels.GetValueOrDefault(lf, string.Empty) : string.Empty, largestRuleChange.Without,
                largestRuleChange.With, largestRuleChange.ChangePoints }, Files = files,
        }, new JsonSerializerOptions { WriteIndented = true }), new UTF8Encoding(false));
        if (TestFileHash.Upper(project) != original) throw new InvalidOperationException("The source project changed during the ladder.");

        Console.WriteLine("Lineages: " + (lineages == null ? "unavailable (" + unavailable + "); fallback used" : lineageOrigin + ", UniProt release " + plan.UniProtRelease));
        foreach (string note in plan.Notes) Console.WriteLine("Note: " + note);
        Console.WriteLine("Full-database step against the stored per-run family shares: " + storedShares.Note
            + (result.WithoutMinimumLength != null ? "; without the minimum homology length: " + storedWithout.Note : string.Empty));
        Console.WriteLine("Minimum homology length (D150): " + (result.MinimumHomologyLength?.ToString(CultureInfo.InvariantCulture) ?? "none")
            + " residues, " + result.MinimumHomologyLengthSource);
        if (largestRuleChange != null)
            Console.WriteLine("Full database, largest change of a per-run share between the rules: " + largestRuleChange.ChangePoints.ToString("0.0000", CultureInfo.InvariantCulture)
                + " percentage points (" + largestRuleChange.Part + ", " + largestRuleChange.Run + ")");
        foreach (WithholdingStep step in plan.Steps)
        {
            var recoveries = result.Families.Select(f => result.Recovery(step.Index, f.FamilyUserId)?.Fraction.Mean).Where(v => v.HasValue).Select(v => v!.Value).ToList();
            Console.WriteLine("Step " + step.Index.ToString(CultureInfo.InvariantCulture) + " " + step.Label + " " + step.TaxonName + " (" + step.Basis + "): withheld "
                + step.WithheldTargets.ToString(CultureInfo.InvariantCulture) + " targets, " + step.RemainingTargets.ToString(CultureInfo.InvariantCulture)
                + " remain; families with recovery >= 90%: " + recoveries.Count(v => v >= .9).ToString(CultureInfo.InvariantCulture)
                + " of " + recoveries.Count.ToString(CultureInfo.InvariantCulture));
        }
        Console.WriteLine("Output: " + output);
        return 0;
    }

    /// <summary>The full-database step's per-run family-unique signal beside the project's stored per-run family shares,
    /// when they are stored on the family-unique policy for the current grouping.</summary>
    private sealed record StoredAgreement(int Compared, int Equal, double MaximumRelativeDifference, string Note);

    private static StoredAgreement StoredRunSharesAgreement(WithholdingLadderResult result, QuantManifest manifest, FamilyClusterFile curation)
    {
        FamilyRunSharesResult? shares = manifest.FamilyRunShares;
        if (shares == null) return new(0, 0, 0, "not stored");
        if (shares.Policy != SharedPeptidePolicy.FamilyUnique) return new(0, 0, 0, "stored on another shared-peptide policy");
        if (!string.Equals(shares.MembershipSha256, FamilyStudyMembership.Fingerprint(curation), StringComparison.OrdinalIgnoreCase))
            return new(0, 0, 0, "stored for another grouping");
        var ours = result.Leak.Where(c => c.Step == 0).GroupBy(c => c.Run.ToUpperInvariant() + "|" + c.FromFamily.ToString(CultureInfo.InvariantCulture))
            .ToDictionary(g => g.Key, g => g.First().BaseSignal, StringComparer.Ordinal);
        var contaminants = result.ContaminantFamilies.ToHashSet();
        int compared = 0, equal = 0;
        double worst = 0;
        foreach (FamilyRunShareSummary family in shares.Families.Where(f => !contaminants.Contains(f.FamilyUserId)))
            foreach (FamilyRunShare run in family.Runs)
            {
                double mine = ours.GetValueOrDefault(DeNovoReconciler.NormalizeRunName(run.Run).ToUpperInvariant() + "|" + family.FamilyUserId.ToString(CultureInfo.InvariantCulture));
                if (mine == 0 && run.Signal == 0) continue;
                compared++;
                if (mine == run.Signal) equal++;
                worst = Math.Max(worst, Math.Abs(mine - run.Signal) / Math.Max(Math.Abs(mine), Math.Abs(run.Signal)));
            }
        return new(compared, equal, worst, equal.ToString(CultureInfo.InvariantCulture) + " of " + compared.ToString(CultureInfo.InvariantCulture)
            + " family-run signals equal; largest relative difference " + worst.ToString("R", CultureInfo.InvariantCulture));
    }

    // ---- Synthetic fixture with known answers -------------------------------------------------------------

    private const int KoSample = 1001, KoNothing = 5001;

    /// <summary>Taxonomy entries the fake UniProt answers with: id, name, rank, ancestors from the root.</summary>
    private static readonly (int Id, string Name, string Rank, int[] Ancestors)[] KoTaxa =
    {
        (1001, "Genusa speciesa", "species", new[] { 1, 999, 1000 }),
        (1002, "Genusa speciesb", "species", new[] { 1, 999, 1000 }),
        (2001, "Genusb speciesd", "species", new[] { 1, 999, 2000 }),
        (3001, "Outsidea speciesc", "species", new[] { 1, 3999, 3000 }),
        (9606, "Homo sapiens", "species", new[] { 1, 207598, 9605 }),
        (5001, "Nullus speciesn", "species", new[] { 1, 5999, 5000 }),
    };

    private static readonly Dictionary<int, (string Name, string Rank)> KoNodes = new()
    {
        [1] = ("root", "no rank"), [999] = ("Fakeinae", "subfamily"), [1000] = ("Genusa", "genus"), [2000] = ("Genusb", "genus"),
        [3999] = ("Otherinae", "subfamily"), [3000] = ("Outsidea", "genus"), [207598] = ("Homininae", "subfamily"),
        [9605] = ("Homo", "genus"), [5999] = ("Nullinae", "subfamily"), [5000] = ("Nullus", "genus"),
    };

    private sealed class KoTaxonomyHandler : HttpMessageHandler
    {
        public int Requests;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref Requests);
            string query = Uri.UnescapeDataString(request.RequestUri!.Query);
            var asked = Regex.Matches(query, @"tax_id:(\d+)").Select(m => int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture)).ToHashSet();
            object Node(int id) => new { taxonId = id, scientificName = KoNodes[id].Name, rank = KoNodes[id].Rank };
            var results = KoTaxa.Where(t => asked.Contains(t.Id)).Select(t => new
            {
                taxonId = t.Id, scientificName = t.Name, rank = t.Rank, active = true,
                lineage = t.Ancestors.Select(Node).ToArray(),
            }).ToArray();
            var response = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(JsonSerializer.Serialize(new { results }), Encoding.UTF8, "application/json"),
            };
            response.Headers.Add("x-uniprot-release", "2026_04");
            return Task.FromResult(response);
        }
    }

    // Ten-residue peptides without I or L; a primed copy differs at one position (90% identity).
    private const string KoP1 = "WVDNMRTHEC", KoP1h = "WVDNMKTHEC", KoQ1 = "YFKGHWQDSE", KoQ1h = "YFKGHWQDTE";
    private const string KoP2 = "CHMWEYRQNT", KoP2h = "CHMWEYKQNT", KoP3 = "DFGTWSKEYH";
    private const string KoP4 = "HQCYNWMTGF";
    private const string KoP5 = "EKTFMYGWRD", KoP5h = "EKTFMYGWKD", KoP6 = "NRDWCTHFQY", KoP8 = "TYWHGKFMNE";
    private const string KoP7 = "GMEFRCWTDK", KoP9 = "KCTGYEFWHN", KoU1 = "WWYYCCMMHH";
    // Twelve residues: one homolog at 11 of 12 (92%), another at 10 of 12 (83%), both past the 80% gate.
    private const string KoP10 = "RCYDTHWGENMK", KoP10a = "RCYDTHWGQNMK", KoP10b = "RCYDTHWGQNMR";
    // An identified peptide no protein contains: one residue away from A1's window (9 of 10) and two from A2's (8 of 10),
    // so the full-database identified rule reaches A1 alone, by its best homologous window rather than by containment.
    private const string KoP12 = "YHGSDWMKFT", KoP12h = "YHGSDWMKYT", KoP12Variant = "YHGSDWMRFT";

    private static FastaItemExtended KoProtein(string id, string description, int family, params string[] peptides) => new()
    {
        SequenceIdentifier = id,
        Description = description,
        Sequence = "MA" + string.Concat(peptides.Select(p => p + "PPPPP")),
        UserID = family,
    };

    private static FamilyClusterFile KoCuration()
    {
        string Os(int taxon) => "OS=" + KoTaxa.Single(t => t.Id == taxon).Name + " OX=" + taxon.ToString(CultureInfo.InvariantCulture);
        var targets = new List<FastaItemExtended>
        {
            KoProtein("sp|KA0001|A1", "Recovered toxin " + Os(1001), 1, KoP1, KoQ1, KoP12),
            KoProtein("sp|KA0002|A2", "Recovered toxin " + Os(3001), 1, KoP1h, KoQ1h, KoP12h),
            KoProtein("sp|KB0001|B1", "Leaking toxin " + Os(1001), 2, KoP2),
            KoProtein("sp|KC0001|C1", "Receiving toxin " + Os(3001), 3, KoP2h, KoP3),
            KoProtein("sp|KJ0001|J1", "Receiving toxin " + Os(1001) + " " + Os(3001), 3, "GGGGGGGGGG"),
            KoProtein("sp|KD0001|D1", "Lonely toxin " + Os(1001), 4, KoP4),
            KoProtein("sp|KE0001|E1", "Sharing toxin " + Os(1001), 5, KoP5),
            KoProtein("sp|KE0002|E2", "Sharing toxin " + Os(3001), 5, KoP5h, KoP6),
            KoProtein("sp|KF0001|F1", "Neighbour toxin " + Os(2001), 6, KoP5h, KoP8),
            KoProtein("sp|KG0001|G1", "Genus toxin " + Os(1002), 8, KoP9),
            KoProtein("sp|KM0001|M1", "Tiered toxin " + Os(1001), 9, KoP10),
            KoProtein("sp|KN0001|N1", "Close toxin " + Os(3001), 10, KoP10a),
            KoProtein("sp|KO0001|O1", "Distant toxin " + Os(3001), 11, KoP10b),
            KoProtein("sp|KH0001|H1", "Unplaced toxin OS=Genusa speciesz OX=4242", 4, "SSSSSSSSSS"),
            KoProtein(SequenceLabels.ContaminantPrefix + "KRT1", "Keratin " + Os(9606), 7, KoP7),
        };
        var items = targets.Concat(targets.Select(t => new FastaItemExtended
        {
            SequenceIdentifier = SequenceLabels.DecoyPrefix + t.SequenceIdentifier,
            Description = t.Description,
            Sequence = new string(t.Sequence.Reverse().ToArray()),
            UserID = t.UserID,
        })).ToList();
        return new FamilyClusterFile { MyExtendedFastaItems = items };
    }

    private static List<QuantRow> KoRows()
    {
        var rows = new List<QuantRow>();
        int scan = 0;
        void Add(string side, string sequence, double run1, double run2)
        {
            foreach (var (run, signal) in new[] { ("ko_run_01.raw", run1), ("ko_run_02.raw", run2) })
                rows.Add(new QuantRow
                {
                    Side = side, Run = run, Scan = ++scan, Charge = 2, PrecursorMz = 600 + scan, Sequence = sequence,
                    IsotopeAreas = new[] { signal * .5, signal * .3, signal * .2 }, EnvelopeSum = signal,
                });
        }
        string id = NativeQuantFractions.SideIdentified, dn = NativeQuantFractions.SideDeNovo;
        Add(id, KoP1, 100, 120); Add(dn, KoQ1, 40, 60);
        Add(id, KoP2, 50, 70); Add(id, KoP3, 30, 30);
        Add(id, KoP4, 40, 20);
        Add(id, KoP5, 60, 80); Add(id, KoP6, 25, 35); Add(id, KoP8, 15, 5);
        Add(id, KoP7, 10, 10); Add(id, KoP9, 20, 22); Add(id, KoU1, 5, 7);
        Add(id, KoP10, 12, 18); Add(id, KoP12Variant, 10, 20);
        return rows;
    }

    /// <summary>CIE L* of an sRGB colour under D65, the lightness ChartPalette's CIE76 distance uses.</summary>
    private static double LadderLightness(string hex)
    {
        double Linear(int at)
        {
            double v = byte.Parse(hex.Substring(at, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture) / 255d;
            return v <= .04045 ? v / 12.92 : Math.Pow((v + .055) / 1.055, 2.4);
        }
        double y = .2126729 * Linear(1) + .7151522 * Linear(3) + .0721750 * Linear(5);
        return 116 * (y > 216.0 / 24389 ? Math.Cbrt(y) : 841.0 / 108 * y + 4.0 / 29) - 16;
    }

    /// <summary>M10: panel C's route encodings. Decision (desk M10, from the manuscript session, option b): for route
    /// encodings the redundant cue is the hatch, not the family dE floor, so routes are not held to the family floor; the
    /// floor stays in force for family colours. Numbers keep 4.5:1 on every fill (ink on homology), the homology hatch is
    /// drawn in the bar and in the key, and homology, de novo and the white "not recovered" box stay apart in lightness.</summary>
    private static void LadderRouteColourTests(string routeSvg)
    {
        IReadOnlyList<string> routes = FamilyQuant.Report.WithholdingLadderFigures.RouteColours;
        IReadOnlyList<string> names = FamilyQuant.Report.WithholdingLadderFigures.RouteLabels;
        System.Windows.Media.SolidColorBrush Brush(string hex) => new(System.Windows.Media.Color.FromRgb(
            byte.Parse(hex.Substring(1, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture),
            byte.Parse(hex.Substring(3, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture),
            byte.Parse(hex.Substring(5, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture)));
        string Number(string fill) => FamilyQuant.Report.WithholdingLadderFigures.RouteNumberColour(fill);
        double[] contrast = routes.Select(r => ChartPalette.ContrastRatio(Brush(Number(r)), Brush(r == LadderRouteColours.Homology ? "#FFFFFF" : r))).ToArray();
        string F(double v, string format = "F1") => v.ToString(format, CultureInfo.InvariantCulture);
        Check("KO1 panel C numbers keep at least 4.5:1 on every route fill, ink on the homology gold",
            contrast.All(c => c >= 4.5) && Number(LadderRouteColours.Homology) == FamilyColours.PublicationInk && Number(LadderRouteColours.Exact) == "#FFFFFF",
            string.Join("; ", routes.Select((r, i) => names[i] + " " + r + " numbers " + Number(r) + " " + F(contrast[i], "F2") + ":1")));
        int hatches = System.Text.RegularExpressions.Regex.Matches(routeSvg, "<line [^>]*stroke=\"" + LadderRouteColours.HomologyHatch + "\" stroke-width=\"0.4\"").Count;
        Check("KO1 the homology route carries a fine low-contrast diagonal hatch, in the bars and in the key",
            hatches >= 3 && ChartPalette.ContrastRatio(Brush(LadderRouteColours.HomologyHatch), Brush(LadderRouteColours.Homology)) < 2,
            hatches + " hatch lines; hatch to fill " + F(ChartPalette.ContrastRatio(Brush(LadderRouteColours.HomologyHatch), Brush(LadderRouteColours.Homology)), "F2") + ":1");
        const string White = "#FFFFFF";
        var pairs = new[] { ("homology", LadderRouteColours.Homology, "de novo", LadderRouteColours.DeNovo), ("de novo", LadderRouteColours.DeNovo, "not recovered", White),
            ("homology", LadderRouteColours.Homology, "not recovered", White), ("target kept", LadderRouteColours.Exact, "homology", LadderRouteColours.Homology) };
        var measured = pairs.Select(p => (Text: p.Item1 + " vs " + p.Item3, DeltaE: ChartPalette.PerceptualDistance(Brush(p.Item2), Brush(p.Item4)),
            DeltaL: Math.Abs(LadderLightness(p.Item2) - LadderLightness(p.Item4)))).ToArray();
        Check("KO1 homology, de novo and the white box stay apart in normal vision: CIE76 at least 30 and L* at least 20 apart",
            measured.All(m => m.DeltaE >= 30 && m.DeltaL >= 20),
            string.Join("; ", measured.Select(m => m.Text + " CIE76 " + F(m.DeltaE) + ", dL* " + F(m.DeltaL))));
        Console.WriteLine("KO1 route colours " + string.Join(", ", routes.Select((r, i) => names[i] + " " + r + " (L* " + F(LadderLightness(r)) + ", numbers "
            + Number(r) + " " + F(contrast[i], "F2") + ":1)")) + "; hatch " + LadderRouteColours.HomologyHatch + " (L* " + F(LadderLightness(LadderRouteColours.HomologyHatch)) + ")");
        Console.WriteLine("KO1 route separation: " + string.Join("; ", measured.Select(m => m.Text + " CIE76 " + F(m.DeltaE) + ", dL* " + F(m.DeltaL))));
    }

    private static string SvgTexts(string svg) =>
        string.Join("|", System.Text.RegularExpressions.Regex.Matches(svg, ">([^<]+)</text>").Select(m => m.Groups[1].Value));

    private static double KoLeak(WithholdingLadderResult result, int step, int from, string to, int run) =>
        result.Leak.Where(c => c.Step == step && c.FromFamily == from && c.To == to && c.Run == result.Runs[run]).Sum(c => c.Fraction);

    private static bool KoNear(double a, double b) => Math.Abs(a - b) <= 1e-12;

    private static void WithholdingLadderTests(string folder)
    {
        Section("KO1 withholding ladder (in-place knockout), synthetic known answers");
        if (Directory.Exists(folder)) Directory.Delete(folder, true);
        Directory.CreateDirectory(folder);
        FamilyClusterFile curation = KoCuration();
        List<QuantRow> rows = KoRows();
        var manifest = new QuantManifest();

        // Lineages from the fixture service: one taxon (4242) is not returned and is listed, not guessed.
        var handler = new KoTaxonomyHandler();
        IReadOnlyList<int> needed = WithholdingLadder.RequiredTaxa(curation, KoSample);
        TaxonLineageCache lineages = WithholdingLadder.FetchLineagesAsync(needed, handler).GetAwaiter().GetResult();
        Check("KO1 lineages record the UniProt release and list the taxon UniProt did not return",
            lineages.Release == "2026_04" && lineages.NotReturned.SequenceEqual(new[] { 4242 })
            && lineages.Find(1001)!.Path.Select(n => n.TaxonId).SequenceEqual(new[] { 1, 999, 1000, 1001 }) && handler.Requests == 1,
            string.Join(";", lineages.NotReturned));

        WithholdingLadderPlan plan = WithholdingLadder.Plan(curation, KoSample, lineages);
        Check("KO1 steps are the full database and the sample's species, genus and subfamily",
            plan.Steps.Select(s => s.Label + ":" + s.TaxonId).SequenceEqual(new[] { "Full database:", "Species:1001", "Genus:1000", "Subfamily:999" })
            && !plan.UsedFallback && plan.SampleName == "Genusa speciesa");
        string Withheld(int step) => string.Join(" ", plan.Steps[step].WithheldIdentifiers.Where(i => !SequenceLabels.IsDecoy(i)).OrderBy(i => i, StringComparer.Ordinal));
        Check("KO1 species withholds the sample's own proteins and their decoys; a joined entry also from another taxon stays",
            Withheld(1) == "sp|KA0001|A1 sp|KB0001|B1 sp|KD0001|D1 sp|KE0001|E1 sp|KM0001|M1" && plan.Steps[1].WithheldDecoys == 5
            && !plan.Steps[1].WithheldIdentifiers.Contains("sp|KJ0001|J1"), Withheld(1));
        Check("KO1 genus adds the other species of the genus, and the unreturned taxon by the first word of OS=",
            Withheld(2) == "sp|KA0001|A1 sp|KB0001|B1 sp|KD0001|D1 sp|KE0001|E1 sp|KG0001|G1 sp|KH0001|H1 sp|KM0001|M1"
            && plan.Steps[2].FallbackDecidedTargets == 1, Withheld(2));
        Check("KO1 subfamily adds the sister genus; the unreturned taxon cannot be placed there and stays, counted",
            Withheld(3) == "sp|KA0001|A1 sp|KB0001|B1 sp|KD0001|D1 sp|KE0001|E1 sp|KF0001|F1 sp|KG0001|G1 sp|KM0001|M1"
            && plan.Steps[3].UndeterminedTargets == 1, Withheld(3));

        // These original KO1 numeric known answers describe the HR1 control. The native
        // command below separately exercises every current rule and both applied scopes.
        WithholdingLadderResult result = WithholdingLadder.RuleResults(WithholdingLadder.Run(rows, manifest, curation, plan))
            .Single(r => r.RuleKey == "HR1");
        Check("KO1 the leak matrix rows are full-database non-contaminant families, largest first",
            result.Families.Select(f => f.FamilyUserId).SequenceEqual(new[] { 1, 5, 2, 3, 4, 8, 9, 6 }) && result.ContaminantFamilies.SequenceEqual(new[] { 7 }),
            string.Join(",", result.Families.Select(f => f.FamilyUserId)));
        FamilyPeptideAttribution production = FamilyEnvelopeQuant.AttributePeptides(FamilyEnvelopeQuant.PreparePeptides(rows),
            FamilyEnvelopeQuant.BuildAttributionFromCuration(rows, curation));
        StoredAgreement agreement = StoredRunSharesAgreement(result,
            new QuantManifest { FamilyRunShares = FamilyCompositionStudy.BuildRunShares(production) }, curation);
        Check("KO1 the full-database step equals the production per-run family table, signal for signal",
            agreement.Compared == 16 && agreement.Equal == agreement.Compared, agreement.Note);
        Check("KO1 full database: the leak matrix is the identity",
            result.Leak.Where(c => c.Step == 0).All(c => c.ToFamily == c.FromFamily && c.Signal == c.BaseSignal));
        bool sums = result.Leak.GroupBy(c => (c.Step, c.Run, c.FromFamily)).All(g => KoNear(g.Sum(c => c.Fraction), 1)
            && KoNear(g.Sum(c => c.IdentifiedContained + c.IdentifiedNotContained + c.IdentifiedHomology + c.DeNovo), g.First().BaseSignal))
            && result.LeakSummary.GroupBy(s => (s.Step, s.FromFamily)).All(g => KoNear(g.Sum(s => s.Fraction.Mean!.Value), 1));
        Check("KO1 every row of L adds up to 100% of the family's full-database signal, by run and as means", sums);

        string Family(int id) => WithholdingDestination.Family(id);
        Check("KO1 recovered: a withheld protein's peptides come back through a homolog in the same family",
            KoNear(KoLeak(result, 1, 1, Family(1), 0), 1) && KoNear(KoLeak(result, 1, 1, Family(1), 1), 1)
            && result.Leak.Single(c => c.Step == 1 && c.FromFamily == 1 && c.Run == result.Runs[0]).IdentifiedHomology == 110
            && result.Leak.Single(c => c.Step == 1 && c.FromFamily == 1 && c.Run == result.Runs[0]).DeNovo == 40);
        Check("KO1 leak: a homolog only in another family moves the signal there",
            KoNear(KoLeak(result, 1, 2, Family(3), 0), 1) && KoNear(KoLeak(result, 1, 2, Family(2), 0), 0)
            && result.Recovery(1, 2)!.Fraction.Mean == 0);
        Check("KO1 unattributed: no homolog leaves the signal unattributed",
            KoNear(KoLeak(result, 1, 4, WithholdingDestination.Unattributed, 0), 1) && KoNear(KoLeak(result, 1, 4, WithholdingDestination.Unattributed, 1), 1));
        Check("KO1 shared: a peptide whose homologs lie in two families becomes shared",
            KoNear(KoLeak(result, 1, 5, WithholdingDestination.Shared, 0), 60.0 / 85) && KoNear(KoLeak(result, 1, 5, Family(5), 1), 35.0 / 115)
            && KoNear(result.Recovery(1, 5)!.Fraction.Mean!.Value, (25.0 / 85 + 35.0 / 115) / 2));
        Check("KO1 recovery and its sample SD over runs follow the per-run values",
            result.Recovery(1, 5)!.Fraction.RunCount == 2
            && KoNear(result.Recovery(1, 5)!.Fraction.StandardDeviation!.Value, Math.Abs(25.0 / 85 - 35.0 / 115) / Math.Sqrt(2)));
        Check("KO1 genus: a genus-only protein's peptide is lost; subfamily: the sister genus's family is lost and the shared peptide returns",
            KoNear(KoLeak(result, 2, 8, WithholdingDestination.Unattributed, 0), 1) && KoNear(KoLeak(result, 3, 6, WithholdingDestination.Unattributed, 0), 1)
            && KoNear(KoLeak(result, 3, 5, Family(5), 0), 1));
        Check("KO1 a peptide that lost its containing protein is searched with the de novo options: every remaining protein past the identity gate counts, so homologs in two families make it shared",
            KoNear(KoLeak(result, 1, 9, WithholdingDestination.Shared, 0), 1) && KoNear(KoLeak(result, 1, 9, WithholdingDestination.Shared, 1), 1));
        var tiered = new QuantManifest
        {
            FamilyMapping = new FamilyMappingProvenance
            {
                MinIdentity = Homology.HomologyOptions.DefaultMinIdentity,
                Science = new Homology.HomologyScienceOptions
                {
                    QueryRole = Homology.HomologyQueryRole.DeNovo,
                    ScoreTier = new Homology.HomologyScoreTierOptions { Enabled = true, MaximumPamScoreDrop = 0 },
                },
            },
        };
        WithholdingLadderResult tieredResult = WithholdingLadder.Run(rows, tiered, curation, plan);
        Check("KO1 the stored de novo options are used: with the recorded best-score tier only the closer homolog's family is credited",
            KoNear(KoLeak(tieredResult, 1, 9, Family(10), 0), 1) && KoNear(KoLeak(tieredResult, 1, 9, Family(10), 1), 1));
        Check("KO1 an identified peptide the database never contained exactly is routed by its full-database targets, and counted",
            result.Counts.All(c => c.IdentifiedContainedInFullDatabase == 10 && c.IdentifiedSequences == 12)
            && result.Leak.Where(c => c.Step == 1 && c.FromFamily == 1).All(c => c.IdentifiedContained + c.IdentifiedNotContained == 0),
            string.Join(",", result.Counts.Select(c => c.IdentifiedContainedInFullDatabase + "/" + c.IdentifiedSequences)));
        // KO1-fig5: the identified rule credits the variant to A1 through its best homologous window while A1 remains, so its
        // signal is on the target-kept route but not contained; the route keeps it (desk M10 rename branch) and measures it apart.
        WithholdingLeakCell FullCell(int run) => result.Leak.Single(c => c.Step == 0 && c.FromFamily == 1 && c.Run == result.Runs[run]);
        double PooledBase(int step, int run) => result.Leak.Where(c => c.Step == step && c.Run == result.Runs[run]).GroupBy(c => c.FromFamily).Sum(g => g.First().BaseSignal);
        var fullSplit = WithholdingLadder.RouteSplit(result, 0, result.Families.Select(f => f.FamilyUserId).ToHashSet());
        Check("KO1 an identified peptide no remaining protein contains stays on the target-kept route and is measured apart as not contained",
            FullCell(0).IdentifiedContained == 100 && FullCell(0).IdentifiedNotContained == 10 && FullCell(0).DeNovo == 40
            && FullCell(1).IdentifiedContained == 120 && FullCell(1).IdentifiedNotContained == 20 && FullCell(1).DeNovo == 60
            && result.Counts.Single(c => c.Step == 0).IdentifiedKeptNotContainedSequences == 1 && result.Counts.Single(c => c.Step == 1).IdentifiedKeptNotContainedSequences == 0
            && KoNear(fullSplit.KeptNotContained.Mean!.Value, (10 / PooledBase(0, 0) + 20 / PooledBase(0, 1)) / 2)
            && fullSplit.Homology.Mean == 0 && fullSplit.Kept.Mean > fullSplit.KeptNotContained.Mean
            && KoNear(fullSplit.Kept.Mean!.Value + fullSplit.DeNovo.Mean!.Value, 1),
            FullCell(0).IdentifiedContained + "/" + FullCell(0).IdentifiedNotContained + "/" + FullCell(0).DeNovo + "; "
            + string.Join(",", result.Counts.Select(c => c.IdentifiedKeptNotContainedSequences)));
        WithholdingRecallSummary? recall = result.RecallSummary.SingleOrDefault(r => r.Step == 1 && r.FamilyUserId == 1);
        Check("KO1 withheld signal and the part the homology route brings back are measured per family",
            recall != null && KoNear(recall.WithheldFraction.Mean!.Value, (110.0 / 150 + 140.0 / 200) / 2) && recall.BroughtBackFraction.Mean == 1
            && result.RecallSummary.Single(r => r.Step == 1 && r.FamilyUserId == 2).BroughtBackFraction.Mean == 0);
        WithholdingStepCounts species = result.Counts.Single(c => c.Step == 1);
        Check("KO1 route counts: six identified sequences lose every full-database target and five of them map by homology",
            species.IdentifiedHomologySequences == 6 && species.IdentifiedHomologyMapped == 5 && species.IdentifiedKeptSequences == 6 && result.Counts.Single(c => c.Step == 0).IdentifiedHomologySequences == 0,
            species.IdentifiedHomologySequences + "/" + species.IdentifiedHomologyMapped);
        Check("KO1 composition shares, shared, unattributed and contaminants add up to the run's measured signal",
            result.Composition.GroupBy(c => (c.Step, c.Run)).All(g => KoNear(g.Sum(c => c.StepShare), 1) && KoNear(g.Sum(c => c.FullShare), 1)));
        Check("KO1 coherence: the full-database step has zero Aitchison distance; a leak moves the ratios",
            result.Coherence.Where(c => c.Step == 0).All(c => c.AitchisonDistance == 0) && result.Coherence.Where(c => c.Step == 1).All(c => c.AitchisonDistance > 0));

        // A sample whose lineage holds none of the curation's proteins: its steps withhold nothing.
        TaxonLineageCache nullLineages = WithholdingLadder.FetchLineagesAsync(WithholdingLadder.RequiredTaxa(curation, KoNothing), handler).GetAwaiter().GetResult();
        WithholdingLadderPlan nothingPlan = WithholdingLadder.Plan(curation, KoNothing, nullLineages);
        WithholdingLadderResult nothing = WithholdingLadder.Run(rows, manifest, curation, nothingPlan);
        var stepTables = WithholdingLadder.Tables(nothing);
        string CompositionColumns(int step, bool full) => string.Join("\n", stepTables.Single(t => t.FileName == "composition_by_run.csv").Rows
            .Where(r => r[0] == step.ToString(CultureInfo.InvariantCulture)).Select(r => r[2] + "," + r[3] + "," + (full ? r[7] + "," + r[9] : r[8] + "," + r[10])));
        Check("KO1 a step that withholds nothing: L is the identity and the composition equals the full one to the last digit",
            nothingPlan.Steps.Skip(1).All(s => s.WithheldTargets == 0) && nothingPlan.Steps.Count == 4
            && nothing.Leak.Where(c => c.Step > 0).All(c => c.ToFamily == c.FromFamily && c.Signal == c.BaseSignal)
            && nothing.Composition.Where(c => c.Step > 0).All(c => c.StepSignal == c.FullSignal && c.StepShare.Equals(c.FullShare))
            && Enumerable.Range(1, 3).All(s => CompositionColumns(s, false) == CompositionColumns(0, true))
            && nothing.Coherence.All(c => c.AitchisonDistance == 0));

        // Without UniProt: species by OX=, genus by the first word of OS=, said so; no subfamily step.
        WithholdingLadderPlan fallback = WithholdingLadder.Plan(curation, KoSample, null, "offline");
        Check("KO1 fallback: species by OX= and genus by OS= give the same withheld sets here, and the plan says so",
            fallback.UsedFallback && fallback.Steps.Count == 3 && fallback.Notes.Any(n => n.Contains("offline", StringComparison.Ordinal))
            && fallback.Steps[1].Basis.StartsWith("fallback", StringComparison.Ordinal)
            && fallback.Steps[1].WithheldIdentifiers.SetEquals(plan.Steps[1].WithheldIdentifiers)
            && fallback.Steps[2].WithheldIdentifiers.SetEquals(plan.Steps[2].WithheldIdentifiers),
            string.Join(" | ", fallback.Notes));

        // Exports repeat byte for byte; the workbook has one sheet per readout and step.
        var tables = WithholdingLadder.Tables(result);
        byte[] workbook = WithholdingLadder.Workbook(result);
        Check("KO1 CSV tables and the workbook repeat byte for byte",
            tables.Select(t => t.Csv()).SequenceEqual(WithholdingLadder.Tables(result).Select(t => t.Csv()))
            && workbook.AsSpan().SequenceEqual(WithholdingLadder.Workbook(result)));
        using (var zip = new ZipArchive(new MemoryStream(workbook)))
        {
            string book = new StreamReader(zip.GetEntry("xl/workbook.xml")!.Open()).ReadToEnd();
            Check("KO1 workbook sheets: steps, leak, recovery and composition per step, coherence",
                new[] { "Steps", "S0 Leak", "S1 Leak", "S3 Recovery", "S2 Composition", "Coherence" }.All(n => book.Contains("name=\"" + n + "\"", StringComparison.Ordinal)));
        }
        WithholdingBand band = WithholdingLadder.OthersBand(result, new HashSet<int> { 2, 3, 4, 8 }).Single(b => b.Step == 1);
        Check("KO1 the other families' band is the median and interquartile range of their mean recoveries",
            band.Count == 4 && band.Median == .5 && band.Lower == 0 && band.Upper == 1);
        Check("KO1 a ranked unit's recovery pools its members' signal per run before the mean",
            KoNear(WithholdingLadder.UnitRecovery(result, 1, new HashSet<int> { 1, 5 }).Mean!.Value, (175.0 / 235 + 235.0 / 315) / 2));
        var twoUnits = new WithholdingFigureUnits(new[]
        {
            new WithholdingFigureUnit(FamilyColours.UserKey(1), "AAA", "Recovered toxin", FamilyColours.Palette[0], new HashSet<int> { 1 }),
            new WithholdingFigureUnit(FamilyColours.UserKey(5), "BBB", "Sharing toxin", FamilyColours.Palette[1], new HashSet<int> { 5 }),
        }, new HashSet<int> { 2, 3, 4, 8, 9, 6 }, "test");
        int[] tiedIds = result.Families.Select(family => family.FamilyUserId).Take(6).ToArray();
        var tiedUnits = new WithholdingFigureUnits(tiedIds.Select((id, index) => new WithholdingFigureUnit(
            FamilyColours.UserKey(id), "F" + id, "Tied family " + id, FamilyColours.Palette[index], new HashSet<int> { id })).ToArray(),
            new HashSet<int>(), "test");
        foreach (var size in new[] { FamilyQuant.Report.PublicationSize.DoubleColumn, FamilyQuant.Report.PublicationSize.SingleColumn })
        {
            var tiedFigure = FamilyQuant.Report.WithholdingLadderFigures.Recovery(result, tiedUnits, size);
            string tiedSvg = tiedFigure.BuildSvg();
            var tiedGeometry = FamilyQuant.Report.PublicationFigureGeometry.Check(tiedFigure);
            Check("KO1 every rendered text element reaches 4.5:1 on its actual background " + size,
                tiedGeometry.TextContrasts.Count > 0 && tiedGeometry.TextContrasts.All(pair => pair.Ratio >= 4.5),
                PublicationContrastSummary("KO1", tiedGeometry));
            Check("KO1 six coincident families at the full-database step pass the full geometry gate " + size,
                tiedIds.Length == 6 && tiedIds.All(id => result.Recovery(0, id)?.Fraction.Mean == 1)
                && tiedIds.Select((id, index) => (id, index)).All(item => tiedSvg.Contains("stroke=\"" + FamilyColours.Palette[item.index] + "\"", StringComparison.Ordinal)
                    && tiedSvg.Contains(">F" + item.id + " ", StringComparison.Ordinal)) && tiedGeometry.IsValid,
                string.Join("\n", tiedGeometry.Lines));
            var leakGeometry = FamilyQuant.Report.PublicationFigureGeometry.Check(
                FamilyQuant.Report.WithholdingLadderFigures.LeakSteps(result, tiedUnits, size, id => "F" + id));
            Check("KO1 every leak-map text element reaches 4.5:1 on its actual background " + size,
                leakGeometry.TextContrasts.Count > 0 && leakGeometry.TextContrasts.All(pair => pair.Ratio >= 4.5),
                PublicationContrastSummary("KO1-leak", leakGeometry));
        }
        string bandSvg = FamilyQuant.Report.WithholdingLadderFigures.Recovery(result, twoUnits, FamilyQuant.Report.PublicationSize.SingleColumn).BuildSvg();
        var threeUnits = twoUnits with
        {
            Units = twoUnits.Units.Append(new WithholdingFigureUnit(FamilyColours.UserKey(2), "CCC", "Leaking toxin", FamilyColours.Palette[2], new HashSet<int> { 2 })).ToArray(),
            Others = new HashSet<int> { 3, 4, 8, 9, 6 },
        };
        string pooledSvg = FamilyQuant.Report.WithholdingLadderFigures.LeakSteps(result, threeUnits, FamilyQuant.Report.PublicationSize.SingleColumn, f => "F" + f).BuildSvg();
        Check("KO1 figures: abbreviations with last-step values at one decimal, consistent pooled labels, whole percents and \"< 1\"",
            bandSvg.Contains(">AAA 100.0%<", StringComparison.Ordinal) && bandSvg.Contains(">BBB 100.0%<", StringComparison.Ordinal)
            && bandSvg.Contains(">other families (n = 6), pooled<", StringComparison.Ordinal)
            && pooledSvg.Contains(">other families (n = 5), pooled<", StringComparison.Ordinal)
            && pooledSvg.Contains(">70<", StringComparison.Ordinal) && WithholdingLadder.CellPercent(.004) == "< 1" && WithholdingLadder.CellPercent(0) == "0",
            SvgTexts(bandSvg) + " || " + SvgTexts(pooledSvg));
        Check("KO1 panel A names the entries each step withholds with units; panel C splits the recovered signal by route",
            bandSvg.Contains(">\u22125 entries<", StringComparison.Ordinal) && bandSvg.Contains(">\u22127 entries of 15<", StringComparison.Ordinal)
            && bandSvg.Contains(">C</text>", StringComparison.Ordinal) && bandSvg.Contains(">identified, target kept<", StringComparison.Ordinal)
            && bandSvg.Contains(">homology<", StringComparison.Ordinal));
        var split = WithholdingLadder.RouteSplit(result, 1, result.Families.Select(f => f.FamilyUserId).ToHashSet());
        double SameFamily(int run) => result.Leak.Where(c => c.Step == 1 && c.Run == result.Runs[run] && c.ToFamily == c.FromFamily).Sum(c => c.Signal)
            / result.Leak.Where(c => c.Step == 1 && c.Run == result.Runs[run]).GroupBy(c => c.FromFamily).Sum(g => g.First().BaseSignal);
        Check("KO1 panel C's route split adds up to every family's signal kept in its own family, pooled per run",
            KoNear(split.Kept.Mean!.Value + split.Homology.Mean!.Value + split.DeNovo.Mean!.Value, (SameFamily(0) + SameFamily(1)) / 2)
            && split.Homology.Mean > 0);
        Check("KO1 panel B: one map per step, the leak of 1% or more lettered and its destination named, contaminants left out when empty",
            new[] { ">Species", ">Genus", ">Subfamily", ">100 a<", "CCC \u2192 F3 100%" }.All(t => pooledSvg.Contains(t, StringComparison.Ordinal))
            && !pooledSvg.Contains("...<", StringComparison.Ordinal)
            && !pooledSvg.Contains(">Contam.<", StringComparison.Ordinal)
            && FamilyQuant.Report.WithholdingLadderFigures.LeakColumns(result, threeUnits, 1).SequenceEqual(new[] { 0, 1, 2, 3 })
            && FamilyQuant.Report.WithholdingLadderFigures.LeakColumns(result, threeUnits, 3).SequenceEqual(new[] { 0, 1, 2, 3 }),
            string.Join(";", Enumerable.Range(1, 3).Select(k => string.Join(",", FamilyQuant.Report.WithholdingLadderFigures.LeakColumns(result, threeUnits, k)))));
        double pooledOther = WithholdingLadder.UnitLeak(result, 3, twoUnits.Others, pooledOthers: true)[0].Mean!.Value;
        Check("KO1 panel A: the other families' pooled recovery as a dashed line with its end label, no median line; panel C has no axis title",
            (bandSvg.Contains(">other " + Math.Round(100 * pooledOther, MidpointRounding.AwayFromZero).ToString(CultureInfo.InvariantCulture) + "%<", StringComparison.Ordinal)
                || bandSvg.Contains(">other " + (100 * pooledOther).ToString("0.0", CultureInfo.InvariantCulture) + "%<", StringComparison.Ordinal))
            && !bandSvg.Contains("Signal still credited", StringComparison.Ordinal)
            && bandSvg.Contains(">other families (n = 6), pooled<", StringComparison.Ordinal), SvgTexts(bandSvg));
        var twins = new FamilyClusterFile { MyExtendedFastaItems = new List<FastaItemExtended>
        {
            KoProtein("sp|P0DTW1|T1", "Twin toxin OS=Genusa speciesa OX=1001", 21, KoP1), KoProtein("sp|P0DTW2|T2", "Twin toxin OS=Genusa speciesa OX=1001", 22, KoP2),
        } };
        Check("KO1 a leak destination is named in full, and by its UniProt accession only when its name is shared",
            WithholdingLadder.FamilyFigureName(curation, manifest, 3) == "Receiving toxin" && WithholdingLadder.FamilyFigureName(curation, manifest, 1) == "Recovered toxin"
            && WithholdingLadder.FamilyFigureName(twins, new QuantManifest(), 22) == "Twin toxin (P0DTW2)",
            WithholdingLadder.FamilyFigureName(curation, manifest, 3) + " / " + WithholdingLadder.FamilyFigureName(twins, new QuantManifest(), 22));
        LadderRouteColourTests(bandSvg);
        LeakDetailTests();
        // KO1-fig5: a column is left out only when every cell of its map is exactly 0, the same rule for shared and contaminants.
        var oneUnit = new WithholdingFigureUnits(new[]
        {
            new WithholdingFigureUnit(FamilyColours.UserKey(1), "AAA", "Recovered toxin", FamilyColours.Palette[0], new HashSet<int> { 1 }),
        }, new HashSet<int>(), "test");
        WithholdingLadderResult Tiny(double shared, double contaminants) => new()
        {
            Runs = new List<string> { "r1" },
            Families = new List<WithholdingFamily> { new() { FamilyUserId = 1, FullSignal = 1000 } },
            Leak = new List<WithholdingLeakCell>
            {
                new() { Step = 1, Run = "r1", FromFamily = 1, To = WithholdingDestination.Family(1), ToFamily = 1, BaseSignal = 1000, IdentifiedContained = 1000 - shared - contaminants },
                new() { Step = 1, Run = "r1", FromFamily = 1, To = WithholdingDestination.Shared, BaseSignal = 1000, IdentifiedContained = shared },
                new() { Step = 1, Run = "r1", FromFamily = 1, To = WithholdingDestination.Contaminants, BaseSignal = 1000, IdentifiedContained = contaminants },
            },
        };
        string Columns(double shared, double contaminants) => string.Join(",", FamilyQuant.Report.WithholdingLadderFigures.LeakColumns(Tiny(shared, contaminants), oneUnit, 1));
        Check("KO1 panel B keeps a shared or contaminants column with any cell above 0, even below 0.5%, and leaves it out only at exactly 0",
            Columns(1, 0) == "0,1,2,3" && Columns(0, 1) == "0,1,3,4" && Columns(1e-9, 1e-9) == "0,1,2,3,4" && Columns(0, 0) == "0,1,3",
            Columns(1, 0) + " | " + Columns(0, 1) + " | " + Columns(1e-9, 1e-9) + " | " + Columns(0, 0));
        var pf3Crowded = Tiny(1, 1); pf3Crowded.Plan = plan;
        var pf3CrowdedUnits = oneUnit with { Others = Enumerable.Range(2, 100).ToHashSet() };
        var crowdedFigure = FamilyQuant.Report.WithholdingLadderFigures.LeakSteps(pf3Crowded, pf3CrowdedUnits, FamilyQuant.Report.PublicationSize.DoubleColumn, id => "F" + id);
        var crowdedXml = System.Xml.Linq.XDocument.Parse(crowdedFigure.BuildSvg());
        double HeaderY(string text) => double.Parse(crowdedXml.Descendants().First(e => e.Name.LocalName == "text" && e.Value == text).Attribute("y")!.Value, CultureInfo.InvariantCulture);
        Check("PF3-FIG4 abbreviated Unattr and Contam headers have separate vertical space", Math.Abs(HeaderY("Unattr.") - HeaderY("Contam.")) >= 7);
        var crowdedGeometry = FamilyQuant.Report.PublicationFigureGeometry.Check(crowdedFigure);
        Check("PF3-FIG4 a five-column crowded map passes measured geometry", crowdedGeometry.IsValid, string.Join("; ", crowdedGeometry.Lines));
        if (crowdedGeometry.IsValid) FamilyQuant.Report.PublicationFigureWriter.Write(crowdedFigure, Path.Combine(folder, "pf3-crowded-map_175mm"));
        string unitRecoveryCaption = WithholdingLadder.RecoveryCaption(result, twoUnits);
        string unitLeakCaption = WithholdingLadder.LeakCaption(result, threeUnits, step => FamilyQuant.Report.WithholdingLadderFigures.LeakColumns(result, threeUnits, step), f => "F" + f);
        Check("KO1 captions state the rounding, that printed values may not add up to 100, and the target-kept route with its uncontained part; no 0.5% column rule",
            unitRecoveryCaption.Contains("halves rounded away from zero", StringComparison.Ordinal) && unitRecoveryCaption.Contains("may not add up to 100", StringComparison.Ordinal)
            && unitRecoveryCaption.Contains("\r\nidentified, target kept ", StringComparison.Ordinal) && unitRecoveryCaption.Contains("\r\nidentified, target kept, not contained by a remaining protein ", StringComparison.Ordinal)
            && !unitRecoveryCaption.Contains("exact containment", StringComparison.Ordinal)
            && unitLeakCaption.Contains("may not add up to 100", StringComparison.Ordinal) && !unitLeakCaption.Contains("below 0.5% in every cell", StringComparison.Ordinal),
            unitRecoveryCaption + "\n" + unitLeakCaption);
        Check("PF2 FIG4 captions stay within 1200 characters and retain S7 references",
            unitRecoveryCaption.Length <= 1200 && unitLeakCaption.Length <= 1200
            && unitRecoveryCaption.Contains("A: recovery, the share of a family's full-database family-unique signal still credited to it", StringComparison.Ordinal)
            && !unitRecoveryCaption.Contains("  ", StringComparison.Ordinal) && !unitLeakCaption.Contains("  ", StringComparison.Ordinal)
            && unitRecoveryCaption.Contains("recovery.csv", StringComparison.Ordinal)
            && unitLeakCaption.Contains("rule_sensitivity.csv", StringComparison.Ordinal)
            && unitLeakCaption.Contains("leak_detail.csv", StringComparison.Ordinal),
            unitRecoveryCaption.Length + " / " + unitLeakCaption.Length);
        var crowdedUnits = twoUnits with { NotRanked = Enumerable.Range(0, 20).Select(i => new WithholdingNotRanked(
            "Conflicted family " + i + " " + new string('x', 180), new HashSet<int> { 1 }, "panel conflict " + new string('y', 180))).ToArray() };
        Check("PF2 captions bound crowded conflicts and leak notes while retaining detail in S7",
            WithholdingLadder.RecoveryCaption(result, crowdedUnits).Length <= 1200
            && unitLeakCaption.Contains("Further leaks", StringComparison.Ordinal),
            WithholdingLadder.RecoveryCaption(result, crowdedUnits).Length + " / " + unitLeakCaption);
        var crowdedResult = Tiny(0, 0);
        crowdedResult.Plan.Steps.Add(new WithholdingStep { Index = 0, Label = "Full database" });
        crowdedResult.Plan.Steps.Add(new WithholdingStep { Index = 1, Label = "Species" });
        for (int family = 2; family <= 10; family++)
            crowdedResult.Leak.Add(new() { Step = 1, Run = "r1", FromFamily = 1, ToFamily = family, To = WithholdingDestination.Family(family), BaseSignal = 1000, IdentifiedHomology = 100 });
        string crowdedLeakCaption = WithholdingLadder.LeakCaption(crowdedResult, oneUnit, _ => new[] { 0, 1, 2, 3 }, _ => new string('z', 200));
        Check("PF2 crowded leak captions bound destinations and names",
            crowdedLeakCaption.Length <= 1200 && crowdedLeakCaption.Contains("more destinations", StringComparison.Ordinal), crowdedLeakCaption.Length + " / " + crowdedLeakCaption);
        // KO1-fig6 (desk M11): without the uncontained variant that part is exactly 0 at every step; the row stays, with its
        // measured 0.0 at each step, and the caption says it is exactly 0.
        string containedCaption = WithholdingLadder.RecoveryCaption(WithholdingLadder.Run(rows.Where(r => r.Sequence != KoP12Variant).ToList(),
            manifest, curation, plan), twoUnits);
        string[]? zeroRow = containedCaption.Split("\r\n").Where(l => l.StartsWith("identified, target kept, not contained by a remaining protein ", StringComparison.Ordinal))
            .Select(l => l.Substring("identified, target kept, not contained by a remaining protein".Length).Split(' ', StringSplitOptions.RemoveEmptyEntries)).SingleOrDefault();
        Check("KO1 the not-contained row is printed with its value at every step even when the slice is 0, and the caption says it is exactly 0",
            zeroRow != null && zeroRow.Length == plan.Steps.Count && zeroRow.All(v => v == "0.0")
            && containedCaption.Contains("The not-contained row: target-kept signal no remaining protein contains (I = L); exactly 0 at every step here.", StringComparison.Ordinal)
            && !containedCaption.Contains("  ", StringComparison.Ordinal)
            && containedCaption.Contains("\r\nidentified, target kept ", StringComparison.Ordinal),
            containedCaption);
        var expectedBand = WithholdingLadder.OthersBand(result, twoUnits.Others);
        string[] bandRows = WithholdingLadder.OtherRecoverySummaryCsv(result, twoUnits).Split("\r\n", StringSplitOptions.RemoveEmptyEntries).Skip(1).ToArray();
        bool SameNullable(double? value, string text) => value.HasValue ? double.Parse(text, CultureInfo.InvariantCulture) == value.Value : text.Length == 0;
        Check("PF2 other recovery CSV retains exact count, median and quartiles",
            bandRows.Length == expectedBand.Count && expectedBand.All(band =>
            {
                string[] cells = bandRows[band.Step].Split(',');
                return int.Parse(cells[0], CultureInfo.InvariantCulture) == band.Step && int.Parse(cells[2], CultureInfo.InvariantCulture) == band.Count
                    && SameNullable(band.Median, cells[3]) && SameNullable(band.Lower, cells[4]) && SameNullable(band.Upper, cells[5]);
            }));
        Check("KO1 heat map rows add up to one with other families pooled",
            WithholdingLadder.LeakHeatMap(result, 2).Rows.All(r => KoNear(r.Means.Sum(m => m ?? 0), 1)));

        // The command: a copy, lineages stored in the copy, the input untouched, the figures drawn.
        string project = Path.Combine(folder, "ko-project" + ProjectStore.Extension);
        ProjectStore.WriteFqproj(project, KoCuration(), KoRows(), new QuantManifest());
        string before = TestFileHash.Upper(project);
        string output = Path.Combine(folder, "ladder");
        withholdingLadderHandler = new KoTaxonomyHandler();
        int exit;
        try { exit = RunWithholdingLadder(new[] { "--withholding-ladder", project, "1001", output }); }
        finally { withholdingLadderHandler = null; }
        string copy = Path.Combine(output, "ko-project-withholding-copy" + ProjectStore.Extension);
        TaxonLineageCache? cached = ProjectStore.ReadFqproj(copy).manifest.TaxonLineages;
        FamilyClusterFile copied = ProjectStore.ReadFqproj(copy).fcf;
        Check("KO1 command: the project copy stores the lineages with the UniProt release; the input is unchanged and holds none",
            exit == 0 && cached?.Release == "2026_04" && cached.Covers(needed) && TestFileHash.Upper(project) == before
            && ProjectStore.ReadFqproj(project).manifest.TaxonLineages == null);
        string recoverySvg = File.ReadAllText(Path.Combine(output, "recovery_by_step_175mm.svg"));
        string recoveryNarrow = File.ReadAllText(Path.Combine(output, "recovery_by_step_85mm.svg"));
        string leakSvg = File.ReadAllText(Path.Combine(output, "leak_by_step_175mm.svg"));
        string recoveryCaption = File.ReadAllText(Path.Combine(output, "recovery_by_step.caption.txt"));
        Check("PF3-FIG4 leak accent is free red with graphic contrast", leakSvg.Contains(FamilyColours.PublicationLeakAccent, StringComparison.Ordinal)
            && !FamilyColours.Palette.Contains(FamilyColours.PublicationLeakAccent, StringComparer.OrdinalIgnoreCase)
            && FamilyColours.ContrastRatio(FamilyColours.PublicationLeakAccent, FamilyColours.PublicationPaper) >= 3);
        bool ItalicTaxa(string svg)
        {
            var xml = System.Xml.Linq.XDocument.Parse(svg);
            return new[] { "species", "genus" }.All(rank => xml.Descendants().Any(e => e.Name.LocalName == "text"
                && (string?)e.Attribute("data-taxonomic-rank") == rank
                && ((string?)e.Attribute("font-style") == "italic"
                    || e.Descendants().Any(run => run.Name.LocalName == "tspan" && (string?)run.Attribute("font-style") == "italic"))));
        }
        Check("PF3-FIG4 both recovery and leak taxon labels use rank-driven italic runs", ItalicTaxa(recoverySvg) && ItalicTaxa(leakSvg));
        Check("KO1 figures use the family colours stored in the copy: the largest family takes the first colour, labelled at the line end",
            copied.FamilyColours?.Get(FamilyColours.UserKey(1)) == FamilyColours.Palette[0]
            && recoverySvg.Contains("stroke=\"" + FamilyColours.Palette[0] + "\"", StringComparison.Ordinal)
            && System.Xml.Linq.XDocument.Parse(recoverySvg).Descendants().Any(e => e.Name.LocalName == "text"
                && e.Value.StartsWith("Recovered toxin ", StringComparison.Ordinal) && e.Value.EndsWith("%", StringComparison.Ordinal)
                && (string?)e.Attribute("fill") == FamilyColours.Palette[0]));
        Check("KO1 figures carry graphics and a compact key only: no title inside, the axis title, panel letters, one bold mark, the other-families band",
            !recoverySvg.Contains("withholding ladder</text>", StringComparison.Ordinal) && !recoverySvg.Contains("Sample ", StringComparison.Ordinal)
            && recoverySvg.Contains("Recovered share of the family's full-database signal (%)", StringComparison.Ordinal)
            && recoverySvg.Contains(">A</text>", StringComparison.Ordinal) && leakSvg.Contains(">B</text>", StringComparison.Ordinal)
            // The writer marks bold as weight 500 since RC1a-3 (e08f7fd3).
            && new[] { recoverySvg, recoveryNarrow }.All(svg => svg.Split("font-weight=\"500\"").Length == 3) && leakSvg.Split("font-weight=\"500\"").Length == 2
            && recoveryNarrow.Contains("width=\"85mm\"", StringComparison.Ordinal));
        Check("PF2 captions hold concise definitions and S7 references rather than a per-step table",
            recoveryCaption.StartsWith("Recovery per protein family across the withholding ladder (sample Genusa speciesa, taxon 1001)", StringComparison.Ordinal)
            && recoveryCaption.Contains("The PSM route under a reduced database is not tested", StringComparison.Ordinal)
            && recoveryCaption.Contains("recovery.csv", StringComparison.Ordinal) && !recoveryCaption.Contains("A. Recovery, %", StringComparison.Ordinal)
            && File.ReadAllText(Path.Combine(output, "leak_by_step.caption.txt")).Contains("\"< 1\" is above 0 and below 0.5%", StringComparison.Ordinal));
        Check("PF2 per-width captions including the label key stay within 1200 characters",
            recoveryCaption.Length <= 1200 && File.ReadAllText(Path.Combine(output, "recovery_by_step_175mm.caption.txt")).Length <= 1200
            && File.ReadAllText(Path.Combine(output, "leak_by_step_175mm.caption.txt")).Length <= 1200,
            recoveryCaption.Length + " / " + File.ReadAllText(Path.Combine(output, "recovery_by_step_175mm.caption.txt")).Length
                + " / " + File.ReadAllText(Path.Combine(output, "leak_by_step_175mm.caption.txt")).Length);
        Check("KO1 command writes the CSVs, the workbook, the recovery figure and the genus heat map",
            new[] { "ladder_steps.csv", "ladder_summary.csv", "leak_matrix.csv", "recovery.csv", "composition.csv", "coherence.csv", "withholding_ladder.xlsx",
                "recovery_by_step_175mm.svg", "recovery_by_step_175mm.png", "recovery_by_step_175mm.pdf", "recovery_by_step_85mm.svg",
                "recovery_by_step_85mm.png", "recovery_by_step_85mm.pdf", "recovery_by_step.caption.txt", "leak_by_step_175mm.svg",
                "leak_by_step_175mm.png", "leak_by_step_175mm.pdf", "leak_by_step_85mm.svg", "leak_by_step_85mm.png",
                "leak_by_step_85mm.pdf", "leak_by_step.caption.txt", "other_recovery_summary.csv", "summary.json" }.All(f => File.Exists(Path.Combine(output, f))));
        using var comparisonStudy = JsonDocument.Parse(File.ReadAllText(Path.Combine(output, "leak_rules_before_after.source_study.json")));
        string[] comparedUnits = comparisonStudy.RootElement.GetProperty("studies").GetProperty("comparison_context").GetProperty("Units")
            .GetProperty("Units").EnumerateArray().Select(unit => unit.GetProperty("Abbreviation").GetString() ?? string.Empty).ToArray();
        using var recoveryStudy = JsonDocument.Parse(File.ReadAllText(Path.Combine(output, "recovery_by_step_175mm.source_study.json")));
        string[] featuredUnits = recoveryStudy.RootElement.GetProperty("studies").GetProperty("units").GetProperty("Units")
            .EnumerateArray().Select(unit => unit.GetProperty("Abbreviation").GetString() ?? string.Empty).ToArray();
        Check("PF2 the before map uses old and has an 85 mm companion with featured units",
            File.ReadAllText(Path.Combine(output, "leak_rules_before_after.source_study.json")).Contains("\"BeforeRule\": \"old\"", StringComparison.Ordinal)
            && comparedUnits.SequenceEqual(featuredUnits)
            && new[] { "leak_rules_before_after.svg", "leak_rules_before_after_85mm.svg", "leak_rules_before_after_85mm.png",
                "leak_rules_before_after_85mm.pdf", "leak_rules_before_after.caption.txt" }.All(f => File.Exists(Path.Combine(output, f))),
            string.Join(" | ", comparedUnits) + " expected " + string.Join(" | ", featuredUnits));
        Check("PF2 summary retains every not-ranked conflict for the short caption",
            JsonDocument.Parse(File.ReadAllText(Path.Combine(output, "summary.json"))).RootElement.GetProperty("NotRanked").ValueKind == JsonValueKind.Array);
        string summaryOnly = Path.Combine(folder, "ladder-summary-only");
        LadderSummaryCommand(new[] { "--ladder-summary", output, summaryOnly });
        Check("LADDER-SUM an existing native ladder packet is summarized without rerunning and with identical CSV", File.ReadAllText(Path.Combine(output, "ladder_summary.csv"))
            == File.ReadAllText(Path.Combine(summaryOnly, "ladder_summary.csv")) && TestFileHash.Upper(project) == before);
        string again = Path.Combine(folder, "ladder-again");
        RunWithholdingLadder(new[] { "--withholding-ladder", copy, "1001", again, "--no-fetch" });
        Check("KO1 a second run reads the stored lineages without fetching and repeats every CSV byte for byte",
            File.ReadAllText(Path.Combine(again, "summary.json")).Contains("read from the project", StringComparison.Ordinal)
            && tables.All(t => File.ReadAllText(Path.Combine(again, t.FileName)) == File.ReadAllText(Path.Combine(output, t.FileName)))
            && File.ReadAllText(Path.Combine(again, "other_recovery_summary.csv")) == File.ReadAllText(Path.Combine(output, "other_recovery_summary.csv")));
        string offline = Path.Combine(folder, "ladder-offline");
        RunWithholdingLadder(new[] { "--withholding-ladder", project, "1001", offline, "--no-fetch", "--short-window-evidence-scope", "AllRoutes",
            "--shared-domain-attribution-scope", "AllRoutes" });
        Check("KO1 without lineages the command falls back and says so in its output",
            File.ReadAllText(Path.Combine(offline, "ladder_steps.csv")).Contains("fallback: OX= equals the sample taxon", StringComparison.Ordinal)
            && File.ReadAllText(Path.Combine(offline, "summary.json")).Contains("--no-fetch", StringComparison.Ordinal));
        using (var scoped = JsonDocument.Parse(File.ReadAllText(Path.Combine(offline, "summary.json"))))
            Check("LX1 ladder command records both all-routes overrides and all scope cases", scoped.RootElement.GetProperty("SelectedShortWindowEvidenceScope").GetString() == "AllRoutes"
                && scoped.RootElement.GetProperty("SelectedSharedDomainAttributionScope").GetString() == "AllRoutes"
                && scoped.RootElement.GetProperty("RuleKey").GetString() == "HR1+A+B all-routes"
                && scoped.RootElement.GetProperty("RuleSets").GetArrayLength() == 10);
        string offOutput = Path.Combine(folder, "ladder-domain-off");
        RunWithholdingLadder(new[] { "--withholding-ladder", project, "1001", offOutput, "--no-fetch",
            "--shared-domain-attribution-scope", "Off" });
        using (var off = JsonDocument.Parse(File.ReadAllText(Path.Combine(offOutput, "summary.json"))))
        {
            var selected = off.RootElement.GetProperty("RuleSets").EnumerateArray().Single(r => r.GetProperty("RuleKey").GetString() == "HR1+B identified-only");
            var applied = selected.GetProperty("AppliedOptions");
            Check("LXA-off native ladder selects B without A and records Off while retaining every sensitivity case",
                off.RootElement.GetProperty("SelectedSharedDomainAttributionScope").GetString() == "Off"
                && off.RootElement.GetProperty("RuleKey").GetString() == "HR1+B identified-only"
                && applied.GetProperty("SharedDomainAttributionScope").GetString() == "Off"
                && !applied.TryGetProperty("SharedDomainAttribution", out _)
                && off.RootElement.GetProperty("RuleSets").GetArrayLength() == 10 && TestFileHash.Upper(project) == before);
        }
        Check("LXA-off ladder still refuses unknown selections before creating output", Throws<ArgumentException>(() =>
            RunWithholdingLadder(new[] { "--withholding-ladder", project, "1001", Path.Combine(folder, "ladder-domain-bad"),
                "--no-fetch", "--shared-domain-attribution-scope", "unknown" })));
        using (var zip = ZipFile.OpenRead(project))
            Check("KO1 a project without a ladder writes no lineage field in its manifest",
                !new StreamReader(zip.GetEntry(ProjectStore.ManifestEntryName)!.Open()).ReadToEnd().Contains("TaxonLineages", StringComparison.Ordinal));
        Check("KO1 Help says what the check does not cover", HelpContent.Build(null, NormalizationMode.IdentifiedSignal, SharedPeptidePolicy.FamilyUnique)
            .Contains("A search against the reduced database could identify fewer or different peptides", StringComparison.Ordinal));
    }
}
