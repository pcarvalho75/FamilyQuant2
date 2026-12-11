using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using FamilyQuant.DeNovo;
using FamilyQuant.Evidence;
using FamilyQuant.Homology;
using FamilyQuant.Operations;

namespace FamilyQuant;

public static partial class PeptideSharingStudy
{
    public const int CurrentFormatVersion = 2;
    public const string AssignmentConflicts = "assignment conflicts";
    public const string DeNovoDefinition = "a de novo peptide counts as protein-unique only if all its best-score homology hits fall in one protein";
    public const string Method = "Protein-unique against family-unique signal. Native largest-M+0 representative per run, side, " +
        "peptidoform and charge, with identified-equivalent de novo suppression. Measured isotope-envelope ion current; no RAW extraction or peptide identification search. " +
        "PSM only is the headline; PSM and de novo is supplementary. Identified protein counts use exact I/L-folded containment in all database targets, " +
        "including contaminants and excluding Reverse_ decoys. For the supplementary base, " + DeNovoDefinition + ". " +
        "Family counts follow the attribution source recorded with this study, collapsed to effective panel keys when the report does so. Contaminant-only families form a separate row; " +
        "their signal is excluded from both kept rules. Singleton assignment-conflict credit follows the headline classification and is reported only as assignment conflicts, never as a family or Others; " +
        "it is excluded from protein-unique and family-unique credit. Representatives reaching multiple families remain shared, including those with a conflict among their candidates. " +
        "Family-unique, shared between families, unattributed, contaminants and assignment conflicts partition each base. " +
        "Protein-unique retained signal is the one-protein subset of noncontaminant family-unique credit; a tag with one best-score protein but a wider shared legacy family mapping stays shared. " +
        "Means and sample SD use available per-run fractions (sample SD needs two runs). Family ratio is protein-unique / family-unique within each run; " +
        "a zero denominator is unavailable. Sharing counts concern identified representatives only. Distinct sequences are normalized with I/L folded, pooled across runs; " +
        "their ion current is the sum of all matching identified representatives, never a fabricated sequence intensity. Percentages print six decimal places; " +
        "display rounding closes the five overall partition rows to 100.000000% by adjusting only the largest residual bucket. Exact stored fractions are unchanged.";

    public static PeptideSharingResult Build(IEnumerable<QuantRow> rows, QuantManifest manifest,
        FamilyClusterFile curation, PeptideFamilyAttribution? attribution = null, OperationContext? operation = null)
    {
        ArgumentNullException.ThrowIfNull(rows); ArgumentNullException.ThrowIfNull(manifest); ArgumentNullException.ThrowIfNull(curation);
        var rowList = rows.ToList();
        var peptides = FamilyEnvelopeQuant.PreparePeptides(rowList);
        var options = HomologyDefaults.ForStoredMapping(manifest.FamilyMapping);
        string familySource = "Supplied current PeptideFamilyAttribution.";
        bool recomputed = false;
        if (attribution == null)
        {
            attribution = StoredAttribution(manifest, curation, peptides);
            familySource = "Stored spectrum-table attribution, verified against current membership and mapping provenance.";
            if (attribution == null)
            {
                attribution = FamilyEnvelopeQuant.BuildAttributionFromCuration(rowList, curation, options, operation: operation,
                    progressPrefix: "peptide-sharing-attribution");
                recomputed = true;
                familySource = manifest.FamilyMapping == null
                    ? "Complete stored attribution and mapping options unavailable; recomputed peptide-to-family homology with the attribution defaults (legacy science options off)."
                    : "Stored complete attribution unavailable; recomputed peptide-to-family homology with the stored mapping options.";
            }
        }
        string membership = FamilyStudyMembership.Fingerprint(curation);
        if (attribution.MembershipSha256 != membership) throw new InvalidDataException(FamilyStudyMembership.ChangedMessage);
        var assigned = FamilyEnvelopeQuant.AttributePeptides(peptides, attribution);
        if (recomputed) familySource += " " + VerifyFallbackFamilySignal(assigned, manifest, membership);
        var targets = curation.MyExtendedFastaItems.Where(p => !SequenceLabels.IsDecoy(p.SequenceIdentifier ?? "")).ToList();
        if (targets.Any(p => string.IsNullOrWhiteSpace(p.SequenceIdentifier))
            || targets.GroupBy(p => p.SequenceIdentifier, StringComparer.Ordinal).Any(g => g.Count() != 1))
            throw new InvalidDataException("Peptide sharing needs distinct nonempty database protein identifiers.");
        var identified = assigned.Peptides.Where(p => p.Peptide.Side == NativeQuantFractions.SideIdentified)
            .Select(p => DeNovoReconciler.NormalizeSequence(p.Peptide.Sequence)).Where(s => s.Length > 0).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
        var index = new CompositionPeptideIndex(identified);
        var proteinCounts = identified.ToDictionary(s => s, _ => 0, StringComparer.Ordinal);
        foreach (var protein in targets)
        {
            operation?.ThrowIfCancellationRequested();
            foreach (int match in index.Match(protein.Sequence ?? "")) proteinCounts[identified[match]]++;
        }
        var bestOptions = attribution.EffectiveOptions.Clone();
        bestOptions.TopHitsPerPeptide = int.MaxValue;
        bestOptions.BestScoreOnly = true;
        if (bestOptions.Science != null) bestOptions.Science.QueryRole = HomologyQueryRole.DeNovo;
        var result = new PeptideSharingResult
        {
            FormatVersion = CurrentFormatVersion, MembershipSha256 = membership, Method = Method + " Attribution source: " + familySource,
            FamilyAttributionSource = familySource,
            ProteinSetSha256 = FamilyEnvelopeQuant.ProteinSetFingerprint(curation),
            QuantSha256 = QuantFingerprint(rowList), SearchOptionsSha256 = Hash(bestOptions),
            FamilySearchOptions = attribution.EffectiveOptions.Clone(), DeNovoSearchOptions = bestOptions.Clone(),
        };
        string[] deNovo = assigned.Peptides.Where(p => p.Peptide.Side == NativeQuantFractions.SideDeNovo)
            .Select(p => DeNovoReconciler.NormalizeSequence(p.Peptide.Sequence)).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
        var prior = manifest.PeptideSharing;
        if (prior != null && prior.ProteinSetSha256 == result.ProteinSetSha256 && prior.SearchOptionsSha256 == result.SearchOptionsSha256
            && deNovo.All(prior.DeNovoBestProteinIds.ContainsKey))
        {
            result.DeNovoBestProteinIds = deNovo.ToDictionary(s => s, s => prior.DeNovoBestProteinIds[s].ToList(), StringComparer.Ordinal);
            result.DeNovoHitSource = "Stored PU1 best-score de novo homology protein hits, verified against database and search options.";
        }
        else if (deNovo.Length > 0)
        {
            // The legacy compact cache retains protein IDs only, without scores. A fresh best-score
            // homology pass is required; this is not a new identification search or RAW access.
            var database = attribution.Database ?? HomologyDatabase.Build(curation.MyExtendedFastaItems, operation: operation);
            foreach (var hit in HomologySearch.Search(deNovo, database, bestOptions, operation,
                progressStage: "peptide-sharing-best-hits", progressLabel: "Peptide sharing best-score homology", progressBatchSize: 128))
                result.DeNovoBestProteinIds[hit.IsRejected ? hit.Peptide : hit.NormalizedPeptide] = hit.Hits
                    .Where(h => !h.IsDecoy).Select(h => h.ProteinId).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
            result.DeNovoHitSource = "Best-score de novo protein hits were not stored; computed with the family attribution HomologySearch options, " +
                "BestScoreOnly=true and no top-hit truncation, after target-decoy competition. Hits are now stored with this study.";
        }
        else result.DeNovoHitSource = "No retained de novo representatives; no de novo homology search needed.";

        Dictionary<int, int>? remap = null;
        HashSet<int> contaminants = FamilyContaminants.OnlyIds(curation);
        var conflicts = new HashSet<int>();
        var familyIds = targets.Select(p => p.UserID).Distinct().Order().ToList();
        result.ColourKeys = familyIds.ToDictionary(id => id, FamilyColours.UserKey);
        if (curation.FamilyPanel != null)
        {
            var map = PanelAssignmentEvidenceStore.GetCurrentFamilyMap(curation);
            if (!map.IsCurrent) throw new InvalidOperationException(map.Message);
            if (EffectivePanelFamilyStudy.HasMultipleUserIds(curation))
            {
                var slots = EffectivePanelFamilyStudy.Slots(curation, map);
                remap = slots.SelectMany(s => s.SourceUserIds.Select(id => (id, s.StudyFamilyId))).ToDictionary(p => p.id, p => p.StudyFamilyId);
                var sourceIds = slots.ToDictionary(s => s.StudyFamilyId, s => (IReadOnlyList<int>)s.SourceUserIds);
                contaminants = FamilyContaminants.OnlyIds(curation, sourceIds);
                familyIds = slots.Select(s => s.StudyFamilyId).ToList();
                var users = slots.ToDictionary(s => s.StudyFamilyId, s =>
                {
                    var originals = s.SourceUserIds.Where(map.UserFamilies.ContainsKey).Select(id => map.UserFamilies[id]).ToArray();
                    return new FamilyQuant.Panels.PanelFamilyUserMap
                    {
                        FamilyUserId = s.StudyFamilyId,
                        PanelFamilyKey = s.PanelFamilyKey ?? originals.Select(f => f.PanelFamilyKey).Distinct(StringComparer.Ordinal).SingleOrDefault(),
                        PanelKeys = originals.SelectMany(f => f.PanelKeys).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray(),
                        HasConflict = s.Kind == EffectivePanelFamilyKind.AssignmentConflict,
                        HasOutsideMembers = originals.Any(f => f.HasOutsideMembers),
                    };
                });
                conflicts = FamilyReportThreshold.Build(new FamilyRunSharesResult { Families = familyIds.Select(id => new FamilyRunShareSummary
                    { FamilyUserId = id, MeanShare = 0 }).ToList() }, curation,
                    new FamilyQuant.Panels.PanelFamilyMap { IsCurrent = true, UserFamilies = users }, sourceIds)
                    .ConflictFamilies.Select(f => f.Family.FamilyUserId).ToHashSet();
                result.ColourKeys = slots.ToDictionary(s => s.StudyFamilyId, s =>
                {
                    string? key = s.PanelFamilyKey ?? s.SourceUserIds.Where(map.UserFamilies.ContainsKey)
                        .Select(id => map.UserFamilies[id].PanelFamilyKey).Distinct(StringComparer.Ordinal).SingleOrDefault();
                    return key == null ? FamilyColours.UserKey(s.StudyFamilyId) : FamilyColours.PanelKey(key);
                });
                result.UsesPanelFamilies = true;
            }
            else
            {
                foreach (var entry in map.UserFamilies.Values.Where(f => f.PanelFamilyKey != null))
                    result.ColourKeys[entry.FamilyUserId] = FamilyColours.PanelKey(entry.PanelFamilyKey!);
                conflicts = FamilyReportThreshold.Build(new FamilyRunSharesResult { Families = familyIds.Select(id => new FamilyRunShareSummary
                    { FamilyUserId = id, MeanShare = 0 }).ToList() }, curation, map).ConflictFamilies.Select(f => f.Family.FamilyUserId).ToHashSet();
            }
            result.PanelMapSha256 = PanelFingerprint(curation);
        }
        foreach (var item in assigned.Peptides)
        {
            var p = item.Peptide;
            if (!double.IsFinite(p.EnvelopeSum) || p.EnvelopeSum < 0) throw new InvalidDataException("Peptide sharing requires finite nonnegative envelope signal.");
            string sequence = DeNovoReconciler.NormalizeSequence(p.Sequence);
            result.Representatives.Add(new()
            {
                Run = DeNovoReconciler.NormalizeRunName(p.Run), Side = p.Side, Sequence = sequence,
                Peptidoform = PeptidoformIdentity.Canonicalize(p.Sequence, foldIsoleucineLeucine: false), Charge = p.Charge, Envelope = p.EnvelopeSum,
                ProteinCount = p.Side == NativeQuantFractions.SideIdentified ? proteinCounts.GetValueOrDefault(sequence)
                    : result.DeNovoBestProteinIds.GetValueOrDefault(sequence)?.Count ?? 0,
                Families = item.FamilyUserIds.Select(id => remap?.GetValueOrDefault(id) ?? id).Distinct().Order().ToList(),
            });
        }
        result.AssignmentConflictFamilyIds = conflicts.Order().ToList();
        BuildSeries(result, familyIds, contaminants, conflicts, manifest.PerRunTic.Keys);
        var colourAttribution = new FamilyPeptideAttribution(assigned.Peptides.Select(p => new FamilyAttributedPeptide(p.Peptide,
            p.FamilyUserIds.Select(id => remap?.GetValueOrDefault(id) ?? id).Distinct().Order().ToArray())).ToList()) { MembershipSha256 = membership };
        var headline = FamilyCompositionStudy.BuildRunShares(colourAttribution, manifest.PerRunTic.Keys,
            manifest.FamilyRunShares?.Policy == SharedPeptidePolicy.SplitEqually ? SharedPeptidePolicy.SplitEqually : SharedPeptidePolicy.FamilyUnique);
        var headlineFamilies = headline.Families.ToDictionary(f => f.FamilyUserId);
        double? absentShare = headline.Runs.Any(r => r.AssignedSignal > 0) ? 0 : null;
        result.ColourRanking = familyIds.Select(id => new FamilyColourRank(result.ColourKeys[id],
            headlineFamilies.TryGetValue(id, out var family) ? family.MeanShare : absentShare)).GroupBy(f => f.Key, StringComparer.Ordinal)
            .Select(g => new FamilyColourRank(g.Key, g.All(f => f.MeanShare.HasValue) ? g.Sum(f => f.MeanShare!.Value) : null)).ToList();
        return result;
    }

    public static void Store(QuantManifest manifest, IEnumerable<QuantRow> rows, FamilyClusterFile curation,
        PeptideFamilyAttribution? attribution = null, OperationContext? operation = null)
    {
        var study = Build(rows, manifest, curation, attribution, operation);
        curation.FamilyColours ??= new();
        curation.FamilyColours.Ensure(study.ColourRanking);
        manifest.PeptideSharing = study;
    }

    public static string QuantFingerprint(IEnumerable<QuantRow> rows) => Hash(rows);
    private static string Hash<T>(T value) => Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(value)));
    internal static string? PanelFingerprint(FamilyClusterFile curation) => curation.FamilyPanel == null ? null
        : Hash(EffectivePanelFamilyStudy.Slots(curation, PanelAssignmentEvidenceStore.GetCurrentFamilyMap(curation)));

    public static void RequireCurrent(PeptideSharingResult study, IEnumerable<QuantRow> rows, FamilyClusterFile curation)
    {
        if (study.FormatVersion != CurrentFormatVersion)
            throw new InvalidDataException("Refresh the peptide-sharing study with the current FamilyQuant build to verify assignment conflicts and fallback family-table parity before reporting it.");
        if (study.MembershipSha256 != FamilyStudyMembership.Fingerprint(curation)
            || study.ProteinSetSha256 != FamilyEnvelopeQuant.ProteinSetFingerprint(curation)
            || study.QuantSha256 != QuantFingerprint(rows) || study.PanelMapSha256 != PanelFingerprint(curation))
            throw new InvalidDataException("The saved peptide-sharing study does not match current quantitation, proteins or family mapping. Refresh peptide sharing before reporting it.");
    }

    private static PeptideFamilyAttribution? StoredAttribution(QuantManifest manifest, FamilyClusterFile curation, List<NativePeptideQuant> peptides)
    {
        var provenance = manifest.FamilyMapping;
        string membership = FamilyStudyMembership.Fingerprint(curation);
        if (manifest.FamilyRunShares?.MembershipSha256 != membership || provenance == null
            || provenance.ProteinSetSha256 != FamilyEnvelopeQuant.ProteinSetFingerprint(curation)
            || provenance.Method != FamilyEnvelopeQuant.AttributionMethodFor(provenance.Science, provenance.MinimumHomologyLength, provenance.ShortWindowEvidence)) return null;
        var effective = HomologyDefaults.ForStoredMapping(provenance);
        effective.TopHitsPerPeptide = int.MaxValue;
        if (effective.Science != null) effective.Science.QueryRole = HomologyQueryRole.DeNovo;
        var result = new PeptideFamilyAttribution { MembershipSha256 = membership, IdentityThreshold = provenance.MinIdentity,
            EffectiveOptions = effective };
        foreach (var row in manifest.SpectrumComparisonRows)
        {
            if (!(row.FamilyMappingStatus == "mapped to every target family meeting the configured homology rule"
                || row.FamilyMappingStatus == "no target family met the configured homology rule (unattributed)")) continue;
            string sequence = DeNovoReconciler.NormalizeSequence(row.QuantSequence);
            if (sequence.Length == 0) continue;
            var ids = new List<int>();
            foreach (string part in row.FamilyUserIds.Split(';', StringSplitOptions.RemoveEmptyEntries))
            {
                if (!int.TryParse(part, NumberStyles.Integer, CultureInfo.InvariantCulture, out int id)) return null;
                ids.Add(id);
            }
            var map = row.QuantSide == NativeQuantFractions.SideIdentified ? result.IdentifiedBySequence : result.DeNovoBySequence;
            var distinct = ids.Distinct().Order().ToArray();
            if (map.TryGetValue(sequence, out var previous) && !previous.SequenceEqual(distinct)) return null;
            map[sequence] = distinct;
        }
        return peptides.All(p => (p.Side == NativeQuantFractions.SideIdentified ? result.IdentifiedBySequence : result.DeNovoBySequence)
            .ContainsKey(DeNovoReconciler.NormalizeSequence(p.Sequence))) ? result : null;
    }

    private static void BuildSeries(PeptideSharingResult result, List<int> familyIds, HashSet<int> contaminants, HashSet<int> conflicts, IEnumerable<string> storedRuns)
    {
        var names = storedRuns.Select(DeNovoReconciler.NormalizeRunName).Concat(result.Representatives.Select(p => p.Run))
            .Where(s => s.Length > 0).Order(StringComparer.OrdinalIgnoreCase).ThenBy(s => s, StringComparer.Ordinal).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        bool Own(PeptideSharingRepresentative p) => p.Families.Count == 1 && !contaminants.Contains(p.Families[0]) && !conflicts.Contains(p.Families[0]);
        bool Conflict(PeptideSharingRepresentative p) => p.Families.Count == 1 && conflicts.Contains(p.Families[0]);
        PeptideSharingSeries Add(string basis, string population, string metric, int? family = null, string unit = "%", bool distinct = false)
        {
            var series = new PeptideSharingSeries { Basis = basis, Population = population, Metric = metric, FamilyUserId = family, Unit = unit, AcrossRuns = distinct };
            result.Series.Add(series); return series;
        }
        void Reading(PeptideSharingSeries series, string run, double numerator, double denominator) => series.Runs.Add(new()
        { Run = run, Numerator = numerator, Base = denominator, Fraction = denominator > 0 ? numerator / denominator : null });
        foreach (string basis in new[] { "PSM only", "PSM and de novo" })
        {
            var all = result.Representatives.Where(p => basis != "PSM only" || p.Side == NativeQuantFractions.SideIdentified).ToList();
            var rules = new (string Name, Func<PeptideSharingRepresentative, bool> Keep)[]
            {
                ("Protein-unique", p => Own(p) && p.ProteinCount == 1), ("Family-unique", Own),
                ("Shared between families", p => p.Families.Count > 1), ("Unattributed", p => p.Families.Count == 0),
                ("Contaminants", p => p.Families.Count == 1 && contaminants.Contains(p.Families[0])),
                (AssignmentConflicts, Conflict),
            };
            foreach (var rule in rules)
            {
                var series = Add(basis, "Ion current", rule.Name);
                foreach (string run in names)
                {
                    var measured = all.Where(p => string.Equals(run, p.Run, StringComparison.OrdinalIgnoreCase)).ToList();
                    Reading(series, run, measured.Where(rule.Keep).Sum(p => p.Envelope), measured.Sum(p => p.Envelope));
                }
            }
            foreach (int family in familyIds.Where(id => !contaminants.Contains(id) && !conflicts.Contains(id)))
            {
                var pu = Add(basis, "Ion current", "Protein-unique", family);
                var fu = Add(basis, "Ion current", "Family-unique", family);
                var ratio = Add(basis, "Ion current", "Protein-unique / family-unique", family, "ratio");
                foreach (string run in names)
                {
                    var measured = all.Where(p => string.Equals(run, p.Run, StringComparison.OrdinalIgnoreCase)).ToList();
                    double denominator = measured.Sum(p => p.Envelope);
                    var own = measured.Where(p => Own(p) && p.Families[0] == family).ToList();
                    double familySignal = own.Sum(p => p.Envelope), proteinSignal = own.Where(p => p.ProteinCount == 1).Sum(p => p.Envelope);
                    Reading(pu, run, proteinSignal, denominator); Reading(fu, run, familySignal, denominator); Reading(ratio, run, proteinSignal, familySignal);
                }
            }
            var conflictRow = Add(basis, "Family table", AssignmentConflicts);
            foreach (string run in names)
            {
                var measured = all.Where(p => string.Equals(run, p.Run, StringComparison.OrdinalIgnoreCase)).ToList();
                Reading(conflictRow, run, measured.Where(Conflict).Sum(p => p.Envelope), measured.Sum(p => p.Envelope));
            }
        }
        var psm = result.Representatives.Where(p => p.Side == NativeQuantFractions.SideIdentified).ToList();
        foreach (var rule in new (string Name, Func<PeptideSharingRepresentative, bool> Keep)[]
            { ("Multiple proteins", p => p.ProteinCount > 1), ("Multiple families", p => p.Families.Count > 1) })
        {
            foreach (string population in new[] { "Representatives", "Ion current", "Distinct sequences" })
            {
                double Amount(List<PeptideSharingRepresentative> values) => population == "Ion current" ? values.Sum(p => p.Envelope)
                    : population == "Distinct sequences" ? values.Select(p => p.Sequence).Distinct(StringComparer.Ordinal).Count() : values.Count;
                var series = Add("PSM only", population, rule.Name);
                foreach (string run in names)
                {
                    var measured = psm.Where(p => string.Equals(run, p.Run, StringComparison.OrdinalIgnoreCase)).ToList();
                    Reading(series, run, Amount(measured.Where(rule.Keep).ToList()), Amount(measured));
                }
                if (population == "Distinct sequences")
                {
                    var pooled = Add("PSM only", population, rule.Name, distinct: true);
                    Reading(pooled, "Across runs", Amount(psm.Where(rule.Keep).ToList()), Amount(psm));
                }
            }
        }
        foreach (var series in result.Series)
        {
            var values = series.Runs.Where(r => r.Fraction.HasValue).Select(r => r.Fraction!.Value).ToArray();
            if (values.Length == 0) continue;
            series.Mean = values.Average();
            if (values.Length > 1) series.SampleSd = Math.Sqrt(values.Sum(v => Math.Pow(v - series.Mean.Value, 2)) / (values.Length - 1));
        }
    }
}
