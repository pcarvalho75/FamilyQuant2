using FamilyQuant.Homology;
using System.Globalization;

namespace FamilyQuant;

public static class HomologyLeakRulesHelp
{
    public static string Build() => "HOMOLOGY ATTRIBUTION GUARDS\n\n"
        + "Exact sequence containment with I and L treated alike keeps its existing credit. A homology-only aligned window "
        + "that overlaps at least " + (100 * SharedDomainAttributionOptions.FixedMinimumOverlapFraction).ToString("0", CultureInfo.InvariantCulture)
        + "% of one Pfam domain instance remains shared when that domain occurs in two or more curated families. "
        + "Fragments of one instance count together without filling their gaps; separate repeated instances are not pooled. "
        + "The check uses stored positions only after their source-sequence hash matches. Missing, unfetched or mismatched positions "
        + "do not trigger it and their counts are reported, both as query/target opportunities and distinct proteins, with per-family counts.\n\n"
        + "New computations use Rule A in " + HomologyShortWindowEvidenceScopes.Label(SharedDomainAttributionDefaults.DefaultScope)
        + " scope. Identified-only applies the domain rule to identified homology rescue while de novo keeps its own gates. "
        + "Off disables Rule A explicitly; all-routes is another recorded alternative. Missing-position counts concern only routes where the recorded domain scope is active. "
        + "Saved projects retain their recorded scope; older projects without Rule A keep it off.\n\n"
        + "New computations record Rule B in " + HomologyShortWindowEvidenceScopes.Label(HomologyShortWindowEvidenceDefaults.DefaultScope)
        + " scope: at least " + HomologyShortWindowEvidenceDefaults.Minimum.ToString("R", CultureInfo.InvariantCulture)
        + " I/L-folded identity in the reported aligned window for homology windows of ten residues or fewer. Exact containment stays exempt. "
        + "This fixed minimum was selected by genus withholding on independently sourced reviewed UniProtKB/Swiss-Prot evidence, release "
        + HomologyShortWindowEvidenceDefaults.CalibrationRelease + "; its full calibration record accompanies the mapping. "
        + "The measured calibration error is specific to that known-answer panel and is not an error guarantee for another project.\n\n"
        + "An identified-only scope applies Rule B to identified homology rescue while de novo keeps its own gates. "
        + "All-routes remains available as an explicitly recorded alternative for sensitivity comparisons. "
        + "The applied scope is saved with the mapping and calibration receipt; the scope of the original measured calibration remains separately recorded. "
        + "Withholding sensitivity compares both scopes on the same stored measurements.\n\n"
        + "Pfam cross-references and domain coordinates are different evidence. Coordinates fetched from InterPro retain the provider, "
        + "reported release, UTC retrieval dates, endpoints and reply hashes. When the provider reports no release, no release is invented; "
        + "the dated endpoint receipts remain available. A project's recorded homology settings apply to identified rescue and de novo attribution. "
        + "Older projects without a recorded guard reopen with it off. The rule study and withholding sensitivity name every rule set and "
        + "keep the measured peptide representatives fixed; they do not rerun identification or measure protein mass. "
        + "Changing the domain context requires current family results before export.";
}
