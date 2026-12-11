namespace FamilyQuant;

public static class ReferenceComparisonHelp
{
    public const string Text = "Compare with a published composition stores a raw published percentage table, its citation and basis in the results project. "
        + "On Results, choose Compare with a published composition, add a reference, type or paste label and percent rows, and select a project family for each row. "
        + "The mapping list uses panel families when a panel is present, otherwise database families. An empty mapping explicitly leaves a row out. "
        + "Several rows can map to one family; their numeric percentages are summed visibly. Percentages must be finite and at least zero. "
        + "Labels must be unique and at least two distinct families must be mapped. Type traces when a publication reports presence without a value; traces is never zero and never enters metrics. "
        + "Input totals are preserved even if they differ from 100. Every output prints their numeric sum and warns if it differs from 100 by more than one percentage point. "
        + "Choose Normalize to explicitly. FamilyQuant uses its report's arithmetic mean of per-run family shares on that base. Only families with a positive FamilyQuant value and positive summed reference percent enter. "
        + "Both profiles are rescaled to 100 over those common families. Rescaling removes the base's total, but different per-run denominators can still change weighting. "
        + "Profile overlap is the sum of the smaller percentage for each common family. Spearman rho compares average ranks for ties; it is not computed for n below three or constant ranks. "
        + "Differences are FamilyQuant minus reference in percentage points; ratios divide their rescaled values. All input rows, mappings and exclusions remain visible. "
        + "A family in assignment conflict is excluded with the reason assignment conflict. It is not entered as zero and it is not described as missing from the project. "
        + "Add a named mapping variant when a biological or measurement difference justifies leaving rows unmapped or mapping them differently. "
        + "A variant preserves the same raw values, stores its reason and computes separate metrics. Edit and Remove operate on the draft; Save references applies one Undo step. "
        + "File > Save or Save as keeps references, variants and colours in .fqproj. Save families as (.fcf) leaves them out. "
        + "Preview compares up to two references per figure with common-family donuts and a joined dot plot. Its common set can differ from the pairwise metric sets; n is printed for each. "
        + "Hover a family to highlight it across all views and see its percentage. Export publication figure writes matching SVG, PNG and PDF; use 85 or 175 mm width, an explicit PNG DPI, at least 6 pt text at 85 mm and 7 pt at 175 mm. "
        + "The publication caption names reference bases, citations, variant reasons and the common-family rescaling. A FamilyQuant whisker, when complete per-run shares exist, spans the rescaled headline point plus or minus one sample SD of run-wise shares after each run is rescaled to the figure's common families. "
        + "The HTML report has native interactive charts and the exact tables. Word has the table and static figure; the workbook and CSV preserve the same rows and numbers. "
        + "For a reproducible run use FamilyQuant.Tests.exe --reference-comparison input.fqproj reference.csv fresh-output-folder. TSV is also accepted. "
        + "The input project is never overwritten. The command adds the reference to a copy, writes comparison.docx, comparison.html, comparison_supplement.xlsx and companion CSV files, "
        + "writes publication SVG/PNG/PDF figures and saves reference_copy.fqproj. Use that copy as the next input to add another reference. "
        + "CSV metadata lines have two fields: #name,Reference name; #citation,Free text; #basis,Percent basis and notes; optional #normalize_to,IdentifiedAndDeNovo. "
        + "Supported base keys are CreditedFamilies, IdentifiedOnly, IdentifiedAndDeNovo (default), DetectorEnvelopes and Tic. "
        + "Then write the header label,percent,family (category is also accepted as the first heading) and one row per published category, for example Category A,60,1 and Category B,40,2. "
        + "Family accepts an unambiguous abbreviation, name, database User ID, panel:KEY or user:ID. Leave the third field empty for an unmapped row. "
        + "Use a decimal point and CSV quotes around commas, quotes or line breaks. With TSV, replace field-separating commas by tabs; the family column is optional. "
        + "Optional mapping variants are header lines #variant,Variant name,Reason followed by #unmap,Exact row label or #map,Exact row label,Family. "
        + "Put these before the row header. Rows remain raw; no published percentage is guessed, rounded to force closure or silently discarded.";
}
