using System.Globalization;

namespace FamilyQuant.Evidence;

public static class PanelEvidenceHelp
{
    public static string Build()
    {
        var options = new EvidenceClassificationOptions();
        return "PANEL FAMILIES BY EVIDENCE\n\n"
            + EvidenceScopeHelp.Build() + "\n"
            + EvidenceOutsideScopeHelp.Build() + "\n"
            + EvidenceReviewTerms.Text + "\n"
            + "The panel defines user keys, names, decisions and domain lists. Family names in the program do not decide membership.\n\n"
            + "Reviewed entries in the user scope connect source family annotations and observed domain combinations to panel families. "
            + "The panel list with the most distinct matching domains supplies a candidate; accompanying domains distinguish a shared domain. "
            + "Equal support is ambiguous. Every ambiguous link is listed with its candidates and supporting reviewed accessions. "
            + "Choose a family or leave that context outside the panel, then update the proposal. Choices are stored in the project and recipe.\n\n"
            + "In scope with a source family: use its evidence-derived or confirmed panel link. Several source memberships may join one panel family only when all their links agree. "
            + "Otherwise use the nearest reviewed entry in scope at " + options.AnnotatedIdentityPercent.ToString("0.##", CultureInfo.InvariantCulture)
            + "% identity with a scope annotation, or " + options.UnannotatedIdentityPercent.ToString("0.##", CultureInfo.InvariantCulture)
            + "% without one. " + NearestReviewed.CoverageRuleText(options.MinQueryAlignedPercent) + " "
            + "Self entries and isoforms cannot supply their own labels. Conflicting equally close labels are refused. "
            + "Without a scope annotation, compatible observed domains are also required, with no conflicting domain evidence.\n\n"
            + "A protein without qualifying evidence stays outside panel families. There is no domain-only fallback. "
            + "Excluded rows stay outside; merged rows follow the user's target key. Quantify and Report under others remain distinct panel decisions. "
            + "Review proposals before applying. One locked, undoable transaction stores grouping and link choices; the saved recipe reproduces them offline.\n\n"
            + "Curation leave-one-out checks a copy of a saved project against its stored reviewed source annotations and family list, using the recorded grouping options. "
            + "It hides each protein's source family and excludes its entry and isoforms from training. Counts include right, wrong, abstained and unscorable answers; "
            + "a shared Pfam domain marks a wrong answer for interpretation without changing its outcome. When recorded quantitation can be attributed to one protein, "
            + "the check also reports signal-weighted fractions and that protein's share of its family's family-unique signal. Ambiguous signal is not split; "
            + "proteins with no attributable signal are stated explicitly. The summary states the scorable count as right plus wrong plus abstained, excluding unscorable proteins. "
            + "CSV tables and a workbook give the same readings. This is agreement with stored curation, not an independent biological truth test.\n\n"
            + "Stored study summaries (--study-summary) state list rows reached, pooled de novo signal among all family signal, CV extrema below the selected top N and report display names beside curation names. "
            + "Automatic sequence-cluster counts require their recorded source, identity and grouping provenance; later word or keyword regrouping makes the initial count unavailable. "
            + "The sister-resolution summary counts family joins supported only by listed domains, including a holder that stays in place. "
            + "Use --sister-moves-summary <sister_families_moved.csv> <fresh-outdir> to summarize the stored native move list without repeating any joins. "
            + "Its CSV, text and hash receipt distinguish a completed zero count from NA with a reason for missing or invalid records.";
    }
}
