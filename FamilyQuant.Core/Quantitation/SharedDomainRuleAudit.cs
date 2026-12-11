using FamilyQuant.Evidence.Positions;
using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace FamilyQuant;

public sealed class SharedDomainRuleAudit
{
    public string Version { get; init; } = Homology.SharedDomainAttributionOptions.CurrentVersion;
    public double MinimumOverlapFraction { get; init; } = Homology.SharedDomainAttributionOptions.FixedMinimumOverlapFraction;
    public int HomologyTargetHits { get; init; }
    public int NoPositionsTargetHits { get; init; }
    public int SharedDomainQueries { get; init; }
    public int MovedToSharedQueries { get; init; }
    public IReadOnlyDictionary<int, int> NoPositionsByFamily { get; init; } = new Dictionary<int, int>();
    public IReadOnlyList<SharedDomainPositionSource> PositionSources { get; init; } = Array.Empty<SharedDomainPositionSource>();
    [JsonIgnore] public IReadOnlyList<SharedDomainQueryAudit> Queries { get; init; } = Array.Empty<SharedDomainQueryAudit>();
}

public sealed record SharedDomainPositionSource(string Protein, int FamilyUserId, string Status, PositionEvidenceSource? Source);
public sealed record SharedDomainQueryAudit(string Side, string Sequence, int HomologyTargetHits, int NoPositionsTargetHits,
    bool SharedByDomain, bool MovedToShared, IReadOnlyList<string> SharedPfam, IReadOnlyDictionary<int, int> NoPositionsByFamily);
