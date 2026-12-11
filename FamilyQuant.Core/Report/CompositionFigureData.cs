using System;
using System.Collections.Generic;
using System.Linq;

namespace FamilyQuant.Report;

public sealed record CompositionRunValue(string Run, double? Fraction, double? IdentifiedFraction);
public sealed record CompositionFigureRow(string Key, string Label, string Kind, IReadOnlyList<int> FamilyIds,
    string Colour, IReadOnlyList<CompositionRunValue> Runs, double? Mean, double? SampleSd, double? Cv,
    double? IdentifiedMean, double? DeNovoMean, double? MeasuredMean = null);
public sealed record CompositionClosureReading(string Run, double? Numerator, double? Base, double? Fraction, string Display);
public sealed record CompositionClosureRow(string Key, string Label, IReadOnlyList<CompositionClosureReading> Runs,
    double? Mean, double? SampleSd, int AvailableRuns, string DisplayMean, string DisplaySd, string Unit, string Reason);
public sealed record CompositionInputReceipt(string Kind, string File, string Sha256, string Status);

/// <summary>One packet for drawing and tables, projected from completed native studies.</summary>
public sealed partial class CompositionFigureData
{
    public IReadOnlyList<string> Runs { get; init; } = Array.Empty<string>();
    public IReadOnlyList<CompositionFigureRow> Rows { get; init; } = Array.Empty<CompositionFigureRow>();
    public IReadOnlyList<CompositionFigureRow> AllFamilies { get; init; } = Array.Empty<CompositionFigureRow>();
    public IReadOnlyList<CompositionClosureRow> Closure { get; init; } = Array.Empty<CompositionClosureRow>();
    public IReadOnlyList<CompositionInputReceipt> Inputs { get; init; } = Array.Empty<CompositionInputReceipt>();
    public IReadOnlyList<string> Notices { get; init; } = Array.Empty<string>();
    public int TopN { get; init; }

    public IReadOnlyList<CompositionOwnershipCount> ExcludedOwnership { get; init; } = Array.Empty<CompositionOwnershipCount>();
    public CompositionSubclassPartition? Subclasses { get; init; }

    public const string SideSplitNotice = "Some stored families lack identified side signal or an available run base; those bars retain total signal without an invented identified/de novo split.";

    public static CompositionFigureData Build(FamilyClusterFile project, QuantManifest manifest, int topN = 10,
        CompositionFigureInputs? inputs = null)
    {
        if (topN < 1 || topN > 100) throw new ArgumentOutOfRangeException(nameof(topN), "Top N must be 1 to 100.");
        var basis = ReportCompositionBasis.Select(project, manifest);
        var source = basis.Studies.FamilyRunShares ?? throw new InvalidOperationException("Stored native family run shares are required.");
        inputs ??= new();
        var families = FamilyRows(project, manifest, basis, topN);
        VerifyFamilyCredit(basis, families.All, inputs);
        var closure = ClosureRows(source, inputs).ToList();
        var moved = MovedOverlay(project, manifest, basis, families.All, closure, inputs);
        closure.Add(moved.Row);
        var runs = source.Runs.Select(r => r.Run).ToArray();
        closure.Add(DecoyRow(runs, inputs));
        var subclasses = SubclassPartition(basis);
        var notices = inputs.Notices.Concat(closure.Select(row => row.Reason)).Where(text => text.Length > 0).ToList();
        if (subclasses.Reason.Length > 0) notices.Add(subclasses.Reason);
        if (families.Rows.Any(row => row.Mean.HasValue && (!row.IdentifiedMean.HasValue || !row.DeNovoMean.HasValue)))
            notices.Add(SideSplitNotice);
        return new()
        {
            TopN = topN, Runs = runs, Rows = families.Rows, AllFamilies = families.All, Closure = closure,
            Inputs = inputs.Receipts, Notices = notices.Distinct(StringComparer.Ordinal).ToArray(),
            ExcludedOwnership = moved.Counts, Subclasses = subclasses.Partition,
        };
    }
}

public sealed record CompositionOwnershipCount(string Run, int UnresolvedRepresentatives, int AmbiguousMovedCandidates);
public sealed record CompositionSubclassPart(string Label, double Signal, double Fraction);
public sealed record CompositionSubclassPartition(int FamilyUserId, string Family, double Signal, IReadOnlyList<CompositionSubclassPart> Parts);
