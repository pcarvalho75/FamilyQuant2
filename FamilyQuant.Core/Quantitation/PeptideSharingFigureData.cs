using System;
using System.Collections.Generic;
using System.Linq;

namespace FamilyQuant;

/// <summary>PU1 manuscript figure seam: stored data in, publication drawing supplied by RC1a out.</summary>
public sealed record PeptideSharingFigureData(IReadOnlyList<PeptideSharingFigureRow> Families,
    double? ProteinUniquePercent, double? FamilyUniquePercent, double? SharedPercent,
    double? UnattributedPercent, double? ContaminantPercent)
{
    public double? AssignmentConflictPercent { get; init; }
    public const string Base = "PSM only; percent of measured identified peptide-envelope ion current; mean of runs";

    public static PeptideSharingFigureData FromStudy(PeptideSharingResult study, IReadOnlyDictionary<int, string> names)
    {
        var series = study.Series.Where(s => s.Basis == "PSM only" && s.Population == "Ion current").ToList();
        double? Mean(string rule) => 100 * series.Single(s => s.Metric == rule && !s.FamilyUserId.HasValue).Mean;
        var families = series.Where(s => s.Metric == "Family-unique" && s.FamilyUserId.HasValue).OrderByDescending(s => s.Mean)
            .ThenBy(s => s.FamilyUserId).Select(s => new PeptideSharingFigureRow(s.FamilyUserId!.Value,
                string.IsNullOrWhiteSpace(names.GetValueOrDefault(s.FamilyUserId.Value)) ? "Family " + s.FamilyUserId.Value : names[s.FamilyUserId.Value],
                100 * series.Single(p => p.FamilyUserId == s.FamilyUserId && p.Metric == "Protein-unique").Mean,
                100 * s.Mean)).ToArray();
        return new(families, Mean("Protein-unique"), Mean("Family-unique"), Mean("Shared between families"), Mean("Unattributed"), Mean("Contaminants"))
            { AssignmentConflictPercent = 100 * series.SingleOrDefault(s => s.Metric == PeptideSharingStudy.AssignmentConflicts && !s.FamilyUserId.HasValue)?.Mean };
    }
}

public sealed record PeptideSharingFigureRow(int FamilyUserId, string Name, double? ProteinUniquePercent, double? FamilyUniquePercent);
