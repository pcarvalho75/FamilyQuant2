using System;

namespace FamilyQuant.Homology;

/// <summary>D154 Rule A. Null in stored options means the rule was not applied.</summary>
public sealed record SharedDomainAttributionOptions
{
    public const string CurrentVersion = "D154 shared-domain windows v1";
    public const double FixedMinimumOverlapFraction = 0.5;
    public string Version { get; init; } = CurrentVersion;
    public double MinimumOverlapFraction { get; init; } = FixedMinimumOverlapFraction;

    public void Validate()
    {
        if (Version != CurrentVersion || MinimumOverlapFraction != FixedMinimumOverlapFraction)
            throw new ArgumentException("The recorded shared-domain rule version or overlap threshold is unsupported.");
    }
}
