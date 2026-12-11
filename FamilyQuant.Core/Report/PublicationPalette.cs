namespace FamilyQuant.Report;

/// <summary>Fixed publication colours, shared by vector exports and their native preview.
/// Family series and neutral buckets use the project-owned <see cref="FamilyColours"/> palette.</summary>
public static class PublicationPalette
{
    public const string Ink = FamilyColours.PublicationInk;
    public const string Paper = FamilyColours.PublicationPaper;
    public const string Grid = FamilyColours.PublicationGrid;
    public const string OnColour = "white";
    public const string FallbackInk = "black";
}
