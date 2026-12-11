using System.Linq;

namespace FamilyQuant.Homology;

/// <summary>Current Compute policy versus explicitly recorded legacy policy. A missing Science
/// field in an old saved project continues to mean OFF, never today's default.</summary>
public static class HomologyDefaults
{
    public static HomologyOptions ForNewCompute() => new()
    {
        SharedDomainAttribution = SharedDomainAttributionDefaults.Create(),
        SharedDomainAttributionScope = SharedDomainAttributionDefaults.DefaultScope == SharedDomainAttributionScope.Off ? SharedDomainAttributionScope.Off : null,
        ShortWindowEvidence = HomologyShortWindowEvidenceDefaults.Create(),
        Science = new()
        {
            QueryRole = HomologyQueryRole.DeNovo,
            ScoreTier = new() { Enabled = true, MaximumPamScoreDrop = 0 },
        },
    };

    public static HomologyOptions ForStoredMapping(FamilyMappingProvenance? mapping) => new()
    {
        MinIdentity = mapping?.MinIdentity ?? HomologyOptions.DefaultMinIdentity,
        Science = mapping?.Science?.AnyEnabled == true ? mapping.Science.Clone() : null,
        MinimumHomologyLength = mapping?.MinimumHomologyLength,
        SharedDomainAttribution = mapping?.SharedDomainAttribution is { } rule ? rule with { } : null,
        SharedDomainAttributionScope = mapping?.SharedDomainAttributionScope,
        ShortWindowEvidence = mapping?.ShortWindowEvidence?.Clone(),
    };

    /// <summary>The de novo minimum length a project recorded at Quantify (the stored source score distributions,
    /// else the legacy distribution), or null when it recorded none.</summary>
    public static int? StoredDeNovoMinimumLength(QuantManifest? manifest) =>
        manifest?.DeNovoSourceScoreDistributions?.FirstOrDefault()?.MinLength ?? manifest?.DeNovoScoreDistribution?.MinLength;
}
