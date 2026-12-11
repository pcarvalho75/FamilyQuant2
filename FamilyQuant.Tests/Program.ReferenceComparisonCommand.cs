using FamilyQuant.Report;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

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
        if (args.Length != 4) throw new ArgumentException("Use --reference-comparison <project.fqproj> <reference.csv-or-tsv> <fresh-outdir>.");
        string input = Path.GetFullPath(args[1]), referencePath = Path.GetFullPath(args[2]), output = Path.GetFullPath(args[3]);
        if (Directory.Exists(output) && Directory.EnumerateFileSystemEntries(output).Any()) throw new IOException("Use a fresh, empty output directory.");
        var (file, rows, manifest) = ProjectStore.ReadFqproj(input);
        if (manifest.FamilyRunShares == null) throw new InvalidOperationException("The input project needs stored per-run family shares. Run Quantify and save it first.");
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
        Console.WriteLine("Saved reference copy: " + Path.Combine(output, "reference_copy.fqproj"));
        Console.WriteLine("Report: " + Path.Combine(output, "comparison.html"));
        Console.WriteLine("Word: " + Path.Combine(output, "comparison.docx"));
        Console.WriteLine("Workbook: " + Path.Combine(output, "comparison_supplement.xlsx"));
        Console.WriteLine("CSV: " + Path.Combine(output, "comparison_data"));
        return 0;
    }
}
