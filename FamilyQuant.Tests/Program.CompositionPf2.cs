using FamilyQuant.Report;
using System;
using System.Globalization;
using System.Linq;

namespace FamilyQuant.Tests;

internal static partial class Program
{
    /// <summary>PF2-FIG3 layout and text known answers on the COMP1 fixture (top 2: ALP, BET, Others and contaminants), with
    /// every input present and a moved protein that owns 20% of the measured base exactly.</summary>
    private static void CompositionPf2Tests(CompositionFigureData data, PublicationFigure wide, PublicationFigure narrow)
    {
        Section("PF2-FIG3 composition figure layout and text");
        string wideSvg = wide.BuildSvg(), narrowSvg = narrow.BuildSvg();
        var wideRows = PublicationFigureSourceData.Read(wide.SourceDataCsv("synthetic.source_study.json"));
        // The product names no organism or venom (the general-wording guard); the paper supplies its title.
        const string paperTitle = "Venom composition by protein family";
        var titled = CompositionPublication.Build(data, PublicationSize.DoubleColumn, paperTitle);
        Check("PF2-FIG3 panel A carries the neutral default title, or the caller's title in the panel and the caption's first sentence",
            new[] { wideSvg, narrowSvg }.All(svg => svg.Contains(">" + CompositionPublication.DefaultPanelTitle + "</text>", StringComparison.Ordinal))
            && titled.BuildSvg().Contains(">" + paperTitle + "</text>", StringComparison.Ordinal)
            && titled.Caption.StartsWith(paperTitle + ". A, ", StringComparison.Ordinal) && PublicationFigureGeometry.Check(titled).IsValid);
        Check("PF2-FIG3 contaminants are out of panel A and carried by panel B",
            !wideRows.Any(row => row["panel"] == "A" && row["series_or_family"] == "contaminants")
            && wideRows.Any(row => row["panel"] == "B" && row["series_or_family"] == "Contaminants")
            && !wideSvg.Contains(">Contaminants</text>", StringComparison.Ordinal) && wideSvg.Contains(">Contaminants: ", StringComparison.Ordinal));
        Check("PF2-FIG3 mean and sample SD are printed after the whisker and the CV column stays",
            new[] { wideSvg, narrowSvg }.All(svg => svg.Contains(">40.0 ± 10.0</text>", StringComparison.Ordinal) && svg.Contains(">25.0%</text>", StringComparison.Ordinal))
            && wideRows.Any(row => row["x_or_category"] == "Mean and sample SD, printed" && row["series_or_family"] == data.Rows[0].Key));
        Check("PF2-FIG3 one label style: full English labels with abbreviations at 175 mm, abbreviations with a key at 85 mm",
            wideSvg.Contains(">Alpha enzyme (ALP)</text>", StringComparison.Ordinal) && wideSvg.Contains(">Beta enzyme (BET)</text>", StringComparison.Ordinal)
            && narrowSvg.Contains(">ALP</text>", StringComparison.Ordinal) && narrowSvg.Contains(">BET</text>", StringComparison.Ordinal)
            && !narrowSvg.Contains("Alpha enzyme (ALP)", StringComparison.Ordinal)
            && narrow.LabelKeyText().Contains("ALP = Alpha enzyme (ALP)", StringComparison.Ordinal) && narrow.LabelKeyText().Contains("BET = Beta enzyme (BET)", StringComparison.Ordinal));
        var parts = CompositionPublication.FamilyParts(data);
        var family = data.Closure.Single(row => row.Key == "Family-unique");
        var drawnParts = wideRows.Where(row => row["panel"] == "B" && row["x_or_category"] == "Mean of per-run shares of the measured base").ToArray();
        Check("PF2-FIG3 panel B's families are split by panel A's colours in A's order, on stored measured-base means that close on the Families bucket",
            parts != null && parts.Select(row => row.Key).SequenceEqual(data.Rows.Where(row => row.Kind is "Family" or "Others").Select(row => row.Key))
            && Math.Abs(parts.Sum(row => row.MeasuredMean!.Value) - family.Mean!.Value) <= 1e-9
            && drawnParts.Select(row => row["series_or_family"]).SequenceEqual(parts.Select(row => row.Key))
            && drawnParts.Zip(parts).All(pair => Math.Abs(double.Parse(pair.First["value"], CultureInfo.InvariantCulture) - 100 * pair.Second.MeasuredMean!.Value) < 1e-9)
            && parts.All(row => wideSvg.Contains("fill=\"" + row.Colour + "\"", StringComparison.Ordinal)),
            string.Join(" ", drawnParts.Select(row => row["series_or_family"] + "=" + row["value"])));
        Check("PF2-FIG3 panel B labels a family directly where the name fits, with its abbreviation in the key",
            wideSvg.Contains(">ALP</text>", StringComparison.Ordinal) && wide.LabelKeyText().Contains("ALP = Alpha enzyme (ALP)", StringComparison.Ordinal));
        var ticks = wideRows.Where(row => row["panel"] == "A" && row["series_or_family"] == "Axis")
            .Select(row => double.Parse(row["value"], CultureInfo.InvariantCulture)).ToArray();
        Check("PF2-FIG3 axis ticks every 10 from 0 to the rounded maximum",
            ticks.Length >= 2 && ticks[0] == 0 && ticks.Zip(ticks.Skip(1)).All(pair => pair.Second - pair.First == 10) && ticks[^1] == 50,
            string.Join(",", ticks.Select(t => t.ToString(CultureInfo.InvariantCulture))));
        Check("PF2-FIG3 a moved protein with exactly owned signal keeps the CF1 strip and its sentence",
            wideSvg.Contains(">CF1 exact subset: 20.0%</text>", StringComparison.Ordinal) && wide.Caption.Contains("exactly owned signal of the proteins CF1 moved (20.0%)", StringComparison.Ordinal));
        var zeroClosure = data.Closure.Select(row => row.Key == "CF1 moved (exactly owned subset)"
            ? row with { Mean = 0, SampleSd = 0, Runs = row.Runs.Select(run => run with { Numerator = 0, Fraction = 0, Display = "0.000000" }).ToArray() } : row).ToArray();
        var zero = new CompositionFigureData { Runs = data.Runs, Rows = data.Rows, AllFamilies = data.AllFamilies, Closure = zeroClosure, Inputs = data.Inputs,
            Notices = data.Notices, TopN = data.TopN, ExcludedOwnership = data.ExcludedOwnership, Subclasses = data.Subclasses };
        var zeroWide = CompositionPublication.Build(zero, PublicationSize.DoubleColumn);
        Check("PF2-FIG3 zero exactly owned moved signal drops the CF1 strip and says so in the caption",
            !zeroWide.BuildSvg().Contains("CF1 exact subset", StringComparison.Ordinal) && !zeroWide.BuildSvg().Contains("Excluded ownership", StringComparison.Ordinal)
            && zeroWide.Caption.Contains("No protein moved by CF1 carries exactly owned signal, so B shows no CF1 overlay.", StringComparison.Ordinal));
        Check("PF2-FIG3 panel C is never drawn, even with a stored subclass partition",
            data.Subclasses != null && !wideSvg.Contains("subclass", StringComparison.OrdinalIgnoreCase) && !narrowSvg.Contains(">C</text>", StringComparison.Ordinal));
        Check("PF2-FIG3 the caption names the base, stays under 1,200 characters and keeps the method notes apart",
            wide.Caption.Contains(CompositionPublication.Base, StringComparison.Ordinal) && wide.Caption.Length < 1200 && zeroWide.Caption.Length < 1200
            && wide.Caption.Contains("Contaminant families (10.0% of the credited signal) are left out of A and shown in B.", StringComparison.Ordinal)
            && CompositionPublication.MethodNotes(data).Contains(PeptideSharingStudy.DeNovoDefinition, StringComparison.Ordinal),
            wide.Caption.Length.ToString(CultureInfo.InvariantCulture));
        foreach (var figure in new[] { wide, narrow, zeroWide, CompositionPublication.Build(zero, PublicationSize.SingleColumn) })
        {
            var geometry = PublicationFigureGeometry.Check(figure);
            Check("PF2-FIG3 strict geometry and contrast pass at " + figure.WidthMm.ToString(CultureInfo.InvariantCulture) + " mm"
                + (ReferenceEquals(figure, wide) || ReferenceEquals(figure, narrow) ? "" : " without the CF1 strip"), geometry.IsValid,
                string.Join("; ", geometry.Issues.Select(issue => issue.Kind + ":" + issue.Element)));
        }
    }
}
