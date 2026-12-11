using FamilyQuant.Report;
using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Xml.Linq;

namespace FamilyQuant.Tests;

internal static partial class Program
{
    private static void ReferenceComparisonPf3Tests()
    {
        var fixture = ReferenceFixture();
        fixture.Reference.Name = "Díaz-Example et al. 2018";
        fixture.Reference.Citation = "Díaz-Example AB, Other XY (2018) Synthetic reference.";
        fixture.Reference.Variants.Add(new() { Id = "pf3-variant", Name = "Alternative mapping", Reason = "Synthetic mapping uncertainty",
            Mappings = new(StringComparer.Ordinal) { ["Folded into first"] = null } });
        var expanded = ReferenceComparisonStudy.Expand(fixture.Reference);
        var primary = ReferenceComparisonStudy.Compare(expanded[0], fixture.Headline);
        var variant = ReferenceComparisonStudy.Compare(expanded[1], fixture.Headline);
        var second = ReferenceFixture().Reference;
        second.Id = "pf3-second"; second.Name = "Reader et al. 2019";
        second.Citation = "Reader CD, Someone EF (2019) Synthetic reference.";
        second.FigureTitle = "Shotgun proteomics";
        var comparisons = new[] { primary, ReferenceComparisonStudy.Compare(second, fixture.Headline) };
        var colours = new FamilyColours(); colours.Ensure(fixture.Headline.Select(f => new FamilyColourRank(f.Key, f.HeadlinePercent)));
        var drawing = ReferenceComparisonFigure.Build(comparisons, colours, variants: new[] { variant });
        var svg = XElement.Parse(drawing.Scene.BuildSvg());
        Check("PF3 main figure hides variant markers while retaining the mapping dagger",
            !svg.Elements().Any(element => element.Attribute("data-plot-role")?.Value.StartsWith("variant-", StringComparison.Ordinal) == true)
            && svg.Elements().Any(element => element.Value == "Family 1†"));
        Check("PF3 FamilyQuant subtitle names the actual rescaled common set",
            svg.Elements().Any(element => element.Attribute("data-method-subtitle")?.Value == "Rescaled to the 7 families common to all three"));
        Check("PF3 reference citations use uniform metadata-derived author-year labels with Unicode intact",
            svg.Elements().Any(element => element.Attribute("data-citation") != null && element.Value == "Díaz-Example et al. 2018")
            && svg.Elements().Any(element => element.Attribute("data-citation") != null && element.Value == "Reader et al. 2019"));
        var headers = svg.Elements().Where(element => element.Attribute("data-value-header") != null).Select(element => element.Value).ToArray();
        Check("PF3 value headers are short single lines", headers.SequenceEqual(new[] { "FamilyQuant", "Classical", "Shotgun" }));
        var alternate = ReferenceComparisonStudy.PlotVariants(comparisons, new[] { variant }).Single();
        string alternateValue = alternate.Profiles[alternate.ReplacedProfileIndex].Values.Single(value => value.Key == "user:1").Percent.ToString("F1", CultureInfo.InvariantCulture);
        Check("PF3 caption states the native alternative value for the daggered family",
            drawing.Caption.Contains(alternateValue + "%", StringComparison.Ordinal) && drawing.Caption.Contains("Alternative mapping", StringComparison.Ordinal));
        Check("PF3 primary view retains the exact variant table values",
            drawing.ThreeProfileTable.Rows.Any(row => row[0] == variant.Reference.Name && row[2] == "user:1" && row[5] == alternateValue));
        var supplement = ReferenceComparisonFigure.Build(comparisons, colours, variants: new[] { variant }, allVariants: true);
        var supplementSvg = XElement.Parse(supplement.Scene.BuildSvg());
        Check("PF3 all-variants view restores the native pale markers",
            supplementSvg.Elements().Any(element => element.Attribute("data-plot-role")?.Value.StartsWith("variant-", StringComparison.Ordinal) == true));
        Check("S8 variant subrows use the table's short mapping name",
            supplementSvg.Elements().Any(element => element.Attribute("data-variant-label")?.Value == variant.Reference.Id
                && element.Value.Contains("Alternative mapping", StringComparison.Ordinal)));
        Check("S8 variant subrow shows every profile's native rescaled value",
            alternate.Profiles.SelectMany((profile, index) => profile.Values.Select(value => (index, value))).All(item =>
                supplementSvg.Elements().Any(element => element.Attribute("data-variant-value")?.Value == variant.Reference.Id
                    && element.Attribute("data-profile")?.Value == item.index.ToString(CultureInfo.InvariantCulture)
                    && element.Attribute("data-family-key")?.Value == item.value.Key
                    && element.Value == item.value.Percent.ToString("F1", CultureInfo.InvariantCulture))));
        var variantLegend = supplementSvg.Elements().SingleOrDefault(element => element.Attribute("data-legend-variant")?.Value == "1");
        Check("S8 pale-marker legend is text alongside all method entries",
            variantLegend?.Name.LocalName == "text" && variantLegend.Value == "Pale markers: mapping variants (shape as above)"
            && supplementSvg.Elements().Where(element => element.Attribute("data-key-name") != null)
                .All(element => element.Attribute("y")?.Value == variantLegend.Attribute("y")?.Value));
        Check("S8 caption gives each variant's native pairwise overlap rho and n",
            supplement.Caption.Contains("overlap " + variant.Overlap!.Value.ToString("F1", CultureInfo.InvariantCulture) + "%", StringComparison.Ordinal)
            && supplement.Caption.Contains("rho " + variant.Rho!.Value.ToString("F2", CultureInfo.InvariantCulture), StringComparison.Ordinal)
            && supplement.Caption.Contains("n = " + variant.N.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal));
        var small = new ReferenceComposition { Id = "s8-small", Name = "Small synthetic reference", Rows = new()
        {
            new() { Label = "A", Percent = 60, FamilyKey = "user:1" }, new() { Label = "B", Percent = 40, FamilyKey = "user:2" },
        }, Variants = new() { new() { Id = "same", Name = "Recorded mapping", Reason = "Synthetic unchanged mapping" } } };
        var smallExpanded = ReferenceComparisonStudy.Expand(small);
        var smallResult = ReferenceComparisonStudy.Compare(smallExpanded[0], fixture.Headline);
        var smallVariant = ReferenceComparisonStudy.Compare(smallExpanded[1], fixture.Headline);
        Check("S8 caption preserves the native unavailable-rho reason below three families",
            ReferenceComparisonFigure.Build(new[] { smallResult }, colours, variants: new[] { smallVariant }, allVariants: true)
                .Caption.Contains("rho not computed (n < 3), n = 2", StringComparison.Ordinal));
        fixture.Reference.Variants.Add(new() { Id = "no-change", Name = "Coverage included", Reason = "Synthetic zero-signal candidate",
            Mappings = new(StringComparer.Ordinal) { ["Unmapped"] = "user:8" } });
        var noChange = ReferenceComparisonStudy.Compare(ReferenceComparisonStudy.Expand(fixture.Reference)[2], fixture.Headline);
        var suppressed = ReferenceComparisonFigure.Build(comparisons, colours, variants: new[] { variant, noChange }, allVariants: true);
        var suppressedSvg = XElement.Parse(suppressed.Scene.BuildSvg());
        Check("S8b identical native comparison is not drawn as a mapping subrow",
            !suppressedSvg.Elements().Any(element => element.Attribute("data-variant-label")?.Value == noChange.Reference.Id)
            && suppressedSvg.Elements().Any(element => element.Attribute("data-variant-label")?.Value == variant.Reference.Id));
        Check("S8b unchanged variants remain in exact source and workbook table records",
            suppressed.Variants.Count == 2 && suppressed.ThreeProfileTable.Rows.Any(row => row[0] == noChange.Reference.Name));
        Check("S8b caption explains an unchanged comparison from its data",
            suppressed.Caption.Contains("unchanged", StringComparison.OrdinalIgnoreCase));
        var metricChanged = noChange with { Rho = noChange.Rho - .01 };
        Check("S8b a changed pairwise metric prevents display suppression even with equal profiles",
            XElement.Parse(ReferenceComparisonFigure.Build(comparisons, colours, variants: new[] { metricChanged }, allVariants: true).Scene.BuildSvg())
                .Elements().Any(element => element.Attribute("data-variant-label")?.Value == metricChanged.Reference.Id));
        var percentChanged = noChange with { Families = noChange.Families.Select((family, index) => index == 0
            ? family with { ReferencePercent = family.ReferencePercent + 1e-10 } : family).ToArray() };
        Check("S8b exact percentage changes cannot be hidden by equal printed rounding",
            XElement.Parse(ReferenceComparisonFigure.Build(comparisons, colours, variants: new[] { percentChanged }, allVariants: true).Scene.BuildSvg())
                .Elements().Any(element => element.Attribute("data-variant-label")?.Value == percentChanged.Reference.Id));

        var extraHeadline = fixture.Headline.Select(value => value.Key == "user:8" ? value with { HeadlinePercent = 6, Label = "Extra" } : value).ToArray();
        var extraPrimary = ReferenceComparisonStudy.Compare(fixture.Reference, extraHeadline);
        var extraSecond = ReferenceFixture().Reference; extraSecond.Id = "extra-second";
        extraSecond.Rows.Single(row => row.FamilyKey == "user:8").FamilyKey = null;
        var extraDrawing = ReferenceComparisonFigure.Build(new[] { extraPrimary, ReferenceComparisonStudy.Compare(extraSecond, extraHeadline) }, colours);
        var extraSvg = XElement.Parse(extraDrawing.Scene.BuildSvg());
        Check("S8b subtitle states the all-three common-family count",
            extraSvg.Elements().Any(element => element.Attribute("data-method-subtitle")?.Value == "Rescaled to the 7 families common to all three"));
        Check("S8b centre identifies extra native pairwise families after its n",
            extraSvg.Elements().Any(element => element.Value.Contains("n = 8", StringComparison.Ordinal) && element.Value.Contains("adds Extra", StringComparison.Ordinal)));
        Check("S8b caption explains pairwise bases with the largest native rescaling difference",
            extraDrawing.Caption.Contains("per pair", StringComparison.Ordinal) && extraDrawing.Caption.Contains("adds Extra", StringComparison.Ordinal)
            && extraDrawing.Caption.Contains("30.0 drawn", StringComparison.Ordinal) && extraDrawing.Caption.Contains("28.3 pairwise", StringComparison.Ordinal));
        var widePair = new ReferenceComposition { Id = "wide-pair", Name = "Synthetic comparison", Rows = new()
        {
            new() { Label = "A", Percent = 60, FamilyKey = "user:1" }, new() { Label = "B", Percent = 40, FamilyKey = "user:2" },
            new() { Label = "C", Percent = 100 },
        }, Variants = new() { new() { Id = "extended", Name = "Extended mapping", Reason = "Synthetic additional positive family",
            Mappings = new() { ["C"] = "user:3" } } } };
        var threeValues = new[] { new ReferenceFamilyValue("user:1", "A", 60), new ReferenceFamilyValue("user:2", "B", 40), new ReferenceFamilyValue("user:3", "C", 20) };
        var wideExpanded = ReferenceComparisonStudy.Expand(widePair);
        var wideDefault = ReferenceComparisonStudy.Compare(wideExpanded[0], threeValues);
        var wideVariant = ReferenceComparisonStudy.Compare(wideExpanded[1], threeValues);
        var otherPair = new ReferenceComposition { Id = "other-wide", Name = "Other synthetic comparison", Rows = new()
        { new() { Label = "A", Percent = 50, FamilyKey = "user:1" }, new() { Label = "B", Percent = 50, FamilyKey = "user:2" } } };
        Check("S8b supplement largest difference includes displayed variant views",
            ReferenceComparisonFigure.Build(new[] { wideDefault, ReferenceComparisonStudy.Compare(otherPair, threeValues) }, colours,
                variants: new[] { wideVariant }, allVariants: true).Caption.Contains("60.0 drawn, 30.0 pairwise", StringComparison.Ordinal));
        foreach (var size in new[] { PublicationSize.DoubleColumn, PublicationSize.SingleColumn })
        {
            var extraGeometry = PublicationFigureGeometry.Check(ReferenceComparisonFigure.Build(new[] { extraPrimary,
                ReferenceComparisonStudy.Compare(extraSecond, extraHeadline) }, colours, size).Scene);
            Check("S8b added-family centre geometry " + size, extraGeometry.IsValid, string.Join("; ", extraGeometry.Lines));
        }
        Check("PF3 primary and all-variants views share identical numeric input and comparison rows",
            JsonSerializer.Serialize(drawing.Inputs.Rows) == JsonSerializer.Serialize(supplement.Inputs.Rows)
            && JsonSerializer.Serialize(drawing.ThreeProfileTable.Rows) == JsonSerializer.Serialize(supplement.ThreeProfileTable.Rows));
        foreach (var size in new[] { PublicationSize.DoubleColumn, PublicationSize.SingleColumn })
            foreach (bool all in new[] { false, true })
            {
                var geometry = PublicationFigureGeometry.Check(ReferenceComparisonFigure.Build(comparisons, colours, size, variants: new[] { variant }, allVariants: all).Scene);
                Check("PF3 primary/all-variants geometry " + size + " " + all,
                    geometry.IsValid, string.Join("; ", geometry.Lines));
            }
    }

    private static void ReferenceComparisonPf3CommandTests(string input, string folder)
    {
        string hash = TestFileHash.Upper(input), output = Path.Combine(folder, "stored-figures");
        int exit = ReferenceComparisonCommand(new[] { "--reference-comparison", input, "--stored", output, "--all-variants" });
        Check("PF3 stored command writes both primary and supplement at both widths", exit == 0
            && new[] { "figures", "all_variants" }.All(view => new[] { "85", "175" }.All(width =>
                File.Exists(Path.Combine(output, view, "reference_comparison_" + width + "mm.svg")))));
        Check("PF3 stored command preserves input and produces no project copy or reports", TestFileHash.Upper(input) == hash
            && !File.Exists(Path.Combine(output, "reference_copy.fqproj")) && !File.Exists(Path.Combine(output, "comparison.docx")));
        var main = XElement.Load(Path.Combine(output, "figures", "reference_comparison_175mm.svg"));
        var all = XElement.Load(Path.Combine(output, "all_variants", "reference_comparison_175mm.svg"));
        Check("PF3 stored command keeps variant marks in the supplement only",
            !main.Elements().Any(element => element.Attribute("data-plot-role")?.Value.StartsWith("variant-", StringComparison.Ordinal) == true)
            && all.Elements().Any(element => element.Attribute("data-plot-role")?.Value.StartsWith("variant-", StringComparison.Ordinal) == true));
        Check("PF3 stored command records the source hash and accepts only its declared option",
            File.ReadAllText(Path.Combine(output, "figure_receipt.json")).Contains(hash, StringComparison.Ordinal)
            && Throws<ArgumentException>(() => ReferenceComparisonCommand(new[] { "--reference-comparison", input, "--stored", output, "--unknown" })));
    }
}
