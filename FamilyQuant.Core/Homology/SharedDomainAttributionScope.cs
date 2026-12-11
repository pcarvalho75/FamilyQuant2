using System;
using System.Text.Json.Serialization;

namespace FamilyQuant.Homology;

/// <summary>Rule A selection. Off is represented by a null rule, never an enabled rule with an Off scope.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<SharedDomainAttributionScope>))]
public enum SharedDomainAttributionScope { Off, AllRoutes, IdentifiedOnly }

public static class SharedDomainAttributionScopes
{
    public static SharedDomainAttributionScope Parse(string value) => value switch
    {
        _ when string.Equals(value, "Off", StringComparison.OrdinalIgnoreCase) => SharedDomainAttributionScope.Off,
        _ when string.Equals(value, "AllRoutes", StringComparison.OrdinalIgnoreCase) => SharedDomainAttributionScope.AllRoutes,
        _ when string.Equals(value, "IdentifiedOnly", StringComparison.OrdinalIgnoreCase) => SharedDomainAttributionScope.IdentifiedOnly,
        _ => throw new ArgumentException("SharedDomainAttributionScope must be Off, AllRoutes or IdentifiedOnly.", nameof(value)),
    };

    public static HomologyShortWindowEvidenceScope? RuleScope(SharedDomainAttributionScope selection) => selection switch
    {
        SharedDomainAttributionScope.Off => null,
        SharedDomainAttributionScope.AllRoutes => HomologyShortWindowEvidenceScope.AllRoutes,
        SharedDomainAttributionScope.IdentifiedOnly => HomologyShortWindowEvidenceScope.IdentifiedOnly,
        _ => throw new ArgumentOutOfRangeException(nameof(selection)),
    };

    public static SharedDomainAttributionScope FromRuleScope(HomologyShortWindowEvidenceScope scope) => scope switch
    {
        HomologyShortWindowEvidenceScope.AllRoutes => SharedDomainAttributionScope.AllRoutes,
        HomologyShortWindowEvidenceScope.IdentifiedOnly => SharedDomainAttributionScope.IdentifiedOnly,
        _ => throw new ArgumentOutOfRangeException(nameof(scope)),
    };

    public static void Apply(HomologyOptions options, SharedDomainAttributionScope selection)
    {
        ArgumentNullException.ThrowIfNull(options);
        options.SharedDomainAttribution = RuleScope(selection) is { } scope
            ? (options.SharedDomainAttribution ?? SharedDomainAttributionDefaults.Create()).WithScope(scope) : null;
        // Enabled scope already lives on the rule; only explicit Off needs this additional receipt.
        options.SharedDomainAttributionScope = selection == SharedDomainAttributionScope.Off ? selection : null;
    }

    public static SharedDomainAttributionScope? Recorded(HomologyOptions? options) => options?.SharedDomainAttribution is { } rule
        ? FromRuleScope(rule.Scope) : options?.SharedDomainAttributionScope;
}
