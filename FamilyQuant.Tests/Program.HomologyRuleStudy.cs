using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json;

namespace FamilyQuant.Tests;

internal static partial class Program
{
    [TestCommandTable]
    private static IEnumerable<TestCommand> HomologyRuleStudyCommands() =>
    [
        new("--homology-rule-study", 100, TestCommandPhase.Raw, a => a.Length > 0 && a[0] == "--homology-rule-study", (a, _) => RunHomologyRuleStudy(a)),
    ];

    private static int RunHomologyRuleStudy(string[] args)
    {
        if (args.Length != 3) throw new ArgumentException("--homology-rule-study <project.fqproj> <new-output-directory>");
        string source = Path.GetFullPath(args[1]), output = Path.GetFullPath(args[2]);
        if (Directory.Exists(output) || File.Exists(output)) throw new IOException("Choose a new output directory.");
        string original = FileFingerprint.Sha256(source);
        Directory.CreateDirectory(output);
        string copy = Path.Combine(output, "source-copy.fqproj"); File.Copy(source, copy);
        var (file, rows, manifest) = ProjectStore.ReadFqproj(copy);
        var result = HomologyRuleStudy.Run(file, rows, manifest, Path.Combine(output, "cache"), Console.WriteLine);
        if (FileFingerprint.Sha256(source) != original || FileFingerprint.Sha256(copy) != original)
            throw new InvalidDataException("The project changed during the rule study.");
        foreach (var table in HomologyRuleStudy.Tables(result)) File.WriteAllText(Path.Combine(output, table.FileName), table.Csv(), new UTF8Encoding(false));
        File.WriteAllBytes(Path.Combine(output, "homology_rule_study.xlsx"), HomologyRuleStudy.Workbook(result));
        var json = new JsonSerializerOptions { WriteIndented = true };
        File.WriteAllText(Path.Combine(output, "summary.json"), JsonSerializer.Serialize(result, json), new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(output, "provenance.json"), JsonSerializer.Serialize(new
        {
            Source = source, SourceSha256 = original, CoreAssemblySha256 = FileFingerprint.Sha256(typeof(HomologyRuleStudy).Assembly.Location),
            SourceMapping = manifest.FamilyMapping, result.Method,
        }, json), new UTF8Encoding(false));
        Console.WriteLine("Largest full-database change (percentage points): " + result.LargestAbsoluteChangePoints?.ToString("R", System.Globalization.CultureInfo.InvariantCulture));
        Console.WriteLine("Homology rule study: " + output);
        return 0;
    }
}
