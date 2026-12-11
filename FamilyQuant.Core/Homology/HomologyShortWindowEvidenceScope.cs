using System;

namespace FamilyQuant.Homology;

public enum HomologyShortWindowEvidenceScope { AllRoutes, IdentifiedOnly }

public static class HomologyShortWindowEvidenceScopes
{
    public static string Label(HomologyShortWindowEvidenceScope scope) => scope switch
    {
        HomologyShortWindowEvidenceScope.AllRoutes => "all-routes",
        HomologyShortWindowEvidenceScope.IdentifiedOnly => "identified-only",
        _ => throw new ArgumentOutOfRangeException(nameof(scope)),
    };

    public static HomologyShortWindowEvidenceScope Parse(string value, string optionName = "ShortWindowEvidenceScope") => value switch
    {
        _ when string.Equals(value, nameof(HomologyShortWindowEvidenceScope.AllRoutes), StringComparison.OrdinalIgnoreCase) => HomologyShortWindowEvidenceScope.AllRoutes,
        _ when string.Equals(value, nameof(HomologyShortWindowEvidenceScope.IdentifiedOnly), StringComparison.OrdinalIgnoreCase) => HomologyShortWindowEvidenceScope.IdentifiedOnly,
        _ => throw new ArgumentException(optionName + " must be AllRoutes or IdentifiedOnly.", nameof(value)),
    };
}
