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
        + "Pfam cross-references and domain coordinates are different evidence. Coordinates fetched from InterPro retain the provider, "
        + "reported release, UTC retrieval dates, endpoints and reply hashes. When the provider reports no release, no release is invented; "
        + "the dated endpoint receipts remain available. A project's recorded homology settings apply to identified rescue and de novo attribution. "
        + "Older projects without a recorded guard reopen with it off. The rule study and withholding sensitivity name every rule set and "
        + "keep the measured peptide representatives fixed; they do not rerun identification or measure protein mass. "
        + "Changing the domain context requires current family results before export.";
}
