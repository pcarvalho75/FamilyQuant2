using FamilyQuant.DeNovo;
using FamilyQuant.Homology;
using System;
using System.Collections.Generic;
using System.Linq;

namespace FamilyQuant.Evidence;

public sealed record CurationLeaveOneOutRow
{
    public string Protein { get; init; } = "";
    public string Accession { get; init; } = "";
    public int FamilyUserId { get; init; }
    public string TrueClass { get; init; } = "";
    public string PredictedClass { get; init; } = "";
    public PanelLeaveOneOutOutcome Outcome { get; init; }
    public string NeighbourAccession { get; init; } = "";
    public double? IdentityPercent { get; init; }
    public string Reason { get; init; } = "";
    public string ExpectedReason { get; init; } = "";
    public bool SharedDomain => SharedPfam.Count > 0;
    public IReadOnlyList<string> SharedPfam { get; init; } = Array.Empty<string>();
    public double? AttributableSignal { get; init; }
    public double? FamilyUniqueSignal { get; init; }
    public double? ShareOfFamilyUniqueSignal => FamilyUniqueSignal > 0 ? AttributableSignal / FamilyUniqueSignal : null;
    public string SignalStatus { get; init; } = "";
}

public sealed record CurationLeaveOneOutCounts
{
    public string TrueClass { get; init; } = "All reviewed proteins";
    public int Right { get; init; }
    public int Wrong { get; init; }
    public int Abstained { get; init; }
    public int NoNeighbour { get; init; }
    public int RefusedNeighbour { get; init; }
    public int Unscorable { get; init; }
    public int Total => Right + Wrong + Abstained + Unscorable;
    public int Scorable => Right + Wrong + Abstained;
    public int SharedDomainWrong { get; init; }
    public int? NoAttributableSignal { get; init; }
    public double? ScorableSignal { get; init; }
    public double? UnscorableSignal { get; init; }
    public double? WeightedRightFraction { get; init; }
    public double? WeightedWrongFraction { get; init; }
    public double? WeightedAbstainedFraction { get; init; }
}

public sealed record CurationLeaveOneOutConfusion(string TrueClass, string PredictedClass, int Count, int SharedDomainCount);

public sealed class CurationLeaveOneOutResult
{
    public EvidenceClassificationOptions Options { get; init; } = new();
    public string Method { get; init; } = CurationLeaveOneOut.Method;
    public string SearchMethod { get; init; } = "";
    public bool SignalAvailable { get; init; }
    public string SignalStatus { get; init; } = "";
    public double? QuantitationIdentityFraction { get; init; }
    public double? TotalFamilyUniqueSignal { get; init; }
    public double? TotalProteinAttributableSignal { get; init; }
    public IReadOnlyList<CurationLeaveOneOutRow> Rows { get; init; } = Array.Empty<CurationLeaveOneOutRow>();
    public CurationLeaveOneOutCounts Counts { get; init; } = new();
    public IReadOnlyList<CurationLeaveOneOutCounts> PerClass { get; init; } = Array.Empty<CurationLeaveOneOutCounts>();
    public IReadOnlyList<CurationLeaveOneOutConfusion> Confusion { get; init; } = Array.Empty<CurationLeaveOneOutConfusion>();
}

/// <summary>Offline known-answer check of the stored panel grouping recipe. Quantitation is held fixed;
/// it weights the tested labels and is never refitted to the leave-one-out predictions.</summary>
public static partial class CurationLeaveOneOut
{
    public const string UnknownClass = "Unresolved expectation", OutsideClass = "Outside panel";
    public const string Method = "Source annotations interpreted through the stored family panel are the expected classes; "
        + "this measures agreement with curation, not independent biological truth. Every reviewed non-contaminant target protein "
        + "is tested; unresolved expectations remain unscorable. Its source family is masked and its entire entry, including "
        + "isoforms, is excluded from reviewed training support. Stored grouping scope, identity and query-residue coverage "
        + "options are retained; missing recorded options are refused. Every best hit and all ties are checked against "
        + "the fold's remaining references; if exclusion removed any, the nearest eligible references are searched again. "
        + "Abstained means no accepted prediction; the reason distinguishes no neighbour from "
        + "a refused or ambiguous neighbour. Shared domain marks a wrong answer when the two expected classes have a Pfam "
        + "accession in common in stored reviewed evidence; it does not reclassify the wrong answer. "
        + "Signal is measured isotope-envelope ion current, with native representative selection and cross-side suppression, "
        + "pooled across runs. Family-unique means one current User ID family. Only a peptide reaching exactly one protein "
        + "receives protein credit; ambiguous signal is never split. Protein share divides that credit by all of its family's "
        + "family-unique signal. Weighted fractions divide right, wrong or abstained credit by attributable signal on scorable "
        + "reviewed proteins only; unscorable and untested signal are outside that denominator. Zero denominators are unavailable.";

    public static CurationLeaveOneOutResult Run(FamilyClusterFile file, IReadOnlyList<QuantRow> quant,
        QuantManifest manifest, Action<int, int>? progress = null)
    {
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(quant);
        ArgumentNullException.ThrowIfNull(manifest);
        if (file.FamilyPanel == null) throw new InvalidOperationException("The project has no family panel. Import and apply a family list first.");
        var options = file.EvidenceRecipe?.Options
            ?? throw new InvalidOperationException("The project has no recorded evidence-grouping options. Apply grouping and save the project first.");
        if (file.EvidenceRecipe!.OptionsWereAbsentInStoredRecipe)
            throw new InvalidOperationException("The evidence-grouping Options object was not recorded. Apply grouping and save the project first.");
        if (options.MissingRecordedMembers.Count > 0)
            throw new InvalidOperationException("The following evidence-grouping options were not recorded: "
                + string.Join(", ", options.MissingRecordedMembers) + ". Apply grouping and save the project first.");
        EvidenceClassifier.Validate(options);
        var references = PanelEvidenceClassifier.References(file, options);
        // Recompute only alignments, using stored sequences/evidence. This cannot silently reuse a stale,
        // differently scoped search or omit alignments needed by the grouping's identity thresholds.
        var targets = NearestReviewed.Targets(file);
        var ownership = targets.ToDictionary(p => p.SequenceIdentifier, p => NearestReviewed.EntryAccession(
            string.IsNullOrEmpty(p.Evidence?.Accession) ? p.SequenceIdentifier : p.Evidence.Accession), StringComparer.Ordinal);
        var search = NearestReviewed.Search(targets, references,
            Math.Min(options.AnnotatedIdentityPercent, options.UnannotatedIdentityPercent), options.MinQueryAlignedPercent,
            ownAccessions: ownership);
        var validation = PanelEvidenceValidation.LeaveOneOut(file, options, search, progress, perProtein: true, ownAccessions: ownership);
        var classDomains = validation.Rows.Where(r => r.ExpectedKnown && r.ExpectedPanelKey != null)
            .GroupBy(r => r.ExpectedPanelKey!, StringComparer.Ordinal).ToDictionary(g => g.Key,
                g => g.SelectMany(r => EvidenceDomains.Ordered(file.MyExtendedFastaItems[r.ProteinIndex].Evidence))
                    .ToHashSet(StringComparer.Ordinal), StringComparer.Ordinal);
        // A predicted class may be supported only by the project's stored external reviewed panel.
        // Those are evidence too; class overlap must not depend on whether its carrier is a local target.
        var context = new PanelEvidenceClassifier.ClassificationContext(file.FamilyPanel,
            PanelEvidenceClassifier.BuildLinks(file.FamilyPanel, references, options));
        foreach (var reference in references)
        {
            string? key = context.Resolve(reference.Evidence).Family;
            if (key == null) continue;
            if (!classDomains.TryGetValue(key, out var domains)) classDomains[key] = domains = new(StringComparer.Ordinal);
            domains.UnionWith(EvidenceDomains.Ordered(reference.Evidence));
        }
        var signal = ProteinSignal(file, quant, manifest);
        var rows = validation.Rows.Select(r =>
        {
            var protein = file.MyExtendedFastaItems[r.ProteinIndex];
            string[] shared = r.Outcome == PanelLeaveOneOutOutcome.Wrong && r.ExpectedPanelKey != null && r.PredictedPanelKey != null
                && classDomains.TryGetValue(r.ExpectedPanelKey, out var expected) && classDomains.TryGetValue(r.PredictedPanelKey, out var predicted)
                ? expected.Intersect(predicted, StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray() : Array.Empty<string>();
            double? area = signal.Available ? signal.ByProtein.GetValueOrDefault(r.ProteinIndex) : null;
            return new CurationLeaveOneOutRow
            {
                Protein = r.Identifier, Accession = string.IsNullOrWhiteSpace(protein.Evidence?.Accession)
                    ? FamilyNaming.Accession(r.Identifier) : protein.Evidence.Accession,
                FamilyUserId = protein.UserID,
                TrueClass = !r.ExpectedKnown ? UnknownClass : r.ExpectedPanelKey ?? OutsideClass,
                PredictedClass = r.PredictedPanelKey ?? "", Outcome = r.Outcome,
                NeighbourAccession = r.NeighbourAccession ?? "", IdentityPercent = r.IdentityPercent,
                Reason = r.Reason, ExpectedReason = r.ExpectedReason, SharedPfam = shared,
                AttributableSignal = area, FamilyUniqueSignal = signal.Available ? signal.ByFamily.GetValueOrDefault(protein.UserID) : null,
                SignalStatus = !signal.Available ? signal.Status : area > 0 ? "Attributable family-unique signal."
                    : "This protein carries no attributable signal; its peptides are absent, unquantified or ambiguous between proteins.",
            };
        }).ToArray();
        return new()
        {
            Options = EvidenceApply.Clone(options), SearchMethod = search.Method + "; " + search.CoverageMethod + "; " + search.TieMethod,
            SignalAvailable = signal.Available, SignalStatus = signal.Status,
            QuantitationIdentityFraction = signal.Available ? manifest.FamilyMapping?.MinIdentity : null,
            TotalFamilyUniqueSignal = signal.Available ? signal.ByFamily.Values.Sum() : null,
            TotalProteinAttributableSignal = signal.Available ? signal.ByProtein.Values.Sum() : null,
            Rows = rows, Counts = Count(rows, signal.Available),
            PerClass = rows.GroupBy(r => r.TrueClass, StringComparer.Ordinal).OrderBy(g => g.Key, StringComparer.Ordinal)
                .Select(g => Count(g.ToArray(), signal.Available) with { TrueClass = g.Key }).ToArray(),
            Confusion = rows.Where(r => r.Outcome == PanelLeaveOneOutOutcome.Wrong)
                .GroupBy(r => (r.TrueClass, r.PredictedClass)).OrderBy(g => g.Key.TrueClass, StringComparer.Ordinal)
                .ThenBy(g => g.Key.PredictedClass, StringComparer.Ordinal)
                .Select(g => new CurationLeaveOneOutConfusion(g.Key.TrueClass, g.Key.PredictedClass, g.Count(), g.Count(r => r.SharedDomain))).ToArray(),
        };
    }

    private static CurationLeaveOneOutCounts Count(IReadOnlyList<CurationLeaveOneOutRow> rows, bool signal)
    {
        double denominator = rows.Where(r => r.Outcome != PanelLeaveOneOutOutcome.Unscorable).Sum(r => r.AttributableSignal ?? 0);
        double? Fraction(PanelLeaveOneOutOutcome outcome) => signal && denominator > 0
            ? rows.Where(r => r.Outcome == outcome).Sum(r => r.AttributableSignal ?? 0) / denominator : null;
        return new()
        {
            Right = rows.Count(r => r.Outcome == PanelLeaveOneOutOutcome.Right),
            Wrong = rows.Count(r => r.Outcome == PanelLeaveOneOutOutcome.Wrong),
            Abstained = rows.Count(r => r.Outcome == PanelLeaveOneOutOutcome.Abstained),
            NoNeighbour = rows.Count(r => r.Outcome == PanelLeaveOneOutOutcome.Abstained && r.NeighbourAccession.Length == 0),
            RefusedNeighbour = rows.Count(r => r.Outcome == PanelLeaveOneOutOutcome.Abstained && r.NeighbourAccession.Length > 0),
            Unscorable = rows.Count(r => r.Outcome == PanelLeaveOneOutOutcome.Unscorable),
            SharedDomainWrong = rows.Count(r => r.SharedDomain), NoAttributableSignal = signal ? rows.Count(r => r.AttributableSignal == 0) : null,
            ScorableSignal = signal ? denominator : null,
            UnscorableSignal = signal ? rows.Where(r => r.Outcome == PanelLeaveOneOutOutcome.Unscorable).Sum(r => r.AttributableSignal ?? 0) : null,
            WeightedRightFraction = Fraction(PanelLeaveOneOutOutcome.Right), WeightedWrongFraction = Fraction(PanelLeaveOneOutOutcome.Wrong),
            WeightedAbstainedFraction = Fraction(PanelLeaveOneOutOutcome.Abstained),
        };
    }

    private sealed record Signal(bool Available, string Status, Dictionary<int, double> ByProtein, Dictionary<int, double> ByFamily);

    private static Signal ProteinSignal(FamilyClusterFile file, IReadOnlyList<QuantRow> quant, QuantManifest manifest)
    {
        Signal Unavailable(string reason) => new(false, reason + " Counts only; signal-weighted fractions are unavailable.", new(), new());
        if (quant.Count == 0) return Unavailable("The project has no quantitation.");
        var mapping = manifest.FamilyMapping;
        if (mapping == null) return Unavailable("The quantitation's mapping options were not recorded.");
        if (mapping.Method != FamilyEnvelopeQuant.AttributionMethodFor(mapping.Science, mapping.MinimumHomologyLength, mapping.ShortWindowEvidence)
            || !string.Equals(mapping.ProteinSetSha256, FamilyEnvelopeQuant.ProteinSetFingerprint(file), StringComparison.OrdinalIgnoreCase)
            || FamilyEnvelopeQuant.HasRepeatedProteinIdentifiers(file))
            return Unavailable("The quantitation's mapping provenance does not match the current protein database and method.");
        if (!double.IsFinite(mapping.MinIdentity) || mapping.MinIdentity <= 0 || mapping.MinIdentity > 1)
            return Unavailable("The quantitation's recorded identity gate is invalid.");
        var hits = FamilyEnvelopeQuant.SearchCuration(quant, file, HomologyDefaults.ForStoredMapping(mapping));
        var attribution = FamilyEnvelopeQuant.AttributeHits(hits, file);
        var peptides = FamilyEnvelopeQuant.AttributePeptides(FamilyEnvelopeQuant.PreparePeptides(quant), attribution);
        var candidates = new CompositionProteinCandidates(hits, file);
        var proteinSignal = new Dictionary<int, double>();
        var familySignal = new Dictionary<int, double>();
        foreach (var assigned in peptides.Peptides)
        {
            if (assigned.FamilyUserIds.Count != 1) continue;
            double area = assigned.Peptide.EnvelopeSum;
            if (!double.IsFinite(area) || area < 0) throw new InvalidOperationException("A prepared peptide has invalid measured signal.");
            int family = assigned.FamilyUserIds[0];
            familySignal[family] = familySignal.GetValueOrDefault(family) + area;
            var proteins = candidates.Resolve(assigned.Peptide.Side, assigned.Peptide.Sequence, family);
            if (proteins.Count == 1 && !proteins[0].AmbiguousIdentifier)
                proteinSignal[proteins[0].Index] = proteinSignal.GetValueOrDefault(proteins[0].Index) + area;
        }
        return new(true, "Measured isotope-envelope ion current; all runs pooled; only uniquely attributable protein signal weights the known answers.",
            proteinSignal, familySignal);
    }
}
