using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace FamilyQuant.Homology;

public sealed record ShortWindowEvidenceCurveRecord(HomologyShortWindowEvidenceForm? Form, double? Minimum,
    int Peptides, int SameFamily, int OtherFamily, int Shared, int Unattributed);

/// <summary>The independent calibration evidence recorded with the chosen rule. Family and
/// taxon labels are data, never branches in the homology implementation.</summary>
public sealed class ShortWindowEvidenceCalibrationRecord
{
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
    public double MaximumLeakFraction { get; set; } = ShortWindowCalibration.MaximumLeakFraction;
    public int ProteinCount { get; set; }
    public int PeptideCount { get; set; }
    public Dictionary<string, int> FamilySizes { get; set; } = new();
    public Dictionary<string, int> RoutesBeforeExclusions { get; set; } = new();
    public Dictionary<string, int> RoutesAfterExclusions { get; set; } = new();
    public Dictionary<string, int> Excluded { get; set; } = new();
    public List<ShortWindowEvidenceCurveRecord> Curve { get; set; } = new();
    public HomologyShortWindowEvidenceForm Form { get; set; }
    public double Minimum { get; set; }

    public ShortWindowEvidenceCalibrationRecord Clone() => new()
    {
        Decision = Decision, Source = Source, Release = Release, TaxonomyRelease = TaxonomyRelease, Query = Query,
        RetrievedAtUtc = RetrievedAtUtc, InputSha256 = InputSha256, PeptideUnit = PeptideUnit,
        Rank = Rank, MinIdentity = MinIdentity, MinimumHomologyLength = MinimumHomologyLength,
        MaximumLeakFraction = MaximumLeakFraction,
        ProteinCount = ProteinCount, PeptideCount = PeptideCount, Form = Form, Minimum = Minimum,
        FamilySizes = new(FamilySizes, StringComparer.Ordinal), RoutesBeforeExclusions = new(RoutesBeforeExclusions, StringComparer.Ordinal),
        RoutesAfterExclusions = new(RoutesAfterExclusions, StringComparer.Ordinal), Excluded = new(Excluded, StringComparer.Ordinal), Curve = Curve.ToList(),
    };
}

public static class HomologyShortWindowEvidenceDefaults
{
    /// <summary>D154: approved public source; the calibration outcome is not yet frozen.
    /// The non-finite pending value cannot activate a production rule.</summary>
    public const double Minimum = double.NaN;

    public static HomologyShortWindowEvidenceOptions? Create()
    {
        if (!double.IsFinite(Minimum)) return null;
        using var stream = typeof(HomologyShortWindowEvidenceDefaults).Assembly.GetManifestResourceStream("FamilyQuant.ShortWindowCalibration")
            ?? throw new InvalidDataException("The frozen homology calibration record is missing.");
        var record = JsonSerializer.Deserialize<ShortWindowEvidenceCalibrationRecord>(stream)
            ?? throw new InvalidDataException("The frozen homology calibration record is empty.");
        if (record.Minimum != Minimum) throw new InvalidDataException("The homology minimum disagrees with its calibration record.");
        var rule = new HomologyShortWindowEvidenceOptions { Form = record.Form, Minimum = Minimum, Calibration = record };
        rule.Validate();
        return rule;
    }
}
