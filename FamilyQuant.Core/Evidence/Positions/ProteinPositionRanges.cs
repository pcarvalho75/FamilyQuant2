using System.Linq;

namespace FamilyQuant.Evidence.Positions;

/// <summary>Shared inclusive-coordinate operations on parsed Pfam instances. Fragments of one
/// instance count together; gaps between them and separate repeated instances are never filled in.</summary>
public static class ProteinPositionRanges
{
    public static bool Contains(PfamDomainPosition domain, int residue) => domain.Fragments.Count > 0
        ? domain.Fragments.Any(r => residue >= r.Start && residue <= r.End)
        : residue >= domain.Start && residue <= domain.End;

    public static bool Valid(PfamDomainPosition domain, int proteinLength)
    {
        bool Range(int start, int end) => start >= 1 && end >= start && end <= proteinLength;
        return !string.IsNullOrWhiteSpace(domain.Accession) && (domain.Fragments.Count > 0
            ? domain.Fragments.All(r => Range(r.Start, r.End)) : Range(domain.Start, domain.End));
    }

    public static int Overlap(PfamDomainPosition domain, int start, int end)
    {
        int count = 0;
        for (int residue = start; residue <= end; residue++) if (Contains(domain, residue)) count++;
        return count;
    }
}
