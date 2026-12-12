using FamilyQuant.Homology;
using FamilyQuant.Operations;
using System;
using System.Collections.Generic;
using System.Globalization;

namespace FamilyQuant;

public static partial class WithholdingLadder
{
    /// <summary>Runs one explicit counterfactual option snapshot through the native ladder, without
    /// constructing the standard rule grid or changing the source manifest. The optional full search
    /// observer can build native composition from the same search before its transient hits are released.</summary>
    public static WithholdingLadderResult RunStudy(IReadOnlyList<QuantRow> rows, FamilyClusterFile curation,
        WithholdingLadderPlan plan, HomologyOptions options, OperationContext? operation = null, Action<string>? log = null,
        IReadOnlyDictionary<int, string>? labels = null, Action<CurationHomologyHits>? fullDatabase = null)
    {
        ArgumentNullException.ThrowIfNull(rows); ArgumentNullException.ThrowIfNull(curation);
        ArgumentNullException.ThrowIfNull(plan); ArgumentNullException.ThrowIfNull(options);
        if (plan.Steps.Count == 0 || plan.Steps[0].WithheldIdentifiers.Count != 0)
            throw new ArgumentException("A ladder starts with the full database.", nameof(plan));
        options = options.Clone(); options.Validate();
        var result = RunWith(rows, curation, plan, options, operation, log, labels, fullDatabase);
        result.RuleKey = "study " + (options.ShortWindowEvidence is { } evidence
            ? evidence.Form + " " + evidence.Minimum.ToString("R", CultureInfo.InvariantCulture) : "OFF")
            + "; gate " + options.MinIdentity.ToString("R", CultureInfo.InvariantCulture);
        result.AppliedOptions = options.Clone(); result.MinimumHomologyLength = options.MinimumHomologyLength;
        result.MinimumHomologyLengthSource = "explicit sensitivity study option with the native project fallback";
        result.FamilyPfam = FamilyPfam(curation, new[] { result });
        result.Method += " Explicit study parameter; measured rows and source settings unchanged. " + ShortEvidenceCaption(result);
        return result;
    }
}
