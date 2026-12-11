using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace FamilyQuant.Homology;

public sealed record ShortWindowEvidenceCurveRecord(HomologyShortWindowEvidenceForm? Form, double? Minimum,
    int Peptides, decimal SameFamily, decimal OtherFamily, decimal Shared, decimal Unattributed, string Population = "all", int GenusPairs = 0);

/// <summary>The independent calibration evidence recorded with the chosen rule. Family and
/// taxon labels are data, never branches in the homology implementation.</summary>
public sealed class ShortWindowEvidenceCalibrationRecord
{
    /// <summary>Scope used by the measured known-answer calibration, independent of a study's applied scope override.</summary>
    public HomologyShortWindowEvidenceScope Scope { get; set; } = HomologyShortWindowEvidenceScope.AllRoutes;
    /// <summary>The applied policy carried with this receipt. Null in historical records.</summary>
    public HomologyShortWindowEvidenceScope? AppliedScope { get; set; }
    public string Decision { get; set; } = "D154";
    public string Source { get; set; } = string.Empty;
    public string Release { get; set; } = string.Empty;
    public string TaxonomyRelease { get; set; } = string.Empty;
    public string Query { get; set; } = string.Empty;
    public DateTimeOffset? RetrievedAtUtc { get; set; }
    public string InputSha256 { get; set; } = string.Empty;
    public string PeptideUnit { get; set; } = string.Empty;
    public string Rank { get; set; } = "genus";
    public double MinIdentity { get; set; } = HomologyOptions.DefaultMinIdentity;
    public int MinimumHomologyLength { get; set; } = 7;
    public string SelectionBasis { get; set; } = ShortWindowCalibration.SelectionBasis;
    public double MaximumAcceptedWrongFraction { get; set; } = ShortWindowCalibration.MaximumAcceptedWrongFraction;
    public int ProteinCount { get; set; }
    public int PeptideCount { get; set; }
    public int GenusPairCount { get; set; }
    public int HomologyNeededPeptideCount { get; set; }
    public int HomologyNeededGenusPairCount { get; set; }
    public Dictionary<string, int> FamilySizes { get; set; } = new();
    public List<ShortWindowFamilyAlias> FamilyLabelAliases { get; set; } = new();
    public Dictionary<string, int> RoutesBeforeExclusions { get; set; } = new();
    public Dictionary<string, int> RoutesAfterExclusions { get; set; } = new();
    public Dictionary<string, int> Excluded { get; set; } = new();
    public List<ShortWindowEvidenceCurveRecord> Curve { get; set; } = new();
    public HomologyShortWindowEvidenceForm Form { get; set; }
    public double Minimum { get; set; }

    public ShortWindowEvidenceCalibrationRecord Clone() => new()
    {
        Scope = Scope, AppliedScope = AppliedScope, Decision = Decision, Source = Source, Release = Release, TaxonomyRelease = TaxonomyRelease, Query = Query,
        RetrievedAtUtc = RetrievedAtUtc, InputSha256 = InputSha256, PeptideUnit = PeptideUnit,
        Rank = Rank, MinIdentity = MinIdentity, MinimumHomologyLength = MinimumHomologyLength,
        SelectionBasis = SelectionBasis, MaximumAcceptedWrongFraction = MaximumAcceptedWrongFraction,
        ProteinCount = ProteinCount, PeptideCount = PeptideCount, GenusPairCount = GenusPairCount,
        HomologyNeededPeptideCount = HomologyNeededPeptideCount, HomologyNeededGenusPairCount = HomologyNeededGenusPairCount,
        Form = Form, Minimum = Minimum,
        FamilySizes = new(FamilySizes, StringComparer.Ordinal), RoutesBeforeExclusions = new(RoutesBeforeExclusions, StringComparer.Ordinal),
        FamilyLabelAliases = FamilyLabelAliases.ToList(),
        RoutesAfterExclusions = new(RoutesAfterExclusions, StringComparer.Ordinal), Excluded = new(Excluded, StringComparer.Ordinal), Curve = Curve.ToList(),
    };
}

public static class HomologyShortWindowEvidenceDefaults
{
    /// <summary>D154 default applied scope. Change only this constant if the desk changes the new-Compute default.</summary>
    public const HomologyShortWindowEvidenceScope DefaultScope = HomologyShortWindowEvidenceScope.IdentifiedOnly;
    /// <summary>D154, Swiss-Prot 2026_04: the approved union query is retained in
    /// docs/calibration/LX1-B/request.json (query SHA-256 5C7640DB08D0894D1215AB927E6EF51D8B22CDCBCC8D8E4B65DBA165A25A7B62).
    /// Genus withholding, unique-peptide means across source genera; selection on accepted
    /// homology-credit error &lt;= 1%. Minimum .89 recovers 12780/70951 with 120 wrong credits.
    /// Full source, both curves and frozen evidence are in docs/calibration/LX1-B/.</summary>
    public const double Minimum = .89;
    public const HomologyShortWindowEvidenceForm Form = HomologyShortWindowEvidenceForm.ShortWindowIdentity;
    public const string CalibrationRelease = "2026_04";
    public const string CalibrationInputSha256 = "CFFD716DA48110AE5B9C3433FFD7E7BA0C0E34D7087D2DF969CB66F11C736AC4";
    private static readonly Lazy<ShortWindowEvidenceCalibrationRecord> frozen = new(ReadRecord);

    private static ShortWindowEvidenceCalibrationRecord ReadRecord()
    {
        using var stream = typeof(HomologyShortWindowEvidenceDefaults).Assembly.GetManifestResourceStream("FamilyQuant.ShortWindowCalibration")
            ?? throw new InvalidDataException("The frozen homology calibration record is missing.");
        var record = JsonSerializer.Deserialize<ShortWindowEvidenceCalibrationRecord>(stream)
            ?? throw new InvalidDataException("The frozen homology calibration record is empty.");
        if (record.Scope != HomologyShortWindowEvidenceScope.AllRoutes || record.Minimum != Minimum || record.Form != Form || record.Release != CalibrationRelease
            || record.InputSha256 != CalibrationInputSha256 || record.SelectionBasis != ShortWindowCalibration.SelectionBasis)
            throw new InvalidDataException("The homology rule disagrees with its frozen calibration record.");
        return record;
    }

    public static HomologyShortWindowEvidenceOptions? Create()
    {
        var rule = new HomologyShortWindowEvidenceOptions { Form = Form, Minimum = Minimum, Scope = DefaultScope, Calibration = frozen.Value.Clone() };
        rule.Calibration.AppliedScope = DefaultScope;
        rule.Validate();
        return rule;
    }
}
