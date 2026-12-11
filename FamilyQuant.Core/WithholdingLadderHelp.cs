namespace FamilyQuant;

/// <summary>The withholding ladder's Help paragraph, in general terms.</summary>
public static class WithholdingLadderHelp
{
    public const string Text =
        "WITHHOLDING LADDER (A CHECK, NOT A RESULTS VIEW)\n" +
        "The withholding ladder asks how family attribution holds when the sample's own sequences are missing from the database, as for a species with an incomplete sequence database. " +
        "It runs from the test program (FamilyQuant.Tests --withholding-ladder) on a copy of a computed project, and keeps every measured peptide feature and the families of the full curation. " +
        "Step by step up the sample's lineage (species, genus and subfamily, from UniProt taxonomy), it withholds the proteins of that taxon from attribution only and attributes the same features again. " +
        "An identified peptide keeps the usual rule while a protein that rule reached in the full database remains (a protein containing it, or for a peptide no protein contains exactly, its best-scoring homologs); once all of them are withheld it is searched by homology, as a de novo peptide would be; de novo peptides are mapped again by homology. " +
        "The signal a family keeps is split by how it was credited: exact containment, homology (an identified peptide no protein the rule reaches contains, or one searched again after withholding) and de novo. " +
        "Each feature is compared with itself, so differences in ionization cancel. For each family it reports where its full-database signal went (the same family, another family, shared, unattributed or contaminants), " +
        "how much of the withheld signal the homology search brought back, and the composition beside the full one. Without UniProt it falls back to species by OX= and genus by the first word of OS=, and says so.\n" +
        "What it does not cover: the spectra keep the identifications made against the full database. A search against the reduced database could identify fewer or different peptides; measuring that needs a new database search, outside this check.";
}
