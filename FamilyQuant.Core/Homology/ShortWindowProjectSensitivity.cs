using FamilyQuant.DeNovo;
using FamilyQuant.Report;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace FamilyQuant.Homology;

public sealed record ShortWindowSensitivityCut(string Series, string Control, double? Minimum, double GeneralIdentityGate)
{
    public string DirectoryKey => Series + "/" + (Control == "identity" ? "identity_" + Minimum!.Value.ToString("R", CultureInfo.InvariantCulture).Replace('.', '_') : Control);
}

public sealed record ShortWindowSensitivityRun(string Run, double Signal, double? AssignedFraction, double? MeasuredFraction,
    double? StoredAssignedFraction, double? StoredMeasuredFraction);

public sealed record ShortWindowSensitivityFamily(string Key, string Label, int FamilyId, IReadOnlyList<int> SourceUserIds, string Kind,
    double? StoredMean, double? Mean, double? SampleSd, double? StoredMeasuredMean, double? MeasuredMean, int AvailableRuns,
    IReadOnlyList<ShortWindowSensitivityRun> Runs)
{
    public double? ChangePoints => 100 * (Mean - StoredMean);
    public double? MeasuredChangePoints => 100 * (MeasuredMean - StoredMeasuredMean);
}

public sealed class ShortWindowProjectPoint
{
    public ShortWindowSensitivityCut Cut { get; set; } = new("stored_gate", "off", null, .8);
    public List<ShortWindowSensitivityFamily> Families { get; set; } = new();
    public double? LargestFamilyChangePoints { get; set; }
    public string LargestFamilyKey { get; set; } = "";
    public double? LargestMeasuredFamilyChangePoints { get; set; }
    public double? GenusRecoveryPercent { get; set; }
    public double? GenusWrongPercent { get; set; }
    public Dictionary<string, double?> GenusRecoveryRoutes { get; set; } = new();
    public int GenusRuns { get; set; }
    public string GenusStatus { get; set; } = "";
    public HomologyOptions Options { get; set; } = new();
}

public sealed class ShortWindowProjectSensitivityResult
{
    public string SeriesSelection { get; set; } = "both";
    public int FormatVersion { get; set; } = 1;
    public string SourceProjectSha256 { get; set; } = "";
    public string PublicStudyInputSha256 { get; set; } = "";
    public string MembershipSha256 { get; set; } = "";
    public HomologyOptions StoredOptions { get; set; } = new();
    public HomologyShortWindowEvidenceScope AppliedScope { get; set; }
    public WithholdingLadderPlan Plan { get; set; } = new();
    public bool? FrozenRowReproducesStored { get; set; }
    public List<string> Notices { get; set; } = new();
    public List<ShortWindowProjectPoint> Points { get; set; } = new();
    public string Method { get; set; } = ShortWindowProjectSensitivity.Method;
}

public static class ShortWindowProjectSensitivity
{
    public const string Method = "D177 project sensitivity: same stored measured isotope-envelope representatives and curated families; no extraction, identification, recalibration or saved-setting change. "
        + "Every identity cut is a study option. stored_gate keeps the recorded general identity gate; lowered_gate uses min(stored gate, cut), a second parameter. "
        + "All other stored science options and Rule A selection remain fixed. Rule B retains its recorded scope, or uses the frozen identified-only scope when the saved rule was OFF. "
        + "Native attribution and the native withholding ladder execute each parameter set. Full-database composition reuses the ladder's full-database search and native run-share builder. "
        + "Effective panel keys collapse complete candidate memberships before family-unique credit, as the composition table does. "
        + "Family means are arithmetic means of per-run assigned-family shares; measured-envelope means are separate. Missing families in a completed new native study get supported zero rows, never invented denominators. "
        + "The largest family change is the maximum absolute assigned-share mean difference from the stored composition among noncontaminant, nonconflict family rows, in percentage points. "
        + "Genus recovery and wrong-family fractions pool source UserID families within each run and then average positive-base runs, exactly as ladder_summary; these remain source UserIDs even when composition uses effective panel keys. The denominator is full-database family-unique signal, not accepted same-plus-wrong signal. "
        + "The full source file and its study input copy remain byte-identical. Stored or separately retrieved lineages determine the same native plan for every cut; unsupported genus measurements remain unavailable.";

    public static IReadOnlyList<ShortWindowSensitivityCut> Cuts(ShortWindowCalibrationResult panel, double storedGate, string seriesSelection = "both")
    {
        if (!panel.IdentitySensitivity) throw new ArgumentException("Supply the completed public identity sensitivity, not a sparse calibration grid.");
        var cuts = panel.Curve.Where(p => p.Rule?.Form == HomologyShortWindowEvidenceForm.ShortWindowIdentity)
            .Select(p => p.Rule!.Minimum).Concat(ShortWindowCalibration.SensitivityReferenceFloors).Where(v => v is >= .5 and <= 1).Distinct().Order().ToArray();
        var result = new List<ShortWindowSensitivityCut>();
        string[] selected = seriesSelection switch
        {
            "both" => new[] { "stored_gate", "lowered_gate" },
            "stored_gate" or "lowered_gate" => new[] { seriesSelection },
            _ => throw new ArgumentException("Series must be both, stored_gate or lowered_gate.", nameof(seriesSelection)),
        };
        foreach (string series in selected)
        {
            result.Add(new(series, "off", null, storedGate));
            result.AddRange(cuts.Select(cut => new ShortWindowSensitivityCut(series, "identity", cut,
                series == "stored_gate" ? storedGate : Math.Min(storedGate, cut))));
            result.Add(new(series, "exact_only", null, storedGate));
        }
        return result;
    }

    public static ShortWindowProjectSensitivityResult Run(FamilyClusterFile project, IReadOnlyList<QuantRow> rows, QuantManifest manifest,
        WithholdingLadderPlan plan, ShortWindowCalibrationResult panel, Action<string>? progress = null,
        Action<ShortWindowSensitivityCut, WithholdingLadderResult>? completedCut = null, string seriesSelection = "both")
    {
        ArgumentNullException.ThrowIfNull(project); ArgumentNullException.ThrowIfNull(rows); ArgumentNullException.ThrowIfNull(manifest);
        if (rows.Count == 0 || manifest.FamilyMapping == null || manifest.FamilyRunShares == null)
            throw new InvalidDataException("A computed project with recorded mapping options and native family run shares is required.");
        if (manifest.FamilyRunShares.Method != FamilyCompositionStudy.RunSharesMethod)
            throw new InvalidDataException("A completed native family run-share study is required to establish the stored composition baseline.");
        var basis = ReportCompositionBasis.Select(project, manifest);
        if (basis.Studies.FamilyRunShares!.Policy != SharedPeptidePolicy.FamilyUnique)
            throw new InvalidDataException("The stored composition must use family-unique credit.");
        var stored = HomologyDefaults.ForStoredMapping(manifest.FamilyMapping);
        stored.Validate();
        int minimumHomologyLength = stored.MinimumHomologyLength ?? HomologyDefaults.StoredDeNovoMinimumLength(manifest)
            ?? new DeNovoFilterCriteria().MinLength;
        var scope = stored.ShortWindowEvidence?.Scope ?? HomologyShortWindowEvidenceDefaults.DefaultScope;
        var prepared = FamilyEnvelopeQuant.PreparePeptides(rows);
        var result = new ShortWindowProjectSensitivityResult
        {
            MembershipSha256 = FamilyStudyMembership.Fingerprint(project), PublicStudyInputSha256 = panel.InputSha256,
            StoredOptions = stored.Clone(), AppliedScope = scope, Plan = plan, SeriesSelection = seriesSelection,
        };
        if (!plan.Steps.Any(s => s.Rank == "genus"))
            result.Notices.Add("Genus recovery and wrong-family measurements are unavailable: " + string.Join(" ", plan.Notes));
        foreach (var cut in Cuts(panel, stored.MinIdentity, seriesSelection))
        {
            var options = stored.Clone(); options.MinIdentity = cut.GeneralIdentityGate;
            options.MinimumHomologyLength ??= minimumHomologyLength;
            options.ShortWindowEvidence = cut.Control switch
            {
                "off" => null,
                "identity" => new() { Form = HomologyShortWindowEvidenceForm.ShortWindowIdentity, Minimum = cut.Minimum!.Value, Scope = scope },
                "exact_only" => new() { Form = HomologyShortWindowEvidenceForm.Pam30MsPerResidue, Minimum = 100, Scope = scope },
                _ => throw new InvalidDataException("Unknown sensitivity control."),
            };
            options.Validate();
            progress?.Invoke("Sensitivity " + cut.DirectoryKey + "; general gate " + cut.GeneralIdentityGate.ToString("R", CultureInfo.InvariantCulture));
            List<ShortWindowSensitivityFamily>? families = null;
            var ladder = WithholdingLadder.RunStudy(rows, project, plan, options, log: progress,
                labels: FamilyNaming.Names(project.MyExtendedFastaItems.Where(p => !SequenceLabels.IsDecoy(p.SequenceIdentifier))),
                fullDatabase: hits =>
                {
                    var attribution = FamilyEnvelopeQuant.AttributePeptides(prepared, FamilyEnvelopeQuant.AttributeHits(hits, project));
                    var view = manifest.CopyForFamilyStudies();
                    view.FamilyRunShares = FamilyCompositionStudy.BuildRunShares(attribution, manifest.FamilyRunShares.Runs.Select(r => r.Run),
                        SharedPeptidePolicy.FamilyUnique, manifest.PerRunTic);
                    foreach (int id in project.MyExtendedFastaItems.Where(p => !SequenceLabels.IsDecoy(p.SequenceIdentifier)).Select(p => p.UserID).Distinct())
                        if (view.FamilyRunShares.Families.All(f => f.FamilyUserId != id))
                            view.FamilyRunShares.Families.Add(FamilyUnobservedStudies.ZeroShare(id, view.FamilyRunShares.Runs));
                    if (!basis.IsIdentity) view.EffectivePanelFamilies = EffectivePanelFamilyStudy.Build(attribution, hits, project,
                        manifest.FamilyRunShares.Runs.Select(r => r.Run), manifest.PerRunTic, SharedPeptidePolicy.FamilyUnique);
                    var current = ReportCompositionBasis.Select(project, view);
                    families = FamilyRows(basis, current);
                });
            if (families == null) throw new InvalidOperationException("The ladder did not expose its full-database attribution.");
            var summary = LadderSummary.Build(ladder);
            double? Value(string statistic)
            {
                string cell = summary.Single(r => r.Statistic == statistic).Value;
                return double.TryParse(cell, NumberStyles.Float, CultureInfo.InvariantCulture, out double value) && double.IsFinite(value) ? value : null;
            }
            var routes = new Dictionary<string, double?>();
            foreach (string route in new[] { "identified_contained", "identified_not_contained", "identified_homology", "de_novo" })
                routes[route] = Value("genus_recovery_" + route);
            var biggest = families.Where(f => f.Kind == "Family" && f.ChangePoints.HasValue).OrderByDescending(f => Math.Abs(f.ChangePoints!.Value))
                .ThenBy(f => f.Key, StringComparer.Ordinal).FirstOrDefault();
            var genus = plan.Steps.SingleOrDefault(s => s.Rank == "genus");
            int n = genus == null ? 0 : WithholdingLadder.RuleSensitivityRows(ladder).Single(r => r.Step == genus.Index && r.Family == null).Shares[0].RunCount;
            result.Points.Add(new()
            {
                Cut = cut, Families = families, Options = options.Clone(),
                LargestFamilyChangePoints = biggest?.ChangePoints is double change ? Math.Abs(change) : null, LargestFamilyKey = biggest?.Key ?? "",
                LargestMeasuredFamilyChangePoints = families.Where(f => f.Kind == "Family" && f.MeasuredChangePoints.HasValue)
                    .Select(f => (double?)Math.Abs(f.MeasuredChangePoints!.Value)).DefaultIfEmpty().Max(),
                GenusRecoveryPercent = routes.Values.All(v => v.HasValue) ? routes.Values.Sum(v => v!.Value) : null,
                GenusWrongPercent = Value("wrong_family_rate_after"), GenusRecoveryRoutes = routes, GenusRuns = n,
                GenusStatus = genus == null ? "Unavailable: no supported genus step. " + string.Join(" ", plan.Notes)
                    : genus.Basis + "; fallback targets=" + genus.FallbackDecidedTargets + "; unplaced targets=" + genus.UndeterminedTargets,
            });
            completedCut?.Invoke(cut, ladder);
        }
        if (result.Points.Any(p => p.Cut.Series == "stored_gate")
            && stored.ShortWindowEvidence is { Form: HomologyShortWindowEvidenceForm.ShortWindowIdentity } recorded
            && recorded.Minimum == HomologyShortWindowEvidenceDefaults.Minimum)
        {
            var frozen = result.Points.Single(p => p.Cut.Series == "stored_gate" && p.Cut.Control == "identity" && p.Cut.Minimum == recorded.Minimum);
            result.FrozenRowReproducesStored = frozen.Families.All(f =>
            {
                var baseline = basis.Studies.FamilyRunShares.Families.SingleOrDefault(s => s.FamilyUserId == f.FamilyId)
                    ?? FamilyUnobservedStudies.ZeroShare(f.FamilyId, basis.Studies.FamilyRunShares.Runs);
                return Same(f.Mean, f.StoredMean) && Same(f.MeasuredMean, f.StoredMeasuredMean) && Same(f.SampleSd, baseline.StandardDeviation)
                    && f.Runs.All(r =>
                    {
                        var old = baseline.Runs.Single(s => string.Equals(s.Run, r.Run, StringComparison.OrdinalIgnoreCase));
                        return r.Signal == old.Signal && Same(r.AssignedFraction, old.ShareOfAssignedSignal) && Same(r.MeasuredFraction, old.ShareOfMeasuredSignal)
                            && Same(r.StoredAssignedFraction, old.ShareOfAssignedSignal) && Same(r.StoredMeasuredFraction, old.ShareOfMeasuredSignal);
                    });
            });
            if (result.FrozenRowReproducesStored == false) result.Notices.Add("At the recorded frozen cut, reattribution does not reproduce every stored family mean, per-run value or sample SD; inspect the baseline differences before interpretation.");
        }
        return result;
    }

    private static bool Same(double? a, double? b) => a.HasValue == b.HasValue && (!a.HasValue || a.Value == b!.Value);

    private static List<ShortWindowSensitivityFamily> FamilyRows(ReportCompositionBasis stored, ReportCompositionBasis current)
    {
        var first = stored.Studies.FamilyRunShares!; var last = current.Studies.FamilyRunShares!;
        if (!first.Runs.Select(r => r.Run).ToHashSet(StringComparer.OrdinalIgnoreCase).SetEquals(last.Runs.Select(r => r.Run)))
            throw new InvalidDataException("Sensitivity changed the stored run universe.");
        foreach (var run in first.Runs)
            if (last.Runs.Single(r => string.Equals(r.Run, run.Run, StringComparison.OrdinalIgnoreCase)).MeasuredSignal != run.MeasuredSignal)
                throw new InvalidDataException("Sensitivity changed the measured peptide-envelope base.");
        var contaminants = current.Grouping?.Contaminants.Families.Select(f => f.FamilyUserId).ToHashSet() ?? new();
        var conflicts = current.Grouping?.ConflictFamilies.Select(f => f.Family.FamilyUserId).ToHashSet() ?? new();
        return first.Families.Select(f => f.FamilyUserId).Union(last.Families.Select(f => f.FamilyUserId)).Order().Select(id =>
        {
            var old = first.Families.SingleOrDefault(f => f.FamilyUserId == id) ?? FamilyUnobservedStudies.ZeroShare(id, first.Runs);
            var value = last.Families.SingleOrDefault(f => f.FamilyUserId == id) ?? FamilyUnobservedStudies.ZeroShare(id, last.Runs);
            var readings = last.Runs.Select(run =>
            {
                var a = old.Runs.Single(r => string.Equals(r.Run, run.Run, StringComparison.OrdinalIgnoreCase));
                var b = value.Runs.Single(r => string.Equals(r.Run, run.Run, StringComparison.OrdinalIgnoreCase));
                return new ShortWindowSensitivityRun(run.Run, b.Signal, b.ShareOfAssignedSignal, b.ShareOfMeasuredSignal, a.ShareOfAssignedSignal, a.ShareOfMeasuredSignal);
            }).ToArray();
            return new ShortWindowSensitivityFamily(current.FamilyKey(id), current.Labels.GetValueOrDefault(id) ?? "Family " + id.ToString(CultureInfo.InvariantCulture),
                id, current.SourceUserIds.GetValueOrDefault(id) ?? new[] { id }, contaminants.Contains(id) ? "Contaminants" : conflicts.Contains(id) ? "Assignment conflicts" : "Family",
                old.MeanShare, value.MeanShare, value.StandardDeviation, old.MeanShareOfMeasuredSignal, value.MeanShareOfMeasuredSignal, value.AvailableRunCount, readings);
        }).ToList();
    }
}
