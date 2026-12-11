using FamilyQuant.DeNovo;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace FamilyQuant.Tests;

internal static partial class Program
{
    [TestCommandTable]
    private static IEnumerable<TestCommand> QuantifySettingsCommandTable() =>
    [
        new("--test-quantify-settings", 10, TestCommandPhase.Raw,
            args => args.Length > 0 && args[0] == "--test-quantify-settings", (_, _) =>
            {
                EnsureApplication();
                string folder = Path.Combine(Path.GetTempPath(), "FamilyQuant.Quantify.Tests", Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(folder); QuantifyViewModelTests(folder);
                Console.WriteLine($"===== {passed} passed, {failed} failed, {skipped} skipped =====");
                return failed == 0 ? 0 : 1;
            }),
    ];

    private static int QuantifyScreens(string output)
    {
        EnsureApplication();
        Directory.CreateDirectory(output);
        string package = Path.Combine(output, "synthetic-input.sepr2");
        File.WriteAllText(package, "Synthetic UI fixture; never passed to a parser.");
        foreach (var theme in new[] { Themes.AppTheme.Dark, Themes.AppTheme.Light })
        foreach (var size in new[] { (1024, 768), (1366, 820) })
        {
            Themes.ThemeManager.Apply(theme);
            var model = new ComputeXicViewModel("synthetic fixture", compute: (_, _, _) => Task.FromResult(new FullXicComputeResult
            {
                Rows = new() { new() { Side = "identified" }, new() { Side = "denovo" } },
                Manifest = new() { PerRunTic = new() { ["synthetic_run"] = 10000 } },
                Notes = new() { "Synthetic fixture. No RAW file was read." },
                TicShareSummary = new() { "Synthetic run: the primary recovery estimate and M+0 diagnostic remain separate." }
            })) { RawDirectory = output, SeproPackage = package };
            var window = new Window { Content = new QuantifyControl(model), Width = size.Item1, Height = size.Item2,
                Left = -30000, Top = -30000, ShowInTaskbar = false, ShowActivated = false,
                WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize };
            window.Show();
            try
            {
                PumpDispatcher();
                ScreenHarness.Save(window, Path.Combine(output, $"quantify-{theme}-{size.Item1}-inputs.png"), size.Item1, size.Item2);
                model.ComputeAsync().GetAwaiter().GetResult();
                foreach (var expander in WalkTree(window).OfType<Expander>()) expander.IsExpanded = true;
                PumpDispatcher();
                System.Threading.Thread.Sleep(350);
                PumpDispatcher();
                ScreenHarness.Save(window, Path.Combine(output, $"quantify-{theme}-{size.Item1}-complete.png"), size.Item1, size.Item2);
            }
            finally { window.Close(); }
        }
        Console.WriteLine("Quantify: 8 synthetic state captures, both themes and sizes: " + output);
        return 0;
    }

    private static void QuantifyViewModelTests(string workDir)
    {
        Section("Quantify view model - one request, publication and refusal");
        string package = Path.Combine(workDir, "quantify-fixture.sepr2");
        File.WriteAllText(package, "fixture; the injected engine never reads this");
        var result = new FullXicComputeResult
        {
            Rows = new() { new QuantRow { Side = "identified" } },
            Manifest = new QuantManifest { PerRunTic = new() { ["fixture_run"] = 1000 } },
            Notes = new() { "Fixture diagnostic detail" },
            TicShareSummary = new() { "Fixture recovery reading" },
        };
        int calls = 0, completions = 0;
        ComputeXicRequest? captured = null;
        var model = new ComputeXicViewModel("fixture", compute: (request, _, _) =>
        { calls++; captured = request; return Task.FromResult(result); });
        model.Completed += _ => completions++;
        model.ComputeAsync().GetAwaiter().GetResult();
        Check("Quantify refuses missing inputs before calling the engine", calls == 0 && !model.Computed && !model.IsBusy);
        model.RawDirectory = workDir;
        model.SeproPackage = package;
        model.Filters.ModeTag = "union-all-deepnovo";
        model.Filters.PeaksMinimumAlc = "81.5";
        model.Filters.DeepNovoMinimumScore = "72.25";
        model.ComputeAsync().GetAwaiter().GetResult();
        Check("Quantify passes the unchanged production extraction basis", captured?.Options.IsotopeCount == 6
            && captured.Options.MinPointsForQuant == 3 && captured.DeNovoDirectory == null);
        Check("Quantify preserves distinct source cutoffs and ordered union scope", captured != null
            && captured.Options.DeNovoSelections!.Select(s => s.Source.Id).SequenceEqual(new[] { DeNovoSource.DeNovoAll.Id, DeNovoSource.DeepNovo.Id })
            && captured.Options.DeNovoSelections![0].MinimumConfidence == 81.5
            && captured.Options.DeNovoSelections![1].MinimumConfidence == 72.25);
        Check("Quantify publishes one completed result with the run summary and every detail", calls == 1 && completions == 1
            && ReferenceEquals(model.Result, result) && !model.IsBusy && model.RunSummary.Contains("1 quant rows")
            && model.Details.Contains("Fixture diagnostic detail") && model.Details.Contains("Fixture recovery reading"));
        model.Filters.MinimumLength = "invalid";
        model.ComputeAsync().GetAwaiter().GetResult();
        Check("a refused retry keeps completed results and never calls the engine", calls == 1 && ReferenceEquals(model.Result, result));
        var waiting = new TaskCompletionSource<FullXicComputeResult>();
        var cancellable = new ComputeXicViewModel("fixture", compute: (_, _, _) => waiting.Task)
            { RawDirectory = workDir, SeproPackage = package };
        Task running = cancellable.ComputeAsync();
        Check("Quantify blocks re-entry and editing throughout an operation", cancellable.IsBusy && !cancellable.CanEdit
            && !cancellable.ComputeCommand.CanExecute(null) && cancellable.ComputeAsync().IsCompleted);
        cancellable.CancelCommand.Execute(null);
        waiting.SetResult(result);
        running.GetAwaiter().GetResult();
        Check("cancellation refuses late publication and restores command state", !cancellable.Computed && !cancellable.IsBusy
            && cancellable.Status.StartsWith("Cancelled") && cancellable.ComputeCommand.CanExecute(null));
        var failedModel = new ComputeXicViewModel("fixture", compute: (_, _, _) => Task.FromException<FullXicComputeResult>(new IOException("fixture error")))
            { RawDirectory = workDir, SeproPackage = package };
        failedModel.ComputeAsync().GetAwaiter().GetResult();
        Check("an engine failure remains visible and publishes no scientific zero", !failedModel.Computed && !failedModel.IsBusy
            && failedModel.Status.Contains("fixture error"));
        var restored = new DeNovoFilterViewModel(new QuantManifest
        {
            DeNovoSourceScoreDistributions = new() { new() { MinLength = 9, StretchLength = 6, StretchFloor = 95 } },
        });
        Check("stored length and stretch filters restore with the source settings", restored.TryBuild(out var criteria, out _, out _)
            && criteria.MinLength == 9 && criteria.StretchLength == 6 && criteria.StretchFloor == 95);
        QuantifyReopenTests(workDir);
    }

    private static void QuantifyReopenTests(string workDir)
    {
        Section("QS1 reopening restores recorded Quantify settings without input reads");
        string raw = Path.Combine(workDir, "recorded-raw"), sources = Path.Combine(workDir, "recorded-sources");
        string sepro = Path.Combine(workDir, "recorded-identifications.sepr2");
        var manifest = new QuantManifest { IsotopeCount = 4, MinPointsForQuant = 5, Ppm = 17, Ms1Tolerance = 2,
            PatternLabWinsScanConflicts = false, ScientificInputFingerprints = new()
            { [Path.Combine(raw, "run1.raw")] = "raw1", [Path.Combine(raw, "run2.raw")] = "raw2", [sepro] = "identified" },
            DeNovoInputs = new() { new() { SourceId = DeNovoSource.DeNovoAll.Id, MinimumConfidence = 91.25,
                FilePath = Path.Combine(sources, "peaks", "run1.denovo.csv") },
                new() { SourceId = DeNovoSource.DeepNovo.Id, MinimumConfidence = 74.5,
                    FilePath = Path.Combine(sources, "deepnovo", "run2.deepnovo.csv") } },
            DeNovoSourceScoreDistributions = new() { new() { SourceId = DeNovoSource.DeNovoAll.Id,
                MinimumConfidence = 91.25, MinLength = 11, StretchLength = 7, StretchFloor = 97 } } };
        string project = Path.Combine(workDir, "quantify-reopen.fqproj");
        ProjectStore.WriteFqproj(project, new FamilyClusterFile(), Array.Empty<QuantRow>(), manifest);
        byte[] before = System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(project));
        var read = ProjectStore.ReadFqproj(project);
        string state = System.Text.Json.JsonSerializer.Serialize(read.manifest);
        int calls = 0;
        var model = new ComputeXicViewModel("fixture", read.manifest, read.fcf, compute: (_, _, _) =>
        { calls++; throw new InvalidOperationException("Opening must not compute."); });
        Check("non-default extraction settings survive a saved-project reopen", model.IsotopeCount == 4
            && model.MinPointsForQuant == 5 && model.Basis.Contains("17 ppm") && model.Basis.Contains("tolerance 2")
            && !model.PatternLabWinsScanConflicts);
        Check("recorded RAW, identification and recursive de novo paths restore", model.RawDirectory == raw
            && model.SeproPackage == sepro && model.DeNovoDirectory == sources);
        Check("recorded source modes and criteria survive reopen", model.Filters.ModeTag == "union-all-deepnovo"
            && model.Filters.PeaksMinimumAlc == "91.25" && model.Filters.DeepNovoMinimumScore == "74.5"
            && model.Filters.MinimumLength == "11" && model.Filters.StretchLength == "7" && model.Filters.StretchFloor == "97");
        Check("opening does not compute, inspect source folders or alter the saved project", calls == 0 && !model.Computed
            && model.Filters.SourceProposalText.Length == 0 && state == System.Text.Json.JsonSerializer.Serialize(read.manifest)
            && before.SequenceEqual(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(project)))) ;
        var defaults = new ComputeXicViewModel("fixture", new QuantManifest());
        Check("projects without extraction or path records retain production defaults", defaults.IsotopeCount == 6
            && defaults.MinPointsForQuant == 3 && defaults.RawDirectory == "" && defaults.SeproPackage == "" && defaults.DeNovoDirectory == "");
        var scoresOnly = new ComputeXicViewModel("fixture", new QuantManifest { DeNovoSourceScoreDistributions = new()
            { new() { SourceId = DeNovoSource.DeepNovo.Id, MinimumConfidence = 76.5, MinLength = 10, StretchLength = 6, StretchFloor = 94 } } });
        Check("source distributions restore criteria when input-file records are absent", scoresOnly.Filters.ModeTag == "deepnovo"
            && scoresOnly.Filters.DeepNovoMinimumScore == "76.5" && scoresOnly.Filters.MinimumLength == "10");
        var legacy = new ComputeXicViewModel("fixture", new QuantManifest { IsotopeCount = 2, Ppm = 12, Ms1Tolerance = 0,
            DeNovoScoreDistribution = new() { MinLength = 8, MinAverageLocalConfidence = 92, StretchLength = 4, StretchFloor = 93 } });
        Check("legacy confidence and an explicitly recorded zero tolerance are retained", legacy.Filters.PeaksMinimumAlc == "92"
            && legacy.Filters.MinimumLength == "8" && legacy.Basis.Contains("tolerance 0"));
    }
}
