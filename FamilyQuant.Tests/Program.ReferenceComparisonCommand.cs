using FamilyQuant.Report;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace FamilyQuant.Tests;

internal static partial class Program
{
    [TestCommandTable]
    private static IEnumerable<TestCommand> ReferenceComparisonExportCommandTable() =>
    [
        new("--reference-comparison", 10, TestCommandPhase.Raw,
            args => args.Length > 0 && args[0] == "--reference-comparison", (args, _) => ReferenceComparisonCommand(args)),
    ];

    private static int ReferenceComparisonCommand(string[] args)
    {
        if (args.Length is not (4 or 5) || args.Length == 5 && args[4] != "--all-variants")
            throw new ArgumentException("Use --reference-comparison <project.fqproj> <reference.csv-or-tsv|--stored> <fresh-outdir> [--all-variants].");
        bool stored = args[2] == "--stored", allVariants = args.Length == 5;
        string input = Path.GetFullPath(args[1]), output = Path.GetFullPath(args[3]);
        if (Directory.Exists(output) && Directory.EnumerateFileSystemEntries(output).Any()) throw new IOException("Use a fresh, empty output directory.");
        string inputHash = TestFileHash.Upper(input);
        var (file, rows, manifest) = ProjectStore.ReadFqproj(input);
        if (manifest.FamilyRunShares == null) throw new InvalidOperationException("The input project needs stored per-run family shares. Run Quantify and save it first.");
        if (stored) return ReferenceComparisonStoredFigures(file, manifest, input, inputHash, output, allVariants);
        string referencePath = Path.GetFullPath(args[2]);
        var reference = ReferenceCompositionText.Read(File.ReadAllText(referencePath), ReferenceComparisonStudy.Options(file));
        file.ReferenceCompositions ??= new(); file.ReferenceCompositions.Add(reference);
        FamilyColours.AssignFromHeadline(file, manifest);
        // Read and validate everything before creating output. The source paths are never opened for writing.
        Directory.CreateDirectory(output); EnsureApplication();
        ReportProjectExport export;
        try { export = ReportProjectExporter.Build(rows, manifest, file, Path.Combine(output, "figures")); }
        catch (PublicationGeometryException error)
        {
            var failedLines = error.Results.SelectMany(result => result.Lines).ToArray();
            File.WriteAllLines(Path.Combine(output, "geometry.txt"), failedLines, new UTF8Encoding(false));
            foreach (string line in failedLines) Console.WriteLine(line);
            return 1;
        }
        var geometryLines = export.PublicationGeometry.SelectMany(result => result.Lines).ToArray();
        File.WriteAllLines(Path.Combine(output, "geometry.txt"), geometryLines, new UTF8Encoding(false));
        foreach (string line in geometryLines) Console.WriteLine(line);
        ReportProjectExporter.Write(export, Path.Combine(output, "comparison.docx"));
        ProjectStore.WriteFqproj(Path.Combine(output, "reference_copy.fqproj"), file, rows, manifest);
        File.WriteAllText(Path.Combine(output, "reference_input.csv"), ReferenceCompositionText.Write(reference), new UTF8Encoding(false));
        if (allVariants)
        {
            string copy = Path.Combine(output, "reference_copy.fqproj");
            if (ReferenceComparisonStoredFigures(file, manifest, copy, TestFileHash.Upper(copy), output, true, primary: false) != 0) return 1;
        }
        if (TestFileHash.Upper(input) != inputHash) throw new IOException("The input project changed during export.");
        Console.WriteLine("Saved reference copy: " + Path.Combine(output, "reference_copy.fqproj"));
        Console.WriteLine("Report: " + Path.Combine(output, "comparison.html"));
        Console.WriteLine("Word: " + Path.Combine(output, "comparison.docx"));
        Console.WriteLine("Workbook: " + Path.Combine(output, "comparison_supplement.xlsx"));
        Console.WriteLine("CSV: " + Path.Combine(output, "comparison_data"));
        return 0;
    }

    private static int ReferenceComparisonStoredFigures(FamilyClusterFile file, QuantManifest manifest, string input,
        string inputHash, string output, bool allVariants, bool primary = true)
    {
        var comparisons = ReportReferenceComparison.Build(file, manifest);
        if (comparisons.Count == 0) throw new InvalidOperationException("The project has no stored reference compositions.");
        FamilyColours.AssignFromHeadline(file, manifest);
        EnsureApplication();
        var exports = new List<(ReferenceComparisonDrawing Drawing, string Basename)>();
        var native = ReferenceComparisonFigure.All(comparisons, file.FamilyColours!, file, manifest);
        foreach (bool variantView in primary ? allVariants ? new[] { false, true } : new[] { false } : new[] { true })
            for (int index = 0; index < native.Count; index++)
            {
                var original = native[index];
                string folder = Path.Combine(output, variantView ? "all_variants" : "figures");
                string stem = native.Count == 1 ? "reference_comparison" : "reference_comparison_" + (index + 1);
                foreach (var size in new[] { PublicationSize.DoubleColumn, PublicationSize.SingleColumn })
                {
                    var drawing = ReferenceComparisonFigure.Build(original.Comparisons, file.FamilyColours!, size, file, manifest,
                        original.Variants, allVariants: variantView);
                    exports.Add((drawing, Path.Combine(folder, stem + (size == PublicationSize.DoubleColumn ? "_175mm" : "_85mm"))));
                }
            }
        var geometry = exports.Select(export => PublicationFigureGeometry.Check(export.Drawing.Scene)).ToArray();
        Directory.CreateDirectory(output);
        File.WriteAllLines(Path.Combine(output, primary ? "geometry.txt" : "all_variants_geometry.txt"), geometry.SelectMany(result => result.Lines), new UTF8Encoding(false));
        if (geometry.Any(result => !result.IsValid))
        {
            foreach (string line in geometry.SelectMany(result => result.Lines)) Console.WriteLine(line);
            return 1;
        }
        foreach (var export in exports)
        {
            ReferenceComparisonFigure.Write(export.Drawing, export.Basename);
            Console.WriteLine("Reference figure: " + export.Basename);
        }
        string data = Path.Combine(output, "comparison_data"); Directory.CreateDirectory(data);
        for (int index = 0; index < native.Count; index++)
        {
            File.WriteAllText(Path.Combine(data, "reference_figure_" + (index + 1) + ".csv"), ReportReferenceComparison.Csv(native[index].Inputs), new UTF8Encoding(false));
            File.WriteAllText(Path.Combine(data, "three_profile_comparison_" + (index + 1) + ".csv"), ReportReferenceComparison.Csv(native[index].ThreeProfileTable), new UTF8Encoding(false));
        }
        if (TestFileHash.Upper(input) != inputHash) throw new IOException("The input project changed during figure export.");
        File.WriteAllText(Path.Combine(output, primary ? "figure_receipt.json" : "all_variants_receipt.json"), JsonSerializer.Serialize(new
        {
            Input = input, InputSha256 = inputHash, AllVariants = allVariants, Primary = primary,
            Method = "Native figures from stored headline/reference/run-share records; no report, search, attribution or Quantify run.",
            CoreAssemblySha256 = TestFileHash.Upper(typeof(ReferenceComparisonFigure).Assembly.Location),
            Figures = exports.Select(export => export.Basename).ToArray(),
        }, new JsonSerializerOptions { WriteIndented = true }), new UTF8Encoding(false));
        return 0;
    }
}
