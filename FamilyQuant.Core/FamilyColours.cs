using FamilyQuant.Report;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json.Serialization;

namespace FamilyQuant;

public partial class FamilyClusterFile
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public FamilyColours? FamilyColours { get; set; }
}

public sealed record FamilyColourRank(string Key, double? MeanShare);

/// <summary>Project-owned colours assigned once from the complete headline ranking, never
/// reassigned by a filtered figure. Keys are panel keys or database User IDs, never names.</summary>
public sealed class FamilyColours
{
    // Publication paper and ink are part of the one shared figure palette.
    public const string PublicationPaper = "#FFFFFF";
    public const string PublicationInk = "#28323A";
    public const string PublicationMuted = "#666666";
    public const string PublicationGrid = "#E4E8EB";
    public const string PublicationRowBand = "#F3F6F8";
    // RC1a-2: the first seven form the manuscript's complete compared-family set. Their
    // pairwise CIE76 separation is checked under normal, simulated protanopic and
    // deuteranopic viewing. The earlier near-blue/green hues are parked after them.
    public static IReadOnlyList<string> Palette { get; } = Array.AsReadOnly(new[]
    {
        "#0072B2", "#EE6C2B", "#573CDD", "#22C38E", "#882255", "#1CB6C4", "#763E19",
        "#AA4499", "#4477AA", "#6699CC",
    });
    public static IReadOnlyList<string> NeutralOrder { get; } = Array.AsReadOnly(new[]
        { "others", "shared between families", "unattributed", "contaminants" });
    private static readonly string[] Neutrals = { "#777777", "#999999", "#BBBBBB", "#555555" };
    public Dictionary<string, string> ByFamily { get; set; } = new(StringComparer.Ordinal);

    public static string PanelKey(string key) => "panel:" + key;
    public static string UserKey(int id) => "user:" + id.ToString(CultureInfo.InvariantCulture);
    public static string Neutral(string bucket)
    {
        int index = NeutralOrder.ToList().IndexOf(bucket);
        return index >= 0 ? Neutrals[index] : throw new ArgumentException("Unknown neutral bucket.", nameof(bucket));
    }

    /// <summary>Only new families get colours. Existing entries remain even when no longer ranked.</summary>
    public bool Ensure(IEnumerable<FamilyColourRank> completeHeadline)
    {
        bool changed = false;
        foreach (var family in completeHeadline.OrderByDescending(f => f.MeanShare).ThenBy(f => f.Key, StringComparer.Ordinal))
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(family.Key);
            if (ByFamily.ContainsKey(family.Key)) continue;
            int index = ByFamily.Count;
            ByFamily.Add(family.Key, index < Palette.Count ? Palette[index] : ExtraColour(index));
            changed = true;
        }
        return changed;
    }

    public string Get(string familyKey) => ByFamily.TryGetValue(familyKey, out string? colour)
        ? colour : throw new InvalidOperationException("Assign colours from the complete headline before drawing a family.");

    public static IReadOnlyList<FamilyColourRank> Headline(FamilyClusterFile project, QuantManifest manifest)
    {
        var basis = ReportCompositionBasis.Select(project, manifest);
        return (basis.Studies.FamilyRunShares?.Families ?? new()).Select(f => new FamilyColourRank(
            basis.Map?.UserFamilies.GetValueOrDefault(f.FamilyUserId)?.PanelFamilyKey is string key ? PanelKey(key) : UserKey(f.FamilyUserId),
            f.MeanShare)).GroupBy(f => f.Key, StringComparer.Ordinal).Select(g => new FamilyColourRank(g.Key,
                g.All(f => f.MeanShare.HasValue) ? g.Sum(f => f.MeanShare!.Value) : null)).ToArray();
    }

    public static bool AssignFromHeadline(FamilyClusterFile project, QuantManifest manifest)
    {
        project.FamilyColours ??= new();
        return project.FamilyColours.Ensure(Headline(project, manifest));
    }

    private static string ExtraColour(int index)
    {
        // Stable extension for large databases; colours are stored, so later palette edits cannot move them.
        double degrees = 75 + (index * .618033988749895) % 1 * 315;
        double h = (degrees % 360) / 60, c = .48, x = c * (1 - Math.Abs(h % 2 - 1)), m = .22;
        (double r, double g, double b) = h switch
        {
            < 1 => (c, x, 0d), < 2 => (x, c, 0d), < 3 => (0d, c, x),
            < 4 => (0d, x, c), < 5 => (x, 0d, c), _ => (c, 0d, x),
        };
        return "#" + string.Concat(new[] { r, g, b }.Select(v => ((int)Math.Round((v + m) * 255)).ToString("X2", CultureInfo.InvariantCulture)));
    }
}

public sealed partial class GroupingSnapshot
{
    // CF1: a family change that moves stored colours between keys restores them with the membership.
    private FamilyClusterFile? colourFile;
    private Dictionary<string, string>? colours;

    internal void KeepFamilyColours(FamilyClusterFile file)
    {
        colourFile = file;
        colours = file.FamilyColours == null ? null : new(file.FamilyColours.ByFamily, StringComparer.Ordinal);
    }

    private void RestoreFamilyColours(FamilyClusterFile file)
    {
        if (!ReferenceEquals(file, colourFile) || colours == null || file.FamilyColours == null) return;
        file.FamilyColours.ByFamily = new(colours, StringComparer.Ordinal);
    }
}
