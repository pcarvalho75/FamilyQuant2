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
    public const string PublicationOverallProtein = "#17365D";
    public const string PublicationSharedResidual = "#6B7A8F";
    public const string PublicationUnattributedResidual = "#B8B8B8";
    public const string PublicationContaminantResidual = "#4D4D4D";
    // D153: a semantic leak accent, deliberately outside the family Palette.
    public const string PublicationLeakAccent = "#C0392B";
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

    public static double ContrastRatio(string left, string right)
    {
        double hi = Math.Max(RelativeLuminance(left), RelativeLuminance(right));
        double lo = Math.Min(RelativeLuminance(left), RelativeLuminance(right));
        return (hi + .05) / (lo + .05);
    }

    public static string TextVariant(string colour)
    {
        if (ContrastRatio(colour, PublicationPaper) >= 4.5) return colour;
        (double l, double a, double b) = Lab(colour);
        while (l > 0)
        {
            l = Math.Max(0, l - 1);
            string candidate = FromLab(l, a, b);
            if (ContrastRatio(candidate, PublicationPaper) >= 4.5) return candidate;
        }
        return "#000000";
    }

    private static double RelativeLuminance(string colour)
    {
        (double r, double g, double b) = Rgb(colour);
        return .2126 * Linear(r) + .7152 * Linear(g) + .0722 * Linear(b);
    }

    private static double Linear(double channel) => channel <= .04045 ? channel / 12.92 : Math.Pow((channel + .055) / 1.055, 2.4);

    private static (double L, double A, double B) Lab(string colour)
    {
        (double r, double g, double b) = Rgb(colour);
        r = Linear(r); g = Linear(g); b = Linear(b);
        double x = (.4124564 * r + .3575761 * g + .1804375 * b) / .95047;
        double y = .2126729 * r + .7151522 * g + .0721750 * b;
        double z = (.0193339 * r + .1191920 * g + .9503041 * b) / 1.08883;
        double fx = F(x), fy = F(y), fz = F(z);
        return (116 * fy - 16, 500 * (fx - fy), 200 * (fy - fz));
    }

    private static string FromLab(double l, double a, double b)
    {
        double fy = (l + 16) / 116, fx = fy + a / 500, fz = fy - b / 200;
        double x = FInverse(fx) * .95047, y = FInverse(fy), z = FInverse(fz) * 1.08883;
        double r = 3.2404542 * x - 1.5371385 * y - .4985314 * z;
        double g = -.969256 * x + 1.8760108 * y + .041556 * z;
        double blue = .0556434 * x - .2040259 * y + 1.0572252 * z;
        int Channel(double value)
        {
            double clipped = Math.Max(0, Math.Min(1, value));
            double srgb = clipped <= .0031308 ? 12.92 * clipped : 1.055 * Math.Pow(clipped, 1 / 2.4) - .055;
            return (int)Math.Round(srgb * 255);
        }
        return "#" + string.Concat(new[] { r, g, blue }.Select(value => Channel(value).ToString("X2", CultureInfo.InvariantCulture)));
    }

    private static (double R, double G, double B) Rgb(string colour) => (
        byte.Parse(colour.Substring(1, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture) / 255d,
        byte.Parse(colour.Substring(3, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture) / 255d,
        byte.Parse(colour.Substring(5, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture) / 255d);

    private static double F(double t) => t > 216.0 / 24389.0 ? Math.Cbrt(t) : (841.0 / 108.0) * t + 4.0 / 29.0;
    private static double FInverse(double t) => t > 6.0 / 29.0 ? t * t * t : (108.0 / 841.0) * (t - 4.0 / 29.0);

    public static double Cie76(string left, string right)
    {
        (double l1, double a1, double b1) = Lab(left);
        (double l2, double a2, double b2) = Lab(right);
        double dl = l1 - l2, da = a1 - a2, db = b1 - b2;
        return Math.Sqrt(dl * dl + da * da + db * db);
    }

    public static bool IsPalette(string colour) =>
        Palette.Any(entry => string.Equals(entry, colour, StringComparison.OrdinalIgnoreCase));

    /// <summary>Worst CIE76 among normal vision and the Machado 2009 full-severity simulations.</summary>
    public static double Separation(string colour, IReadOnlyCollection<string> others)
    {
        if (others.Count == 0) return double.PositiveInfinity;
        double min = double.PositiveInfinity;
        foreach (string other in others)
        {
            min = Math.Min(min, Cie76(colour, other));
            min = Math.Min(min, Cie76(Simulate(colour, true), Simulate(other, true)));
            min = Math.Min(min, Cie76(Simulate(colour, false), Simulate(other, false)));
        }
        return min;
    }

    /// <summary>Palette entries stay. A stored extra inside the first seven's own spacing is redrawn
    /// to the candidate with the larger worst-case separation. The stored map is not changed.</summary>
    public static string SeparatedColour(string stored, IReadOnlyCollection<string> retained)
    {
        if (retained.Count == 0 || IsPalette(stored) || !TooClose(stored, retained)) return stored;
        string best = stored;
        double bestScore = Separation(stored, retained);
        for (int i = 0; i < Palette.Count + 160; i++)
        {
            string candidate = i < Palette.Count ? Palette[i] : ExtraColour(i);
            double score = Separation(candidate, retained);
            if (score > bestScore)
            {
                best = candidate;
                bestScore = score;
            }
        }
        return best;
    }

    private static double? paletteSpacing;

    private static double PaletteSpacing()
    {
        if (paletteSpacing.HasValue) return paletteSpacing.Value;
        double min = double.PositiveInfinity;
        var seven = Palette.Take(7).ToArray();
        for (int i = 0; i < seven.Length; i++)
            for (int j = i + 1; j < seven.Length; j++)
                min = Math.Min(min, Cie76(seven[i], seven[j]));
        paletteSpacing = min;
        return min;
    }

    private static bool TooClose(string colour, IReadOnlyCollection<string> retained)
    {
        foreach (string other in retained)
        {
            if (Cie76(colour, other) < PaletteSpacing()) return true;
            if (Cie76(Simulate(colour, true), Simulate(other, true)) < 20) return true;
            if (Cie76(Simulate(colour, false), Simulate(other, false)) < 20) return true;
        }
        return false;
    }

    // Machado, Oliveira and Fernandes (2009), the same full-severity matrices the publication tests use.
    private static string Simulate(string colour, bool protanopia)
    {
        double[,] matrix = protanopia
            ? new[,] { { .152286, 1.052583, -.204868 }, { .114503, .786281, .099216 }, { -.003882, -.048116, 1.051998 } }
            : new[,] { { .367322, .860646, -.227968 }, { .280085, .672501, .047413 }, { -.011820, .042940, .968881 } };
        (double r, double g, double b) = Rgb(colour);
        double[] linear = { Linear(r), Linear(g), Linear(b) };
        byte Channel(int row)
        {
            double value = matrix[row, 0] * linear[0] + matrix[row, 1] * linear[1] + matrix[row, 2] * linear[2];
            value = Math.Max(0, Math.Min(1, value));
            double encoded = value <= .0031308 ? 12.92 * value : 1.055 * Math.Pow(value, 1 / 2.4) - .055;
            return (byte)Math.Round(Math.Max(0, Math.Min(1, encoded)) * 255);
        }
        return "#" + Channel(0).ToString("X2", CultureInfo.InvariantCulture)
            + Channel(1).ToString("X2", CultureInfo.InvariantCulture)
            + Channel(2).ToString("X2", CultureInfo.InvariantCulture);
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
