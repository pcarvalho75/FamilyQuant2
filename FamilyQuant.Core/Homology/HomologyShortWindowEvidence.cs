using System;
using System.Globalization;

namespace FamilyQuant.Homology;

public enum HomologyShortWindowEvidenceForm { Pam30MsPerResidue, ShortWindowIdentity }

/// <summary>D154 Rule B. One optional hit-acceptance rule, independent of family names and taxa.
/// Null in HomologyOptions means OFF, including legacy projects. Neither form changes exact
/// I/L-folded containment. PAM scores and identity describe the reported full aligned window.</summary>
public sealed class HomologyShortWindowEvidenceOptions
{
    public const int ShortWindowMaximumLength = 10;
    public HomologyShortWindowEvidenceForm Form { get; set; }
    public double Minimum { get; set; }
    // Missing scope in a previously recorded B rule meant all routes, independently
    // of any future change to the named new-Compute default.
    public HomologyShortWindowEvidenceScope Scope { get; set; } = HomologyShortWindowEvidenceScope.AllRoutes;
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public ShortWindowEvidenceCalibrationRecord? Calibration { get; set; }
    public HomologyShortWindowEvidenceOptions Clone() => new() { Form = Form, Minimum = Minimum, Scope = Scope, Calibration = Calibration?.Clone() };
    public HomologyShortWindowEvidenceOptions WithScope(HomologyShortWindowEvidenceScope scope)
    {
        var copy = Clone(); copy.Scope = scope;
        if (copy.Calibration != null) copy.Calibration.AppliedScope = scope;
        copy.Validate(); return copy;
    }
    internal bool AppliesTo(HomologyQueryRole creditRoute) => Scope == HomologyShortWindowEvidenceScope.AllRoutes
        || creditRoute == HomologyQueryRole.Identified;

    public void Validate()
    {
        if (!Enum.IsDefined(Scope)) throw new ArgumentOutOfRangeException(nameof(Scope));
        if (!Enum.IsDefined(Form) || !double.IsFinite(Minimum)
            || Form == HomologyShortWindowEvidenceForm.ShortWindowIdentity && (Minimum < 0 || Minimum > 1))
            throw new ArgumentOutOfRangeException(nameof(Minimum), "Specify a finite evidence minimum; short-window identity must be between 0 and 1.");
        if (Calibration != null && (Calibration.Form != Form || Calibration.Minimum != Minimum))
            throw new ArgumentException("The configured evidence rule disagrees with its recorded calibration.");
        if (Calibration != null && !Enum.IsDefined(Calibration.Scope)) throw new ArgumentException("The recorded calibration scope is invalid.");
        if (Calibration?.AppliedScope is { } applied && applied != Scope) throw new ArgumentException("The applied scope disagrees with its recorded calibration receipt.");
    }

    public string Method => "D154 Rule B: " + (Form == HomologyShortWindowEvidenceForm.Pam30MsPerResidue
        ? "PAM30MS score per aligned residue >= " : "window identity for at most 10 residues >= ")
        + Minimum.ToString("R", CultureInfo.InvariantCulture) + "; scope " + HomologyShortWindowEvidenceScopes.Label(Scope)
        + "; exact I/L-folded containment is exempt";

    internal bool Accepts(string query, HomologyHit hit)
    {
        if (ExactWindow(query, hit.MatchedSubsequence)) return true;
        return Form == HomologyShortWindowEvidenceForm.Pam30MsPerResidue
            ? hit.Score / (double)hit.MatchedSubsequence.Length >= Minimum
            : hit.MatchedSubsequence.Length > ShortWindowMaximumLength || WindowIdentity(query, hit.MatchedSubsequence) >= Minimum;
    }

    internal static double WindowIdentity(string query, string window)
    {
        if (query.Length == 0 || query.Length != window.Length) return 0;
        int identical = 0;
        for (int i = 0; i < query.Length; i++)
        {
            char a = char.ToUpperInvariant(query[i]), b = char.ToUpperInvariant(window[i]);
            if ((a == 'I' ? 'L' : a) == (b == 'I' ? 'L' : b)) identical++;
        }
        // The evidence floor uses I/L equivalence even when the gate also permits K/Q.
        // Read the reported PAM-selected aligned window with that narrower equivalence.
        return identical / (double)query.Length;
    }

    internal static bool ExactWindow(string query, string window)
    {
        if (query.Length != window.Length || query.Length == 0) return false;
        for (int i = 0; i < query.Length; i++)
        {
            char a = char.ToUpperInvariant(query[i]), b = char.ToUpperInvariant(window[i]);
            if ((a == 'I' ? 'L' : a) != (b == 'I' ? 'L' : b)) return false;
        }
        return true;
    }
}
