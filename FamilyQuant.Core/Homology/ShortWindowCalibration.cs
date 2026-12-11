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

/// <summary>Known answers, not an inferred truth set. Each source/sequence pair has equal weight.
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
    public HomologyShortWindowEvidenceOptions? Rule { get; set; }
    public int Peptides { get; set; }
    public int SameFamily { get; set; }
    public int OtherFamily { get; set; }
    public int Shared { get; set; }
    public int Unattributed { get; set; }
    public double LeakFraction => OtherFamily / (double)Peptides;
    public double RecoveryFraction => SameFamily / (double)Peptides;
}

public sealed record ShortWindowCalibrationFold(int RankTaxonId, int SourceTaxonId, int WithheldTargets, int RemainingTargets, int Peptides);

public sealed class ShortWindowCalibrationResult
{
    public string InputSha256 { get; set; } = string.Empty;
    public string Method { get; set; } = string.Empty;
    public List<ShortWindowCalibrationFold> Folds { get; set; } = new();
    public List<ShortWindowCalibrationPoint> Curve { get; set; } = new();
    public ShortWindowCalibrationPoint? Selected { get; set; }
}

public static class ShortWindowCalibration
{
    public const double MaximumLeakFraction = .01;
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
        var families = input.Proteins.Select(p => p.Family).Distinct(StringComparer.Ordinal).OrderBy(s => s, StringComparer.Ordinal)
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
        var rules = new List<HomologyShortWindowEvidenceOptions?> { null };
        AddGrid(input.PamMinimums, HomologyShortWindowEvidenceForm.Pam30MsPerResidue);
        AddGrid(input.IdentityMinimums, HomologyShortWindowEvidenceForm.ShortWindowIdentity);
        if (rules.Count == 1) throw new ArgumentException("Supply at least one minimum for each evidence form.");
        var curation = new FamilyClusterFile { MyExtendedFastaItems = input.Proteins.Select(p => new FastaItemExtended
        {
            SequenceIdentifier = p.Id, Sequence = p.Sequence, UserID = families[p.Family],
            Description = "OS=" + (input.Lineages.Find(p.TaxonId)?.Path.LastOrDefault(n => n.TaxonId == p.TaxonId)?.ScientificName ?? "Recorded source")
                + " OX=" + p.TaxonId.ToString(CultureInfo.InvariantCulture),
        }).ToList() };
        var result = new ShortWindowCalibrationResult
        {
            InputSha256 = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(input, JsonOptions))),
            Method = "Equal-weight known-answer source-protein/peptide pairs. Withhold the source's entire recorded " + input.Rank
                + " using WithholdingLadder.Plan; search all remaining targets and their reversed decoys with the same homology options as the ladder's lost-target route. "
                + "Exactly one reached family is credited; multiple families are shared, no targets are unattributed. Leak = wrong-family credits / all pairs; recovery = true-family credits / all pairs. "
                + "Select among configured rules with leak <= 1%: maximum recovery, then minimum leak, then form order and ascending minimum. Baseline OFF is shown but is not a candidate. " + PendingStatus,
            Curve = rules.Select(rule => new ShortWindowCalibrationPoint { Rule = rule?.Clone(), Peptides = input.Peptides.Count }).ToList(),
        };
        string[] queries = input.Peptides.Select(p => DeNovoReconciler.NormalizeSequence(p.Sequence)).Distinct(StringComparer.Ordinal).ToArray();
        var rawOptions = new HomologyOptions { MinIdentity = input.MinIdentity, TopHitsPerPeptide = int.MaxValue };
        progress?.Invoke("Scoring all target candidate windows once: " + queries.Length + " queries, " + proteins.Count + " targets");
        var targetCandidates = HomologySearch.Search(queries, HomologyDatabase.Build(input.Proteins.Select(p => (p.Id, p.Sequence))), rawOptions)
            .ToDictionary(r => r.NormalizedPeptide, r => r.Hits, StringComparer.Ordinal);
        progress?.Invoke("Scoring reversed-decoy candidate windows once");
        var decoyCandidates = HomologySearch.Search(queries, HomologyDatabase.Build(input.Proteins.Select(p =>
            (SequenceLabels.DecoyPrefix + p.Id, new string(p.Sequence.Reverse().ToArray())))), rawOptions)
            .ToDictionary(r => r.NormalizedPeptide, r => r.Hits, StringComparer.Ordinal);
        foreach (var group in input.Peptides.GroupBy(p => input.Lineages.Find(proteins[p.SourceProtein].TaxonId)!.Path.Last(n => n.Rank == input.Rank).TaxonId))
        {
            int sourceTaxon = proteins[group.First().SourceProtein].TaxonId;
            var plan = WithholdingLadder.Plan(curation, sourceTaxon, input.Lineages);
            var step = plan.Steps.Single(s => s.Rank == input.Rank);
            if (step.Basis != "UniProt lineage" || group.Any(p => !step.WithheldIdentifiers.Contains(p.SourceProtein)))
                throw new InvalidOperationException("Known-answer rank withholding must use stored lineages and remove every source.");
            var remaining = curation.MyExtendedFastaItems.Where(p => !step.WithheldIdentifiers.Contains(p.SequenceIdentifier)).ToList();
            if (remaining.Count == 0) throw new ArgumentException("A calibration fold has no targets outside the withheld rank.");
            var candidates = group.Select(p => DeNovoReconciler.NormalizeSequence(p.Sequence)).Distinct(StringComparer.Ordinal)
                .ToDictionary(q => q, q => targetCandidates[q].Concat(decoyCandidates[q]).Where(h => !step.WithheldIdentifiers.Contains(
                    h.IsDecoy ? h.ProteinId[SequenceLabels.DecoyPrefix.Length..] : h.ProteinId)).ToArray(), StringComparer.Ordinal);
            result.Folds.Add(new(group.Key, sourceTaxon, step.WithheldTargets, remaining.Count, group.Count()));
            for (int index = 0; index < rules.Count; index++)
            {
                progress?.Invoke("Rank fold " + group.Key + ", rule " + (index + 1) + "/" + rules.Count);
                var options = new HomologyOptions { MinIdentity = input.MinIdentity, TopHitsPerPeptide = int.MaxValue,
                    MinimumHomologyLength = input.MinimumHomologyLength, ShortWindowEvidence = rules[index]?.Clone() };
                options.Validate();
                foreach (var peptide in group)
                {
                    string query = DeNovoReconciler.NormalizeSequence(peptide.Sequence);
                    var reached = HomologySearch.AcceptAndCompete(query, candidates[query], options, out _, out _)
                        .Where(h => !h.IsDecoy && FamilyEnvelopeQuant.CreditsAtLength(peptide.Sequence, h, input.MinimumHomologyLength))
                        .Select(h => proteins[h.ProteinId].Family).Distinct(StringComparer.Ordinal).ToArray();
                    var point = result.Curve[index];
                    if (reached.Length == 0) point.Unattributed++;
                    else if (reached.Length > 1) point.Shared++;
                    else if (reached[0] == proteins[peptide.SourceProtein].Family) point.SameFamily++;
                    else point.OtherFamily++;
                }
            }
        }
        result.Selected = result.Curve.Where(p => p.Rule != null && p.LeakFraction <= MaximumLeakFraction)
            .OrderByDescending(p => p.RecoveryFraction).ThenBy(p => p.LeakFraction).ThenBy(p => p.Rule!.Form).ThenBy(p => p.Rule!.Minimum).FirstOrDefault();
        return result;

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
        string N(double value) => value.ToString("R", CultureInfo.InvariantCulture);
        var lines = new List<string> { "form,minimum,leak_percent,recovery_percent,peptides,same_family,other_family,shared,unattributed" };
        lines.AddRange(result.Curve.Select(p => string.Join(",", p.Rule?.Form.ToString() ?? "Off", p.Rule == null ? "" : N(p.Rule.Minimum),
            N(p.LeakFraction * 100), N(p.RecoveryFraction * 100), p.Peptides, p.SameFamily, p.OtherFamily, p.Shared, p.Unattributed)));
        File.WriteAllLines(Path.Combine(output, "curve.csv"), lines);
        File.WriteAllText(Path.Combine(output, "selection.json"), JsonSerializer.Serialize(result.Selected, JsonOptions));
        File.WriteAllText(Path.Combine(output, "folds.json"), JsonSerializer.Serialize(result.Folds, JsonOptions));
    }
}
