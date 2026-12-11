using System.Collections.Generic;

namespace FamilyQuant;

/// <summary>PU1 measured-envelope comparison, separate from primary family quantities.</summary>
public sealed class PeptideSharingResult : IFamilyMembershipStudy
{
    public int FormatVersion { get; set; } = 1;
    public string? MembershipSha256 { get; set; }
    public string Method { get; set; } = string.Empty;
    public string ProteinSetSha256 { get; set; } = string.Empty;
    public string QuantSha256 { get; set; } = string.Empty;
    public string? PanelMapSha256 { get; set; }
    public bool UsesPanelFamilies { get; set; }
    public string DeNovoHitSource { get; set; } = string.Empty;
    public string FamilyAttributionSource { get; set; } = string.Empty;
    public string SearchOptionsSha256 { get; set; } = string.Empty;
    public Homology.HomologyOptions FamilySearchOptions { get; set; } = new();
    public Homology.HomologyOptions DeNovoSearchOptions { get; set; } = new();
    public Dictionary<string, List<string>> DeNovoBestProteinIds { get; set; } = new();
    public List<PeptideSharingRepresentative> Representatives { get; set; } = new();
    public List<PeptideSharingSeries> Series { get; set; } = new();
    public Dictionary<int, string> ColourKeys { get; set; } = new();
    public List<FamilyColourRank> ColourRanking { get; set; } = new();
    public List<int> AssignmentConflictFamilyIds { get; set; } = new();
}

public sealed class PeptideSharingRepresentative
{
    public string Run { get; set; } = string.Empty;
    public string Side { get; set; } = string.Empty;
    public string Sequence { get; set; } = string.Empty;
    public string Peptidoform { get; set; } = string.Empty;
    public int Charge { get; set; }
    public double Envelope { get; set; }
    public int ProteinCount { get; set; }
    public List<int> Families { get; set; } = new();
}

public sealed class PeptideSharingSeries
{
    public string Basis { get; set; } = string.Empty;
    public string Population { get; set; } = string.Empty;
    public int? FamilyUserId { get; set; }
    public string Metric { get; set; } = string.Empty;
    public string Unit { get; set; } = "%";
    public bool AcrossRuns { get; set; }
    public List<PeptideSharingReading> Runs { get; set; } = new();
    public double? Mean { get; set; }
    public double? SampleSd { get; set; }
}

public sealed class PeptideSharingReading
{
    public string Run { get; set; } = string.Empty;
    public double Numerator { get; set; }
    public double Base { get; set; }
    public double? Fraction { get; set; }
}
