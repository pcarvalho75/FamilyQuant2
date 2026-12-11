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
    /// <summary>D154 calibration outcome is pending. No production minimum is frozen or
    /// enabled. This non-finite sentinel cannot be used as an accepted configured minimum.</summary>
    public const double PendingCalibratedMinimum = double.NaN;

    public HomologyShortWindowEvidenceForm Form { get; set; }
    public double Minimum { get; set; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public ShortWindowEvidenceCalibrationRecord? Calibration { get; set; }
    public HomologyShortWindowEvidenceOptions Clone() => new() { Form = Form, Minimum = Minimum, Calibration = Calibration?.Clone() };

    public void Validate()
    {
        if (!Enum.IsDefined(Form) || !double.IsFinite(Minimum)
            || Form == HomologyShortWindowEvidenceForm.ShortWindowIdentity && (Minimum < 0 || Minimum > 1))
            throw new ArgumentOutOfRangeException(nameof(Minimum), "Specify a finite evidence minimum; short-window identity must be between 0 and 1.");
        if (Calibration != null && (Calibration.Form != Form || Calibration.Minimum != Minimum))
            throw new ArgumentException("The configured evidence rule disagrees with its recorded calibration.");
    }

    public string Method => "D154 Rule B: " + (Form == HomologyShortWindowEvidenceForm.Pam30MsPerResidue
        ? "PAM30MS score per aligned residue >= " : "window identity for at most 10 residues >= ")
        + Minimum.ToString("R", CultureInfo.InvariantCulture) + "; exact I/L-folded containment is exempt";

    internal bool Accepts(string query, HomologyHit hit)
    {
        if (ExactWindow(query, hit.MatchedSubsequence)) return true;
        return Form == HomologyShortWindowEvidenceForm.Pam30MsPerResidue
            ? hit.Score / (double)hit.MatchedSubsequence.Length >= Minimum
            : hit.MatchedSubsequence.Length > ShortWindowMaximumLength || WindowIdentity(query, hit.MatchedSubsequence) >= Minimum;
    }

    private static double WindowIdentity(string query, string window)
    {
        if (query.Length == 0 || query.Length != window.Length) return 0;
        int identical = 0;
        for (int i = 0; i < query.Length; i++)
        {
            char a = char.ToUpperInvariant(query[i]), b = char.ToUpperInvariant(window[i]);
            if ((a == 'I' ? 'L' : a) == (b == 'I' ? 'L' : b)) identical++;
        }
        // The identity prefilter may use K/Q equivalence or a different best-identity offset.
        // D154's evidence floor describes this reported PAM-selected aligned window instead.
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
