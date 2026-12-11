using FamilyQuant.DeNovo;
using System;
using System.Collections.Generic;
using System.Linq;

namespace FamilyQuant.Homology;

public static partial class ShortWindowCalibrationSource
{
    /// <summary>Replay deterministic preparation from retained public targets/lineages, without
    /// another fetch. Family identity is case-insensitive, as in ReferencePanelFetcher and
    /// FamilyWorld. Preserve annotation aliases as data; never merge biologically different names.</summary>
    public static void RebuildKnownAnswers(ShortWindowCalibrationInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        var canonical = input.Proteins.GroupBy(p => p.Family, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.Select(p => p.Family).OrderBy(s => s, StringComparer.Ordinal).First(), StringComparer.OrdinalIgnoreCase);
        foreach (var protein in input.Proteins)
        {
            string label = canonical[protein.Family];
            if (protein.Family != label && !input.FamilyLabelAliases.Contains(new(protein.Family, label)))
                input.FamilyLabelAliases.Add(new(protein.Family, label));
            protein.Family = label;
        }
        input.FamilySizes = input.Proteins.GroupBy(p => p.Family, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.Count(), StringComparer.Ordinal);
        foreach (string key in new[] { "Ambiguous digest peptide/source pairs", "Source entries without recorded genus lineage",
            "Cross-family exact peptide sequences", "Cross-family exact peptide/source pairs", "Within-family duplicate source pairs present" }) input.Excluded.Remove(key);
        void Count(string key, int amount = 1) => input.Excluded[key] = input.Excluded.GetValueOrDefault(key) + amount;
        input.Peptides.Clear();
        foreach (var protein in input.Proteins)
        {
            if (input.Lineages.Find(protein.TaxonId)?.Path.Any(n => n.Rank == input.Rank) != true)
            { Count("Source entries without recorded genus lineage"); continue; }
            foreach (string sequence in TrypticPeptides(protein.Sequence))
            {
                if (!DeNovoReconciler.TryNormalizeSequenceIgnoringPtm(sequence, false, out string normalized) || normalized != sequence)
                { Count("Ambiguous digest peptide/source pairs"); continue; }
                input.Peptides.Add(new() { Sequence = sequence, SourceProtein = protein.Id });
            }
        }
        var keys = input.Peptides.Select(p => p.Sequence.Replace('I', 'L')).Distinct(StringComparer.Ordinal).OrderBy(s => s, StringComparer.Ordinal).ToArray();
        var index = new CompositionPeptideIndex(keys);
        var families = keys.Select(_ => new HashSet<string>(StringComparer.OrdinalIgnoreCase)).ToArray();
        foreach (var protein in input.Proteins)
            foreach (int found in index.Match(protein.Sequence)) families[found].Add(protein.Family);
        var ambiguous = keys.Where((_, i) => families[i].Count > 1).ToHashSet(StringComparer.Ordinal);
        int before = input.Peptides.Count;
        input.Peptides.RemoveAll(p => ambiguous.Contains(p.Sequence.Replace('I', 'L')));
        Count("Cross-family exact peptide sequences", ambiguous.Count);
        Count("Cross-family exact peptide/source pairs", before - input.Peptides.Count);
        Count("Within-family duplicate source pairs present", input.Peptides.Count - input.Peptides.Select(p => p.Sequence.Replace('I', 'L')).Distinct(StringComparer.Ordinal).Count());
    }
}
