using System.Text.Json.Serialization;

namespace FamilyQuant.Evidence;

public sealed partial class EvidenceRecipe : IJsonOnDeserialized
{
    // An omitted Options object otherwise looks identical to an explicitly saved default object.
    // This read-only provenance flag is deliberately outside the persisted recipe contract.
    internal bool OptionsWereAbsentInStoredRecipe { get; private set; }

    void IJsonOnDeserialized.OnDeserialized() => OptionsWereAbsentInStoredRecipe = !groupingOptionsSet;
}
