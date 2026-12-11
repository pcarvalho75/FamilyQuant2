using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;

namespace FamilyQuant;

public partial class FamilyClusterFile
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<ReferenceComposition>? ReferenceCompositions { get; set; }
}

public sealed class ReferenceComposition
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "";
    /// <summary>Short one- or two-word figure heading, independent of the full reference name.</summary>
    public string FigureTitle { get; set; } = "";
    /// <summary>One-line method subtitle below the figure heading.</summary>
    public string FigureSubtitle { get; set; } = "";
    public string Citation { get; set; } = "";
    public string BasisNote { get; set; } = "";
    public string NormalizeTo { get; set; } = "IdentifiedAndDeNovo";
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? SourceReferenceId { get; set; }
    public List<ReferenceCompositionRow> Rows { get; set; } = new();
    public List<ReferenceMappingVariant> Variants { get; set; } = new();
    /// <summary>Written into the project alongside the unmodified rows; traces do not have a number.</summary>
    public double InputNumericSum => Rows.Sum(r => r.Percent ?? 0);
}

public sealed class ReferenceMappingVariant
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "";
    public string Reason { get; set; } = "";
    /// <summary>Overrides keyed by the original row label. Null explicitly unmaps a row.</summary>
    public Dictionary<string, string?> Mappings { get; set; } = new(StringComparer.Ordinal);
}

public sealed class ReferenceCompositionRow
{
    public string Label { get; set; } = "";
    /// <summary>Null means the publication printed traces, never zero or an inferred value.</summary>
    public double? Percent { get; set; }
    /// <summary>Stable panel:KEY or user:ID. Null is an explicit unmapped row.</summary>
    public string? FamilyKey { get; set; }
}

public sealed partial class GroupingSnapshot
{
    private FamilyClusterFile? referenceFile;
    private List<ReferenceComposition>? references;
    public static GroupingSnapshot CaptureReferences(FamilyClusterFile file)
    {
        var snapshot = Capture(file);
        snapshot.referenceFile = file; snapshot.references = file.ReferenceCompositions;
        return snapshot;
    }
    private bool RestoreReferences(FamilyClusterFile file)
    {
        if (referenceFile == null) return false;
        if (!ReferenceEquals(file, referenceFile)) throw new InvalidOperationException("Reference compositions belong to a different project.");
        file.ReferenceCompositions = references;
        return true;
    }
}
