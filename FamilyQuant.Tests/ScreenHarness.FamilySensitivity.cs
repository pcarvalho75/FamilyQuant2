using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using System.Windows;

namespace FamilyQuant.Tests;

/// <summary>
/// S6 (desk M25): the shared-peptide sensitivity table of a saved computed project, calculated by the Results screen's own
/// action in the real window shown off screen, so the app's own family attribution is used (never a default-options
/// fallback, D158). The project is opened as a user opens it; Calculate current result, or Compare saved project with the
/// given file, stores the study; Save As writes a copy with it; family_sensitivity.csv is the table's own CSV of the study
/// read back from that copy. The inputs are only read and hashed before and after; no window may reach the desktop.
/// </summary>
internal static partial class ScreenHarness
{
    internal static int FamilySensitivity(string projectPath, string output, string? comparisonPath)
    {
        projectPath = Path.GetFullPath(projectPath);
        output = Path.GetFullPath(output);
        comparisonPath = comparisonPath == null ? null : Path.GetFullPath(comparisonPath);
        if (File.Exists(output) || Directory.Exists(output) && Directory.EnumerateFileSystemEntries(output).Any())
            throw new IOException("Use a fresh, empty output directory for the sensitivity table.");
        string before = FileHash(projectPath), comparisonBefore = comparisonPath == null ? "" : FileHash(comparisonPath);
        // The Results screen offers its sensitivity action only for rows quantified by the current method; a project without
        // them is refused before any window opens.
        var (_, quantRows, quantManifest) = ProjectStore.ReadFqproj(projectPath);
        if (quantRows.Count == 0 || !string.Equals(quantManifest.DerivedMethod, DeNovo.NativeQuantFractions.Method, StringComparison.Ordinal))
            throw new InvalidOperationException("The project holds no quantitation by the current method: run Quantify first.");
        quantRows = null!; quantManifest = null!;
        Directory.CreateDirectory(output);
        string copy = Path.Combine(output, "sensitivity.fqproj");
        if (Application.Current == null)
        {
            var app = new App { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            app.InitializeComponent();
        }
        Themes.ThemeManager.Apply(Themes.AppTheme.Light);

        var oldSave = MainWindow.SelectSaveProjectPathOverride;
        var oldChoice = MainWindow.UnsavedProjectChoiceOverride;
        MainWindow.SelectSaveProjectPathOverride = () => copy;
        string status;
        var main = new MainWindow();
        ShowOffScreen(main);
        try
        {
            if (!main.OpenProjectPath(projectPath)) throw new InvalidOperationException("The project did not open: " + projectPath);
            WaitOffScreen(() => main.NavigationModel.CanNavigate(ShellDestination.Results), "the Results step to be available", 600);
            if (!main.NavigationModel.RequestNavigate(ShellDestination.Results)) throw new InvalidOperationException("The Results step was refused.");
            WaitOffScreen(() => Field<AnalyticsControl?>(main, "analytics") != null && !Field<bool>(main, "analyticsInProgress"), "Results", 600);
            FamilySensitivityViewModel sensitivity = Field<AnalyticsControl>(main, "analytics").ViewModel.Sensitivity;
            if (!sensitivity.CanCalculate)
                throw new InvalidOperationException("The Results screen cannot calculate a sensitivity table for this project. " + sensitivity.Status);
            // The screen's own action: Calculate current result, or Compare saved project after its file is chosen.
            Task calculation = AppOperationHost.OnUi(main, () => sensitivity.CalculateAsync(comparisonPath, main.Operations));
            WaitOffScreen(() => calculation.IsCompleted && !main.Operations.IsBusy, "the sensitivity table", 3600);
            calculation.GetAwaiter().GetResult();
            status = sensitivity.Status;
            if (!sensitivity.HasData) throw new InvalidOperationException("No sensitivity table was stored. " + status);
            // Save As, as a user keeps the stored study; the copy is the project with the study and nothing else changed.
            var save = (Task)typeof(MainWindow).GetMethod("SaveProjectAsync", BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(main, new object[] { true })!;
            WaitOffScreen(() => save.IsCompleted && !main.Operations.IsBusy, "the project copy", 3600);
            save.GetAwaiter().GetResult();
            if (!File.Exists(copy) || main.DocumentState.IsModified) throw new InvalidOperationException("The project copy with the sensitivity table was not saved.");
        }
        finally
        {
            MainWindow.UnsavedProjectChoiceOverride = () => UnsavedProjectChoice.Discard;
            main.Close();
            Pump();
            MainWindow.UnsavedProjectChoiceOverride = oldChoice;
            MainWindow.SelectSaveProjectPathOverride = oldSave;
        }
        if (FileHash(projectPath) != before || comparisonPath != null && FileHash(comparisonPath) != comparisonBefore)
            throw new InvalidOperationException("An input project changed while the sensitivity table was calculated.");

        FamilySensitivityResult study = ProjectStore.ReadFqproj(copy).manifest.FamilySensitivity
            ?? throw new InvalidDataException("The saved copy holds no sensitivity table.");
        File.WriteAllText(Path.Combine(output, "family_sensitivity.csv"), FamilySensitivityTable.BuildCsv(study), new UTF8Encoding(false));
        static string N(int value) => value.ToString(CultureInfo.InvariantCulture);
        var text = new StringBuilder("Family sensitivity (S6): the Results screen's shared-peptide sensitivity table\r\n");
        text.Append("Project: ").Append(projectPath).Append("\r\nProject SHA-256: ").Append(before).Append("\r\n");
        if (comparisonPath != null) text.Append("Comparison: ").Append(comparisonPath).Append("\r\nComparison SHA-256: ").Append(comparisonBefore).Append("\r\n");
        text.Append("Method: ").Append(study.Method).Append("\r\n");
        foreach (var variant in study.Variants)
            text.Append("Variant: ").Append(variant.Label).Append("; source SHA-256 ").Append(variant.SourceSha256).Append("; policies ")
                .Append(string.Join(", ", variant.Policies.Select(p => p.Policy.DisplayName()))).Append("\r\n");
        text.Append("Families in the table: ").Append(N(FamilySensitivityTable.Rows(study).Select(r => r.FamilyUserId).Distinct().Count()))
            .Append("\r\nCalculated by the Results screen with the app's attribution; saved copy: sensitivity.fqproj; table: family_sensitivity.csv\r\n");
        if (status.Length > 0) text.Append("Screen status: ").Append(status).Append("\r\n");
        File.WriteAllText(Path.Combine(output, "summary.txt"), text.ToString(), new UTF8Encoding(false));
        Console.Write(text);
        return 0;
    }

    /// <summary>Pumps until <paramref name="ready"/>; every shown window must stay off screen meanwhile.</summary>
    private static void WaitOffScreen(Func<bool> ready, string what, int seconds)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        while (true)
        {
            Pump();
            foreach (Window window in Application.Current.Windows)
                if (window.IsVisible && !(window.Left <= -10000 && window.Top <= -10000))
                    throw new InvalidOperationException("A window reached the desktop: " + window.GetType().Name + " \"" + window.Title + "\".");
            if (ready()) return;
            if (watch.Elapsed.TotalSeconds > seconds) throw new TimeoutException("Waited " + seconds + " s for " + what + ".");
            System.Threading.Thread.Sleep(20);
        }
    }
}
