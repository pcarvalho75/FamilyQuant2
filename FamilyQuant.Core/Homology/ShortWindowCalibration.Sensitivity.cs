using System;
using System.Collections.Generic;
using System.Linq;

namespace FamilyQuant.Homology;

public sealed record ShortWindowObservedIdentity(int Length, int Identities, double Identity, int CandidateWindows, int DistinctPeptides, int StoredGateCandidateWindows = 0);

public static partial class ShortWindowCalibration
{
    public static IReadOnlyList<double> SensitivityReferenceFloors { get; } = Array.AsReadOnly(new[] { .50, .55, .60, .65, .70, .75, .80, .81, .85, .86, .88, .89, .90, .91, .95, 1 });
    public const string SensitivityMethod = "D177 identity sensitivity: one shared offline calibration path, no refetch or source-grid mutation. "
        + "Cuts are every observed I/L window identity in a qualifying target or reversed-decoy candidate surviving at least one source-genus removal, "
        + "in 0.50-0.95, plus reference floors 0.50,0.55,0.60,0.65,0.70,0.75,0.80,0.81,0.85,0.86,0.88,0.89,0.90,0.91,0.95,1. OFF is no Rule B; PAM100 is a separate exact-only control, rejecting nonexact windows of every length. "
        + "Identity 1 still leaves windows above ten residues unaffected, so it is not itself the all-length exact-only control. "
        + "stored_gate preserves the input's general identity gate; lowered_gate changes that additional parameter to min(stored gate, cut). Both share the unchanged stored-gate OFF and exact-only baselines. "
        + "The general gate measures the best identity window anywhere in a protein; Rule B reads the PAM-selected window, which may have fewer identities. Flatness below the gate is audited, never assumed. "
        + "Identity is k/n: identical I/L-folded residues divided by the entire PAM-selected aligned window length, from HomologyShortWindowEvidenceOptions.WindowIdentity. "
        + "For n<=10 the possible values are the integer ratios 0/n through n/n, restricted here to the lengths and windows actually observed. "
        + "In particular 8/9=0.8888888888888888 passes 0.88 and fails 0.89; 7/8=0.875 fails both, while 9/10=0.9 passes both. "
        + "This is why 0.88 and 0.89 need not have the same outcomes despite windows being at most ten residues. "
        + "Windows above ten residues are unaffected by identity cuts; exact I/L containment is exempt. Candidate counts in identity_windows.csv are distinct query/protein windows before competition, not calibration outcome weights. "
        + "The frozen 0.89 row is reported as the recorded selection, never retuned. Public calibration is measured on all routes; production Rule B is applied to identified peptides only.";

    private static List<ShortWindowObservedIdentity> ObserveIdentities(
        IReadOnlyDictionary<string, IReadOnlyList<HomologyHit>> targets, IReadOnlyDictionary<string, IReadOnlyList<HomologyHit>> decoys,
        IReadOnlyDictionary<string, IReadOnlySet<string>[]> contexts, int minimumLength, double storedGate)
    {
        var observed = new List<(string Query, int Length, int Identical, double Identity, bool Stored)>();
        foreach (var pair in targets)
        {
            string query = pair.Key;
            foreach (var hit in pair.Value.Concat(decoys[query]))
            {
                int length = hit.MatchedSubsequence.Length;
                if (length < minimumLength || length > HomologyShortWindowEvidenceOptions.ShortWindowMaximumLength || length != query.Length
                    || !FamilyEnvelopeQuant.CreditsAtLength(query, hit, minimumLength)) continue;
                string origin = hit.IsDecoy ? hit.ProteinId[SequenceLabels.DecoyPrefix.Length..] : hit.ProteinId;
                if (!contexts[query].Any(withheld => !withheld.Contains(origin))) continue;
                double identity = HomologyShortWindowEvidenceOptions.WindowIdentity(query, hit.MatchedSubsequence);
                observed.Add((query, length, (int)Math.Round(identity * length), identity, hit.GateIdentityFraction >= storedGate));
            }
        }
        return observed.GroupBy(p => (p.Length, p.Identical, p.Identity)).OrderBy(g => g.Key.Length).ThenBy(g => g.Key.Identical)
            .Select(g => new ShortWindowObservedIdentity(g.Key.Length, g.Key.Identical, g.Key.Identity, g.Count(), g.Select(p => p.Query).Distinct(StringComparer.Ordinal).Count(), g.Count(p => p.Stored))).ToList();
    }

    public static bool SensitivityStoredGateIsFlatBelowGate(ShortWindowCalibrationResult result) => new[] { "all", "homology_needed" }.All(population =>
    {
        var off = result.Curve.Single(p => p.Population == population && p.Series == "stored_gate" && p.Rule == null);
        return result.Curve.Where(p => p.Population == population && p.Series == "stored_gate" && p.Rule?.Form == HomologyShortWindowEvidenceForm.ShortWindowIdentity
            && p.Rule.Minimum < result.StoredGeneralIdentityGate).All(p =>
            (p.SameFamily, p.OtherFamily, p.Shared, p.Unattributed) == (off.SameFamily, off.OtherFamily, off.Shared, off.Unattributed));
    });

    public static string SensitivityGateExplanation(ShortWindowCalibrationResult result)
    {
        int candidates = result.ObservedWindows.Where(p => p.Identity < result.StoredGeneralIdentityGate).Sum(p => p.StoredGateCandidateWindows);
        bool flat = SensitivityStoredGateIsFlatBelowGate(result);
        return "Gate audit: stored general gate " + result.StoredGeneralIdentityGate.ToString("R", System.Globalization.CultureInfo.InvariantCulture)
            + "; " + candidates + " qualifying candidate PAM windows below that gate (targets and decoys, before competition). "
            + (flat ? "The stored-gate outcome series is flat and equals OFF at every tested cut below the gate. "
                + (candidates == 0 ? "No qualifying short PAM window below the stored gate reaches Rule B. " : "Sub-gate PAM candidates do not change the aggregate outcomes at those cuts. ")
                : "The stored-gate outcome series is not flat below the general gate: the gate's best-identity window and the PAM-selected evidence window differ. ")
            + "The lowered-gate series is a separate general-gate counterfactual, not a change to either frozen constant.";
    }
}
