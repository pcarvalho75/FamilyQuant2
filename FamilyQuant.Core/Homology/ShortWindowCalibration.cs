using FamilyQuant.DeNovo;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;

namespace FamilyQuant.Homology;

public sealed class ShortWindowCalibrationProtein
{
    public string Id { get; set; } = string.Empty;
    public string Family { get; set; } = string.Empty;
    public int TaxonId { get; set; }
    public string Sequence { get; set; } = string.Empty;
}

public sealed class ShortWindowCalibrationPeptide
{
    public string Sequence { get; set; } = string.Empty;
    public string SourceProtein { get; set; } = string.Empty;
}

public sealed record ShortWindowFamilyAlias(string Annotation, string Canonical);

/// <summary>Known answers, not an inferred truth set. Distinct peptide/source-rank cases are
/// averaged within each peptide, so each distinct I/L peptide has total weight one (D154/M16).
/// Labels and complete chosen-rank lineages must be supplied; the harness never fetches or guesses them.</summary>
public sealed class ShortWindowCalibrationInput
{
    public int FormatVersion { get; set; } = 1;
    public string Source { get; set; } = string.Empty;
    public string Release { get; set; } = string.Empty;
    public string TaxonomyRelease { get; set; } = string.Empty;
    public DateTimeOffset? RetrievedAtUtc { get; set; }
    public string Query { get; set; } = string.Empty;
    public TaxonLineageNode? VerifiedExcludedTaxon { get; set; }
    public Dictionary<string, int> RoutesBeforeExclusions { get; set; } = new();
    public Dictionary<string, int> RoutesAfterExclusions { get; set; } = new();
    public Dictionary<string, int> FamilySizes { get; set; } = new();
    public List<ShortWindowFamilyAlias> FamilyLabelAliases { get; set; } = new();
    public List<string> Queries { get; set; } = new();
    public Dictionary<string, int> Excluded { get; set; } = new();
    public string Rank { get; set; } = "genus";
    public double MinIdentity { get; set; } = HomologyOptions.DefaultMinIdentity;
    public int MinimumHomologyLength { get; set; } = 7;
    public TaxonLineageCache Lineages { get; set; } = new();
    public List<ShortWindowCalibrationProtein> Proteins { get; set; } = new();
    public List<ShortWindowCalibrationPeptide> Peptides { get; set; } = new();
    public List<double> PamMinimums { get; set; } = Enumerable.Range(-4, 17).Select(i => (double)i).ToList();
    public List<double> IdentityMinimums { get; set; } = new() { .8, .85, .9, .95, 1 };
}

public sealed class ShortWindowCalibrationPoint
{
    public string Population { get; set; } = "all";
    public HomologyShortWindowEvidenceOptions? Rule { get; set; }
    public int Peptides { get; set; }
    public int GenusPairs { get; set; }
    public decimal SameFamily { get; set; }
    public decimal OtherFamily { get; set; }
    public decimal Shared { get; set; }
    public decimal Unattributed { get; set; }
    public double? LeakFraction => Peptides > 0 ? (double)(OtherFamily / Peptides) : null;
    public double? RecoveryFraction => Peptides > 0 ? (double)(SameFamily / Peptides) : null;
    public double? AcceptedWrongFraction => SameFamily + OtherFamily > 0 ? (double)(OtherFamily / (SameFamily + OtherFamily)) : null;
}

public sealed record ShortWindowCalibrationFold(int RankTaxonId, int SourceTaxonId, int WithheldTargets, int RemainingTargets, int Peptides, int HomologyNeededPeptides = 0);

public sealed class ShortWindowCalibrationResult
{
    public string InputSha256 { get; set; } = string.Empty;
    public string Method { get; set; } = string.Empty;
    public string SelectionBasis { get; set; } = ShortWindowCalibration.SelectionBasis;
    public int DistinctPeptides { get; set; }
    public int GenusPairs { get; set; }
    public int HomologyNeededDistinctPeptides { get; set; }
    public int HomologyNeededGenusPairs { get; set; }
    public List<ShortWindowCalibrationFold> Folds { get; set; } = new();
    public List<ShortWindowCalibrationPoint> Curve { get; set; } = new();
    public ShortWindowCalibrationPoint? Selected { get; set; }
}

public static class ShortWindowCalibration
{
    private sealed record CalibrationCase(string Query, string Family, int Genus, int SourceTaxon, string SourceProtein)
    {
        public bool NeedsHomology { get; set; }
        public decimal AllWeight { get; set; }
        public decimal HomologyWeight { get; set; }
    }
    public const double MaximumAcceptedWrongFraction = .01;
    public const string SelectionBasis = "D154/M17: homology_needed population; wrong-family / (same-family + wrong-family) accepted credits <= 1%; maximize same-family recovery; zero accepted credit or zero recovery is not feasible";
    public const string PendingStatus = "Calibration output is advisory and never changes the global Rule B configuration";
    public static JsonSerializerOptions JsonOptions => new()
    {
        WriteIndented = true, PropertyNameCaseInsensitive = true,
        UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow,
    };

    public static ShortWindowCalibrationResult Run(ShortWindowCalibrationInput input, Action<string>? progress = null)
    {
        ArgumentNullException.ThrowIfNull(input);
        if (input.FormatVersion != 1 || !WithholdingLadder.Ranks.Contains(input.Rank, StringComparer.Ordinal)
            || input.Proteins.Count == 0 || input.Peptides.Count == 0)
            throw new ArgumentException("Supply version 1 known answers, proteins and a supported species/genus/subfamily rank.");
        var proteins = input.Proteins.ToDictionary(p => p.Id, StringComparer.Ordinal);
        var canonicalFamilies = input.Proteins.GroupBy(p => p.Family, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.Select(p => p.Family).OrderBy(s => s, StringComparer.Ordinal).First(), StringComparer.OrdinalIgnoreCase);
        var familyByProtein = input.Proteins.ToDictionary(p => p.Id, p => canonicalFamilies[p.Family], StringComparer.Ordinal);
        var families = canonicalFamilies.Values.Distinct(StringComparer.Ordinal).OrderBy(s => s, StringComparer.Ordinal)
            .Select((name, i) => (name, id: i + 1)).ToDictionary(p => p.name, p => p.id, StringComparer.Ordinal);
        foreach (var p in input.Proteins)
        {
            if (string.IsNullOrWhiteSpace(p.Id) || string.IsNullOrWhiteSpace(p.Family) || p.TaxonId < 0
                || SequenceLabels.IsDecoy(p.Id) || SequenceLabels.IsContaminant(p.Id)
                || p.Sequence.Length == 0 || p.Sequence.Any(c => c is < 'A' or > 'Z'))
                throw new ArgumentException("Every target needs a unique target ID, family and uppercase protein sequence.");
        }
        var pairs = new HashSet<(string, string)>();
        foreach (var p in input.Peptides)
        {
            if (!proteins.TryGetValue(p.SourceProtein, out var source)
                || input.Lineages.Find(source.TaxonId)?.Path.Any(n => n.Rank == input.Rank && n.TaxonId > 0) != true
                || !DeNovoReconciler.TryNormalizeSequenceIgnoringPtm(p.Sequence, false, out string sequence) || sequence != p.Sequence
                || !source.Sequence.Replace('I', 'L').Contains(sequence.Replace('I', 'L'), StringComparison.Ordinal)
                || !pairs.Add((p.SourceProtein, p.Sequence)))
                throw new ArgumentException("Each known answer must be contained in its recorded source (I/L folded), with a stored chosen-rank source lineage.");
        }
        var cases = new List<CalibrationCase>();
        foreach (var queryGroup in input.Peptides.GroupBy(p => DeNovoReconciler.NormalizeSequence(p.Sequence), StringComparer.Ordinal))
        {
            var trueFamilies = queryGroup.Select(p => familyByProtein[p.SourceProtein]).Distinct(StringComparer.Ordinal).ToArray();
            if (trueFamilies.Length != 1) throw new ArgumentException("All recorded sources of an I/L-identical known answer must have one true family.");
            foreach (var genusGroup in queryGroup.GroupBy(p => input.Lineages.Find(proteins[p.SourceProtein].TaxonId)!.Path.Last(n => n.Rank == input.Rank).TaxonId))
            {
                var source = genusGroup.OrderBy(p => p.SourceProtein, StringComparer.Ordinal).First();
                cases.Add(new(queryGroup.Key, trueFamilies[0], genusGroup.Key, proteins[source.SourceProtein].TaxonId, source.SourceProtein));
            }
        }
        var rules = new List<HomologyShortWindowEvidenceOptions?> { null };
        AddGrid(input.PamMinimums, HomologyShortWindowEvidenceForm.Pam30MsPerResidue);
        AddGrid(input.IdentityMinimums, HomologyShortWindowEvidenceForm.ShortWindowIdentity);
        if (rules.Count == 1) throw new ArgumentException("Supply at least one minimum for each evidence form.");
        var curation = new FamilyClusterFile { MyExtendedFastaItems = input.Proteins.Select(p => new FastaItemExtended
        {
            SequenceIdentifier = p.Id, Sequence = p.Sequence, UserID = families[familyByProtein[p.Id]],
            Description = "OS=" + (input.Lineages.Find(p.TaxonId)?.Path.LastOrDefault(n => n.TaxonId == p.TaxonId)?.ScientificName ?? "Recorded source")
                + " OX=" + p.TaxonId.ToString(CultureInfo.InvariantCulture),
        }).ToList() };
        var result = new ShortWindowCalibrationResult
        {
            InputSha256 = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(input, JsonOptions))),
            Method = "D154/M16: distinct (I/L-folded peptide, source " + input.Rank + ") cases; duplicate sources within a rank count once. "
                + "Each distinct peptide has total weight one, its outcome the arithmetic mean over its source ranks. Withhold the source's entire recorded " + input.Rank
                + " using WithholdingLadder.Plan; search all remaining targets and their reversed decoys with the same homology options as the ladder's lost-target route. "
                + "Exactly one reached family is credited; multiple families are shared, no targets are unattributed. Leak/recovery are means over distinct peptides. "
                + "Also report the homology-needed population: cases with no exact I/L target containment left, averaged over each peptide's qualifying ranks, then over qualifying distinct peptides. "
                + SelectionBasis + ". Shared/unattributed outcomes are not accepted credits. Ties use minimum wrong-family credit, then form order and ascending minimum. OFF is shown but is not a candidate. " + PendingStatus,
        };
        string[] queries = cases.Select(p => p.Query).Distinct(StringComparer.Ordinal).OrderBy(q => q, StringComparer.Ordinal).ToArray();
        var exact = queries.Select(_ => new HashSet<string>(StringComparer.Ordinal)).ToArray();
        var exactIndex = new CompositionPeptideIndex(queries);
        foreach (var protein in input.Proteins)
            foreach (int found in exactIndex.Match(protein.Sequence)) exact[found].Add(protein.Id);
        var exactByQuery = queries.Select((q, i) => (q, i)).ToDictionary(p => p.q, p => exact[p.i], StringComparer.Ordinal);
        var folds = new List<(CalibrationCase[] Cases, WithholdingStep Step, int SourceTaxon)>();
        foreach (var group in cases.GroupBy(p => p.Genus).OrderBy(g => g.Key))
        {
            int sourceTaxon = group.First().SourceTaxon;
            var step = WithholdingLadder.Plan(curation, sourceTaxon, input.Lineages).Steps.Single(s => s.Rank == input.Rank);
            if (step.Basis != "UniProt lineage" || group.Any(p => !step.WithheldIdentifiers.Contains(p.SourceProtein)))
                throw new InvalidOperationException("Known-answer rank withholding must use stored lineages and remove every source.");
            int remaining = curation.MyExtendedFastaItems.Count(p => !step.WithheldIdentifiers.Contains(p.SequenceIdentifier));
            if (remaining == 0) throw new ArgumentException("A calibration fold has no targets outside the withheld rank.");
            foreach (var test in group) test.NeedsHomology = !exactByQuery[test.Query].Any(id => !step.WithheldIdentifiers.Contains(id));
            var tests = group.ToArray(); folds.Add((tests, step, sourceTaxon));
            result.Folds.Add(new(group.Key, sourceTaxon, step.WithheldTargets, remaining, tests.Length, tests.Count(p => p.NeedsHomology)));
        }
        foreach (var queryGroup in cases.GroupBy(p => p.Query, StringComparer.Ordinal))
        {
            SetWeights(queryGroup.OrderBy(p => p.Genus).ToArray(), false);
            SetWeights(queryGroup.Where(p => p.NeedsHomology).OrderBy(p => p.Genus).ToArray(), true);
        }
        result.DistinctPeptides = queries.Length; result.GenusPairs = cases.Count;
        result.HomologyNeededDistinctPeptides = cases.Where(p => p.NeedsHomology).Select(p => p.Query).Distinct(StringComparer.Ordinal).Count();
        result.HomologyNeededGenusPairs = cases.Count(p => p.NeedsHomology);
        result.Curve = rules.SelectMany(rule => new[]
        {
            new ShortWindowCalibrationPoint { Population = "all", Rule = rule?.Clone(), Peptides = result.DistinctPeptides, GenusPairs = result.GenusPairs },
            new ShortWindowCalibrationPoint { Population = "homology_needed", Rule = rule?.Clone(), Peptides = result.HomologyNeededDistinctPeptides, GenusPairs = result.HomologyNeededGenusPairs },
        }).ToList();
        progress?.Invoke("Populations: " + result.DistinctPeptides + " distinct peptides / " + result.GenusPairs + " rank pairs; homology needed "
            + result.HomologyNeededDistinctPeptides + " distinct / " + result.HomologyNeededGenusPairs + " pairs");
        var rawOptions = new HomologyOptions { MinIdentity = input.MinIdentity, TopHitsPerPeptide = int.MaxValue };
        progress?.Invoke("Scoring all target candidate windows once: " + queries.Length + " queries, " + proteins.Count + " targets");
        var targetCandidates = HomologySearch.Search(queries, HomologyDatabase.Build(input.Proteins.Select(p => (p.Id, p.Sequence))), rawOptions)
            .ToDictionary(r => r.NormalizedPeptide, r => r.Hits, StringComparer.Ordinal);
        progress?.Invoke("Scoring reversed-decoy candidate windows once");
        var decoyCandidates = HomologySearch.Search(queries, HomologyDatabase.Build(input.Proteins.Select(p =>
            (SequenceLabels.DecoyPrefix + p.Id, new string(p.Sequence.Reverse().ToArray())))), rawOptions)
            .ToDictionary(r => r.NormalizedPeptide, r => r.Hits, StringComparer.Ordinal);
        foreach (var fold in folds)
        {
            var candidates = fold.Cases.Select(p => p.Query).Distinct(StringComparer.Ordinal)
                .ToDictionary(q => q, q => targetCandidates[q].Concat(decoyCandidates[q]).Where(h => !fold.Step.WithheldIdentifiers.Contains(
                    h.IsDecoy ? h.ProteinId[SequenceLabels.DecoyPrefix.Length..] : h.ProteinId)).ToArray(), StringComparer.Ordinal);
            for (int index = 0; index < rules.Count; index++)
            {
                progress?.Invoke("Rank fold " + fold.Step.TaxonId + ", rule " + (index + 1) + "/" + rules.Count);
                var options = new HomologyOptions { MinIdentity = input.MinIdentity, TopHitsPerPeptide = int.MaxValue,
                    MinimumHomologyLength = input.MinimumHomologyLength, ShortWindowEvidence = rules[index]?.Clone() };
                options.Validate();
                foreach (var test in fold.Cases)
                {
                    string query = test.Query;
                    var reached = HomologySearch.AcceptAndCompete(query, candidates[query], options, out _, out _)
                        .Where(h => !h.IsDecoy && FamilyEnvelopeQuant.CreditsAtLength(query, h, input.MinimumHomologyLength))
                        .Select(h => familyByProtein[h.ProteinId]).Distinct(StringComparer.Ordinal).ToArray();
                    Count(result.Curve[index * 2], reached, test.Family, test.AllWeight);
                    if (test.NeedsHomology) Count(result.Curve[index * 2 + 1], reached, test.Family, test.HomologyWeight);
                }
            }
        }
        result.Selected = result.Curve.Where(p => p.Population == "homology_needed" && p.Rule != null && p.SameFamily > 0
                && p.OtherFamily <= (p.SameFamily + p.OtherFamily) * .01m)
            .OrderByDescending(p => p.SameFamily).ThenBy(p => p.OtherFamily).ThenBy(p => p.Rule!.Form).ThenBy(p => p.Rule!.Minimum).FirstOrDefault();
        return result;

        static void SetWeights(CalibrationCase[] tests, bool homology)
        {
            if (tests.Length == 0) return;
            decimal part = 1m / tests.Length;
            for (int i = 0; i < tests.Length; i++)
            {
                decimal weight = i == tests.Length - 1 ? 1m - part * (tests.Length - 1) : part;
                if (homology) tests[i].HomologyWeight = weight; else tests[i].AllWeight = weight;
            }
        }
        static void Count(ShortWindowCalibrationPoint point, string[] reached, string truth, decimal weight)
        {
            if (reached.Length == 0) point.Unattributed += weight;
            else if (reached.Length > 1) point.Shared += weight;
            else if (reached[0] == truth) point.SameFamily += weight;
            else point.OtherFamily += weight;
        }

        void AddGrid(List<double> grid, HomologyShortWindowEvidenceForm form)
        {
            if (grid.Count == 0) throw new ArgumentException("Supply a nonempty grid for both forms.");
            foreach (double minimum in grid.Distinct().OrderBy(v => v))
            {
                var rule = new HomologyShortWindowEvidenceOptions { Form = form, Minimum = minimum };
                rule.Validate(); rules.Add(rule);
            }
        }
    }

    public static void Write(ShortWindowCalibrationInput input, ShortWindowCalibrationResult result, string output)
    {
        if (Directory.Exists(output) && Directory.EnumerateFileSystemEntries(output).Any()) throw new IOException("Choose a fresh calibration output folder.");
        Directory.CreateDirectory(output);
        File.WriteAllText(Path.Combine(output, "input.json"), JsonSerializer.Serialize(input, JsonOptions));
        File.WriteAllText(Path.Combine(output, "calibration.json"), JsonSerializer.Serialize(result, JsonOptions));
        File.WriteAllText(Path.Combine(output, "method.txt"), result.Method);
        string N(double? value) => value?.ToString("R", CultureInfo.InvariantCulture) ?? string.Empty;
        string D(decimal value) => value.ToString("G29", CultureInfo.InvariantCulture);
        var lines = new List<string> { "population,form,minimum,leak_percent,recovery_percent,accepted_wrong_percent,peptides,genus_pairs,same_family_weight,other_family_weight,shared_weight,unattributed_weight" };
        lines.AddRange(result.Curve.Select(p => string.Join(",", p.Population, p.Rule?.Form.ToString() ?? "Off", p.Rule == null ? "" : N(p.Rule.Minimum),
            N(p.LeakFraction * 100), N(p.RecoveryFraction * 100), N(p.AcceptedWrongFraction * 100), p.Peptides, p.GenusPairs, D(p.SameFamily), D(p.OtherFamily), D(p.Shared), D(p.Unattributed))));
        File.WriteAllLines(Path.Combine(output, "curve.csv"), lines);
        File.WriteAllText(Path.Combine(output, "selection.json"), JsonSerializer.Serialize(result.Selected, JsonOptions));
        File.WriteAllText(Path.Combine(output, "folds.json"), JsonSerializer.Serialize(result.Folds, JsonOptions));
    }
}
