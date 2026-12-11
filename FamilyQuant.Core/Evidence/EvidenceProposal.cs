using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace FamilyQuant.Evidence
{
    public enum EvidenceTier
    {
        Unassigned,
        UniProtFamily,
        ReviewedNeighbour,
        LearnedMarker,
        UnannotatedNeighbour,
        AddedByHand,
    }

    public sealed class EvidenceClassificationOptions : IJsonOnDeserialized
    {
        private IReadOnlyList<string> scopeTerms = Array.Empty<string>();
        private double annotatedIdentityPercent = 60, unannotatedIdentityPercent = 70, markerVoteFraction = 0.8;
        private int minQueryAlignedPercent = 70, recordedMembers;

        public IReadOnlyList<string> ScopeTerms { get => scopeTerms; init { scopeTerms = value; recordedMembers |= 1; } }
        public double AnnotatedIdentityPercent { get => annotatedIdentityPercent; init { annotatedIdentityPercent = value; recordedMembers |= 2; } }
        public double UnannotatedIdentityPercent { get => unannotatedIdentityPercent; init { unannotatedIdentityPercent = value; recordedMembers |= 4; } }
        public int MinQueryAlignedPercent { get => minQueryAlignedPercent; init { minQueryAlignedPercent = value; recordedMembers |= 8; } }
        public double MarkerVoteFraction { get => markerVoteFraction; init { markerVoteFraction = value; recordedMembers |= 16; } }

        // Loading remains compatible for general callers. LO1 separately refuses values filled by
        // deserialization defaults. No wire field is added and explicit default values count as recorded.
        internal IReadOnlyList<string> MissingRecordedMembers { get; private set; } = Array.Empty<string>();

        void IJsonOnDeserialized.OnDeserialized()
        {
            if (recordedMembers == 31) return;
            var missing = new List<string>();
            if ((recordedMembers & 1) == 0) missing.Add(nameof(ScopeTerms));
            if ((recordedMembers & 2) == 0) missing.Add(nameof(AnnotatedIdentityPercent));
            if ((recordedMembers & 4) == 0) missing.Add(nameof(UnannotatedIdentityPercent));
            if ((recordedMembers & 8) == 0) missing.Add(nameof(MinQueryAlignedPercent));
            if ((recordedMembers & 16) == 0) missing.Add(nameof(MarkerVoteFraction));
            MissingRecordedMembers = missing.AsReadOnly();
        }
    }

    public sealed class EvidenceFlag
    {
        public string Code { get; init; } = string.Empty;
        public string Message { get; init; } = string.Empty;
    }

    public sealed class EvidenceProteinProposal
    {
        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        public EvidenceProteinProposal? AutomaticEvidence { get; init; }
        public int ProteinIndex { get; init; }
        public string Identifier { get; init; } = string.Empty;
        public int PreviousFamilyId { get; init; }
        public string Family { get; init; } = string.Empty;
        public EvidenceTier Tier { get; init; }
        public string Reason { get; init; } = string.Empty;
        public bool HasScopeAnnotation { get; init; }
        public NearestNeighbour? Neighbour { get; init; }
        public IReadOnlyList<EvidenceFlag> Flags { get; init; } = Array.Empty<EvidenceFlag>();
        public bool SuggestedSelected => Tier == EvidenceTier.AddedByHand || Tier != EvidenceTier.Unassigned && Flags.Count == 0;
    }

    public sealed class EvidenceFamilyProposal
    {
        public string Family { get; init; } = string.Empty;
        public string SuggestedName { get; init; } = string.Empty;
        public int Proteins { get; init; }
        public int ReviewedProteins { get; init; }
    }

    public sealed class EvidenceDomainMarker
    {
        public string Accession { get; init; } = string.Empty;
        public string Name { get; init; } = string.Empty;
        public string Family { get; init; } = string.Empty;
        public int FamilyCarriers { get; init; }
        public int AllCarriers { get; init; }
        public int LabelledCarriers { get; init; }
        public double VoteFraction => LabelledCarriers == 0 ? 0 : (double)FamilyCarriers / LabelledCarriers;
    }

    public sealed class EvidenceProposal
    {
        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        public IReadOnlyList<EvidenceManualChoice>? ManualChoices { get; init; }
        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        public PanelEvidenceContext? PanelContext { get; init; }
        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        public IReadOnlyList<Panels.PanelProteinAssignment>? PanelAssignments { get; init; }
        public string SourceFingerprint { get; init; } = string.Empty;
        public EvidenceClassificationOptions Options { get; init; } = new EvidenceClassificationOptions();
        public IReadOnlyList<EvidenceProteinProposal> Proteins { get; init; } = Array.Empty<EvidenceProteinProposal>();
        public IReadOnlyList<EvidenceFamilyProposal> Families { get; init; } = Array.Empty<EvidenceFamilyProposal>();
        public IReadOnlyList<EvidenceDomainMarker> Markers { get; init; } = Array.Empty<EvidenceDomainMarker>();
    }
}
