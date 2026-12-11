using System;

namespace FamilyQuant.Homology;

/// <summary>D154 Rule A. Null in stored options means the rule was not applied.</summary>
public sealed record SharedDomainAttributionOptions
{
    public const string CurrentVersion = "D154 shared-domain windows v1";
    public const double FixedMinimumOverlapFraction = 0.5;
    public string Version { get; init; } = CurrentVersion;
    public double MinimumOverlapFraction { get; init; } = FixedMinimumOverlapFraction;
    // Missing in historical records means the original all-routes rule, regardless of today's default.
    public HomologyShortWindowEvidenceScope Scope { get; init; } = HomologyShortWindowEvidenceScope.AllRoutes;
    public SharedDomainAttributionOptions WithScope(HomologyShortWindowEvidenceScope scope)
    { var copy = this with { Scope = scope }; copy.Validate(); return copy; }
    public bool AppliesTo(HomologyQueryRole creditRoute) => Scope == HomologyShortWindowEvidenceScope.AllRoutes || creditRoute == HomologyQueryRole.Identified;

    public void Validate()
    {
        if (Version != CurrentVersion || MinimumOverlapFraction != FixedMinimumOverlapFraction)
            throw new ArgumentException("The recorded shared-domain rule version or overlap threshold is unsupported.");
        if (!Enum.IsDefined(Scope)) throw new ArgumentOutOfRangeException(nameof(Scope));
    }
}

public static class SharedDomainAttributionDefaults
{
    // D170: Rule A is Off for new computations. Stored rules retain their recorded scope.
    public const SharedDomainAttributionScope DefaultScope = SharedDomainAttributionScope.Off;
    public static SharedDomainAttributionOptions? Create() => SharedDomainAttributionScopes.RuleScope(DefaultScope) is { } scope
        ? new() { Scope = scope } : null;
}
