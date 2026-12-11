using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using FamilyQuant.Report;

namespace FamilyQuant.Tests;

/// <summary>
/// FIG1 (D157): Figure 1, the workflow, drawn from FamilyQuant's own screens on a saved project. The real windows are
/// shown off screen in the light theme, as the screen harness shows them, and four client views are rendered at twice
/// the pixel density: the families built, one family with its evidence, Quantify and Results. They are laid out 2 x 2
/// at 175 mm with panel letters; the caption goes to caption.txt. The project is read only and hashed before and after.
/// </summary>
internal static partial class ScreenHarness
{
    private const int FigureClientWidth = 1366, FigureClientHeight = 820;
    private const double FigureScale = 2;

    private sealed record WorkflowPanel(string Letter, string File, string Title, string Caption);

    internal static int WorkflowFigure(string projectPath, string output)
    {
        projectPath = Path.GetFullPath(projectPath);
        output = Path.GetFullPath(output);
        if (Directory.Exists(output) && Directory.EnumerateFileSystemEntries(output).Any())
            throw new IOException("Use a fresh, empty output directory for the workflow figure.");
        string before = FileHash(projectPath);
        var (fcf, quant, manifest) = ProjectStore.ReadFqproj(projectPath);
        Directory.CreateDirectory(Path.Combine(output, "panels"));
        if (Application.Current == null)
        {
            var app = new App { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            app.InitializeComponent();
        }
        Themes.ThemeManager.Apply(Themes.AppTheme.Light);

        var rendered = new Dictionary<string, (byte[] Png, int Width, int Height)>(StringComparer.Ordinal);
        // The whole client view is kept beside each panel; the panel itself is cropped to the named controls' bounds.
        void Capture(string name, Window window, params FrameworkElement[] regions)
        {
            BitmapSource full = RenderBitmap(window, FigureClientWidth, FigureClientHeight, FigureScale);
            File.WriteAllBytes(Path.Combine(output, "panels", name + "-window.png"), Png(full));
            BitmapSource panel = full;
            if (regions.Length > 0)
            {
                var content = (Visual)window.Content;
                Rect union = Rect.Empty;
                foreach (FrameworkElement region in regions)
                    union.Union(region.TransformToAncestor(content).TransformBounds(new Rect(0, 0, region.ActualWidth, region.ActualHeight)));
                union.Inflate(6, 6);
                union.Intersect(new Rect(0, 0, FigureClientWidth, FigureClientHeight));
                panel = new CroppedBitmap(full, new Int32Rect((int)Math.Round(union.X * FigureScale), (int)Math.Round(union.Y * FigureScale),
                    (int)Math.Round(union.Width * FigureScale), (int)Math.Round(union.Height * FigureScale)));
            }
            byte[] png = Png(panel);
            File.WriteAllBytes(Path.Combine(output, "panels", name + ".png"), png);
            rendered[name] = (png, panel.PixelWidth, panel.PixelHeight);
            Console.WriteLine("  panels/" + name + ".png " + panel.PixelWidth + " x " + panel.PixelHeight);
        }

        string selectedFamily = string.Empty;
        var main = new MainWindow();
        ShowOffScreen(main);
        try
        {
            // The project is opened as a user opens it, and each screen is reached through the navigation rail.
            if (!main.OpenProjectPath(projectPath)) throw new InvalidOperationException("The project did not open: " + projectPath);
            PumpUntil(() => Field<ClusterGenerationControl?>(main, "cgc") != null, "the curation screen");
            var curation = Field<ClusterGenerationControl>(main, "cgc");
            Navigate(main, ShellDestination.Families);
            PumpUntil(() => ReferenceEquals(Field<Grid>(main, "GridApp").Children.OfType<UIElement>().FirstOrDefault(), curation), "Curate families");

            // B: the family with the largest stored family-unique share (a project measurement, not a name), its
            // protein table scrolled to the evidence (Domains) column.
            var contaminants = FamilyContaminants.OnlyIds(fcf);
            int? largest = manifest.FamilyRunShares?.Families.Where(f => f.MeanShare is double && !contaminants.Contains(f.FamilyUserId))
                .OrderByDescending(f => f.MeanShare).ThenBy(f => f.FamilyUserId).Select(f => (int?)f.FamilyUserId).FirstOrDefault();
            CurationFamilyRow? row = curation.ViewModel.Families.FirstOrDefault(f => f.FamilyId == largest) ?? curation.ViewModel.Families.FirstOrDefault();
            curation.ViewModel.SelectedFamily = row;
            selectedFamily = row?.FamilyId.ToString(CultureInfo.InvariantCulture) ?? string.Empty;
            Pump();
            var familyGrid = (DataGrid)curation.FindName("DataGridFamilies");
            if (row != null) familyGrid.ScrollIntoView(row);
            var proteinGrid = (DataGrid)curation.FindName("DataGridResultGrid");
            DataGridColumn? domains = proteinGrid.Columns.FirstOrDefault(c => c.Header as string == "Domains");
            if (proteinGrid.Items.Count > 0 && domains != null) proteinGrid.ScrollIntoView(proteinGrid.Items[0], domains);
            Pump();
            // A: the family table around the selected family; B: its proteins with their domains, beside the grouping steps.
            Capture("families", main, familyGrid);
            var grouping = Walk(curation).OfType<GroupBox>().First(g => g.Header as string == "Grouping");
            Capture("family-evidence", main, proteinGrid, grouping);

            Navigate(main, ShellDestination.Quantify);
            PumpUntil(() => Field<QuantifyControl?>(main, "quantify") is { } shown && Field<Grid>(main, "GridApp").Children.Contains(shown), "Quantify");
            // C: the card that holds the inputs and the extraction settings, from the RAW folder to PatternLab wins.
            var quantify = Field<QuantifyControl>(main, "quantify");
            Capture("quantify", main, CommonAncestor((FrameworkElement)quantify.FindName("TextBoxRawDirectory"),
                (FrameworkElement)quantify.FindName("CheckBoxPatternLabWinsScanConflicts")));

            Navigate(main, ShellDestination.Results);
            PumpUntil(() => Field<AnalyticsControl?>(main, "analytics") != null && !Field<bool>(main, "analyticsInProgress"), "Results", 600);
            // D: the family chart and its options.
            var results = Field<AnalyticsControl>(main, "analytics");
            Capture("results", main, (FrameworkElement)results.FindName("FamilyChartOptions"), (FrameworkElement)results.FindName("PanelFamilyChart"));
        }
        finally { main.Close(); }
        if (FileHash(projectPath) != before) throw new InvalidOperationException("The project changed during the workflow figure.");

        int families = fcf.MyExtendedFastaItems.Where(i => !SequenceLabels.IsDecoy(i.SequenceIdentifier ?? string.Empty)).Select(i => i.UserID).Distinct().Count();
        int proteins = fcf.MyExtendedFastaItems.Count(i => !SequenceLabels.IsDecoy(i.SequenceIdentifier ?? string.Empty));
        int runs = manifest.PerRunTic.Count;
        var panels = new[]
        {
            new WorkflowPanel("A", "families", "Build families",
                "the curated families, built by sequence clustering and grouped with the user's family list: identifier, name, proteins and measured shares"),
            new WorkflowPanel("B", "family-evidence", "Curate with evidence",
                "the family with the largest measured share, its member proteins with the Pfam domains of the fetched evidence, beside the grouping steps (family list, evidence, group by evidence)"),
            new WorkflowPanel("C", "quantify", "Quantify",
                "the Quantify screen's inputs (RAW folder, PatternLab result, de novo export) and settings (de novo source and cutoffs, isotope ceiling, minimum points per peak)"),
            new WorkflowPanel("D", "results", "Results",
                "the Results family chart: each family's share of the peptide signal (identified and de novo), with other families, contaminants, shared and unattributed signal kept apart"),
        };

        // 2 x 2 at 175 mm, every crop at ONE scale (points per screen unit), so the screens' text has one size across
        // the figure: the scale that lets the wider row fill the width. A hairline frames each crop.
        const double widthPoints = 175 * 72 / 25.4, gap = 8, labelBand = 13;
        double Units(int i, bool width) => (width ? rendered[panels[i].File].Width : rendered[panels[i].File].Height) / FigureScale;
        double scale = Math.Min((widthPoints - gap) / (Units(0, true) + Units(1, true)), (widthPoints - gap) / (Units(2, true) + Units(3, true)));
        double[] rowHeight = { Math.Max(Units(0, false), Units(1, false)) * scale, Math.Max(Units(2, false), Units(3, false)) * scale };
        double heightPoints = 2 * labelBand + rowHeight[0] + rowHeight[1] + gap;
        var figure = new PublicationFigure(PublicationSize.DoubleColumn, heightPoints * 25.4 / 72, "FamilyQuant workflow");
        static string P(double value) => value.ToString("R", CultureInfo.InvariantCulture);
        for (int i = 0; i < panels.Length; i++)
        {
            double x = i % 2 == 0 ? 0 : Units(i - 1, true) * scale + gap, y = i / 2 * (labelBand + rowHeight[0] + gap);
            double panelWidth = Units(i, true) * scale, panelHeight = Units(i, false) * scale;
            figure.Text(x, y + 9, panels[i].Letter, 9, bold: true);
            figure.Text(x + 10, y + 9, panels[i].Title, 8);
            figure.Image(x, y + labelBand, panelWidth, panelHeight, rendered[panels[i].File].Png, panels[i].Title);
            figure.Path("M" + P(x) + " " + P(y + labelBand) + "h" + P(panelWidth) + "v" + P(panelHeight) + "h" + P(-panelWidth) + "z",
                "none", FamilyColours.Neutral("unattributed"), .5);
        }
        PublicationFigureFiles files = PublicationFigureWriter.Write(figure, Path.Combine(output, "workflow_175mm"));

        var caption = new StringBuilder();
        caption.Append("Figure 1. The FamilyQuant workflow, shown in the program's own screens on one project.\r\n\r\n");
        caption.Append("Each panel is FamilyQuant 2's window rendered from the saved project ").Append(Path.GetFileName(projectPath))
            .Append(" (").Append(proteins.ToString("N0", CultureInfo.InvariantCulture)).Append(" target proteins in ")
            .Append(families.ToString("N0", CultureInfo.InvariantCulture)).Append(" families; ").Append(runs.ToString(CultureInfo.InvariantCulture))
            .Append(" runs); nothing is drawn by hand. ");
        foreach (WorkflowPanel panel in panels) caption.Append(panel.Letter).Append(", ").Append(panel.Caption).Append(". ");
        caption.Append("Screen text is drawn at ").Append((12 * scale).ToString("0.0", CultureInfo.InvariantCulture)).Append(" pt for the program's 12-unit body text. ");
        caption.Append("The screens are the light theme at a 1366 x 820 client view, rendered at twice the pixel density and cropped to the controls each panel shows.\r\n");
        File.WriteAllText(Path.Combine(output, "caption.txt"), caption.ToString(), new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(output, "workflow-figure.json"), JsonSerializer.Serialize(new
        {
            Project = projectPath, ProjectSha256 = before, ProjectUnchanged = true, SelectedFamilyUserId = selectedFamily,
            ScreenTextScalePointsPerUnit = scale, ClientWidth = FigureClientWidth, ClientHeight = FigureClientHeight, PixelScale = FigureScale, Theme = "light",
            Panels = panels.Select(p => new { p.Letter, p.Title, Png = "panels/" + p.File + ".png", Window = "panels/" + p.File + "-window.png",
                rendered[p.File].Width, rendered[p.File].Height }),
            Figure = new[] { files.Svg, files.Png, files.Pdf }.Select(Path.GetFileName),
        }, new JsonSerializerOptions { WriteIndented = true }), new UTF8Encoding(false));
        Console.WriteLine("Workflow figure: " + files.Png);
        return 0;
    }

    /// <summary>The nearest element that contains both, so a crop can follow a card rather than screen coordinates.</summary>
    private static FrameworkElement CommonAncestor(FrameworkElement first, FrameworkElement second)
    {
        for (DependencyObject? node = first; node != null; node = VisualTreeHelper.GetParent(node))
            if (node is FrameworkElement element && element.IsAncestorOf(second)) return element;
        throw new InvalidOperationException("The two controls share no ancestor.");
    }

    /// <summary>Waits until the rail allows the step (the project's background work done), then takes it.</summary>
    private static void Navigate(MainWindow main, ShellDestination destination)
    {
        PumpUntil(() => main.NavigationModel.CanNavigate(destination), "the " + destination + " step to be available", 600);
        if (!main.NavigationModel.RequestNavigate(destination)) throw new InvalidOperationException("The " + destination + " step was refused.");
        Pump();
    }

    private static void PumpUntil(Func<bool> ready, string what, int seconds = 300)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        while (!ready())
        {
            if (watch.Elapsed.TotalSeconds > seconds) throw new TimeoutException("Waited " + seconds + " s for " + what + ".");
            Pump();
            System.Threading.Thread.Sleep(50);
        }
        Pump();
    }

    /// <summary>A window's client view drawn at <paramref name="scale"/> times the pixel density, as <see cref="Save"/> draws it at 1.</summary>
    private static BitmapSource RenderBitmap(Window window, int width, int height, double scale)
    {
        window.Width = width;
        window.Height = height;
        Pump();
        var content = (FrameworkElement)window.Content;
        content.Measure(new Size(width, height));
        content.Arrange(new Rect(0, 0, width, height));
        content.UpdateLayout();
        var visual = new DrawingVisual();
        using (DrawingContext dc = visual.RenderOpen())
        {
            dc.DrawRectangle(window.Background, null, new Rect(0, 0, width, height));
            dc.DrawRectangle(new VisualBrush(content) { Stretch = Stretch.None, AlignmentX = AlignmentX.Left, AlignmentY = AlignmentY.Top },
                null, new Rect(0, 0, width, height));
        }
        var bitmap = new RenderTargetBitmap((int)Math.Round(width * scale), (int)Math.Round(height * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        bitmap.Freeze();
        return bitmap;
    }

    private static byte[] Png(BitmapSource bitmap)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        return stream.ToArray();
    }
}
