using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using FamilyQuant.Report;

namespace FamilyQuant.Tests;

/// <summary>
/// FIG1 (D157, PF0): Figure 1, the workflow, drawn from FamilyQuant's own screens on a saved project. The real windows are
/// shown off screen in the light theme, as the screen harness shows them, and rendered at twice the pixel density. Each
/// panel is a tight crop of the element that tells its step, with a key phrase as its title and two or three numbered
/// callouts in figure type; the screens are illustration, so content is dropped rather than printed below 5 pt. The
/// panels are laid out 2 x 2 at 175 mm; the caption, with the recorded settings, goes to caption.txt. The project is read
/// only and hashed before and after, and no window may reach the desktop.
/// </summary>
internal static partial class ScreenHarness
{
    private const int FigureClientHeight = 820;
    // Curate families is shown at the harness's usual width. Quantify and Results keep a minimum content width and clip a
    // narrower window, so each is shown at the smallest width, from the start below in steps, that shows its panel whole.
    private const int FamiliesClientWidth = 1366, NarrowestClientWidth = 600, WidestClientWidth = 1366;
    /// <summary>The family pane's width as its splitter is dragged: wide enough for the ID through the protein count in A,
    /// and narrow in B so the protein table shows the description and domain columns.</summary>
    private const double FamilyPaneWidth = 420, NarrowFamilyPaneWidth = 220;
    /// <summary>The gap between two crops of one screen in a panel, in screen units.</summary>
    private const double CropGap = 12;
    private const double FigureScale = 2;
    /// <summary>The smallest text FamilyContributionChart draws itself (row descriptions and bar labels), in screen units.</summary>
    private const double ChartTextUnits = 10;
    private const double MinimumScreenTextPoints = 5, CalloutRadius = 5, CalloutPoints = 7;

    private sealed record WorkflowPanel(string Letter, string File, string Title, string Caption, string[] Callouts);
    private sealed record PanelCapture(byte[] Png, int PixelWidth, int PixelHeight, Rect[] Crops, int ClientWidth, double SmallestTextUnits, Callout[] Anchors);
    /// <summary>A numbered callout beside a control: <see cref="Side"/> -1 puts the badge left of the point, +1 right of it.</summary>
    private sealed record Callout(Point At, int Side);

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

        var rendered = new Dictionary<string, PanelCapture>(StringComparer.Ordinal);
        // The window is laid out at the step's width, the crops and callout anchors are read from named controls in that
        // layout, and the same layout is rendered. Several crops of one screen sit side by side, top aligned, or stacked in
        // reading order, left aligned, with a gap; the whole client view is kept beside each panel.
        void Capture(string name, Window window, int width, Func<Visual, Rect[]> crops, Func<Visual, Callout[]> anchors, double? drawnTextUnits = null,
            bool stacked = false)
        {
            LayoutClient(window, width, FigureClientHeight);
            var content = (Visual)window.Content;
            Rect[] regions = crops(content).Select(region =>
            {
                region.Intersect(new Rect(0, 0, width, FigureClientHeight));
                return new Rect(Math.Floor(region.X), Math.Floor(region.Y), Math.Ceiling(region.Width), Math.Ceiling(region.Height));
            }).ToArray();
            // No shown text may be cut with an ellipsis (PF2): a cut name reads as a different name.
            var cut = regions.SelectMany(region => Trimmed(content, region)).ToArray();
            if (cut.Length > 0)
                throw new InvalidOperationException("Panel " + name + " shows text cut with an ellipsis: \"" + cut[0].Text.Text + "\".");
            double smallest = Math.Min(regions.Min(region => SmallestText(content, region)), drawnTextUnits ?? double.PositiveInfinity);
            double[] left = regions.Select((_, i) => stacked ? 0 : regions.Take(i).Sum(r => r.Width + CropGap)).ToArray();
            double[] top = regions.Select((_, i) => stacked ? regions.Take(i).Sum(r => r.Height + CropGap) : 0).ToArray();
            Callout[] points = anchors(content).Select(callout =>
            {
                int i = Math.Max(0, Array.FindIndex(regions, r => Rect.Inflate(r, 8, 8).Contains(callout.At)));
                return callout with { At = new Point(left[i] + callout.At.X - regions[i].X, top[i] + callout.At.Y - regions[i].Y) };
            }).ToArray();
            BitmapSource full = RenderBitmap(window, width, FigureClientHeight, FigureScale);
            File.WriteAllBytes(Path.Combine(output, "panels", name + "-window.png"), Png(full));
            double panelWidth = regions.Select((r, i) => left[i] + r.Width).Max(), panelHeight = regions.Select((r, i) => top[i] + r.Height).Max();
            var visual = new DrawingVisual();
            using (DrawingContext dc = visual.RenderOpen())
            {
                dc.DrawRectangle(window.Background, null, new Rect(0, 0, panelWidth, panelHeight));
                for (int i = 0; i < regions.Length; i++)
                    dc.DrawImage(new CroppedBitmap(full, new Int32Rect((int)(regions[i].X * FigureScale), (int)(regions[i].Y * FigureScale),
                        (int)(regions[i].Width * FigureScale), (int)(regions[i].Height * FigureScale))), new Rect(left[i], top[i], regions[i].Width, regions[i].Height));
            }
            var panel = new RenderTargetBitmap((int)Math.Round(panelWidth * FigureScale), (int)Math.Round(panelHeight * FigureScale),
                96 * FigureScale, 96 * FigureScale, PixelFormats.Pbgra32);
            panel.Render(visual);
            byte[] png = Png(panel);
            File.WriteAllBytes(Path.Combine(output, "panels", name + ".png"), png);
            RequireOffScreen();
            rendered[name] = new(png, panel.PixelWidth, panel.PixelHeight, regions, width, smallest, points);
            Console.WriteLine("  panels/" + name + ".png " + panel.PixelWidth + " x " + panel.PixelHeight + "; smallest text "
                + smallest.ToString("0.#", CultureInfo.InvariantCulture) + " units");
            foreach (var small in regions.SelectMany(region => ShownText(content, region)).Where(t => t.Size < 12).GroupBy(t => (t.Size, t.Text)).Take(12))
                Console.WriteLine("    " + small.Key.Size.ToString("0.#", CultureInfo.InvariantCulture) + " units: \"" + small.Key.Text + "\" (" + small.First().Kind + ")");
        }

        string selectedFamily = string.Empty, selectedName = string.Empty, chartHeading = string.Empty;
        int selectedProteins = 0;
        double measuredEnvelope = 0;
        bool chartPercent = false;
        var settings = new List<(string Name, string Value)>();
        var unusedSettings = new List<(string Name, string Value)>();
        int shownCutoffs = 0;
        var shownBars = new List<FamilyContributionBar>();
        var chartCut = new List<string>();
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

            // The family with the largest stored family-unique share (a project measurement, not a name) is selected.
            var contaminants = FamilyContaminants.OnlyIds(fcf);
            int? largest = manifest.FamilyRunShares?.Families.Where(f => f.MeanShare is double && !contaminants.Contains(f.FamilyUserId))
                .OrderByDescending(f => f.MeanShare).ThenBy(f => f.FamilyUserId).Select(f => (int?)f.FamilyUserId).FirstOrDefault();
            CurationFamilyRow? row = curation.ViewModel.Families.FirstOrDefault(f => f.FamilyId == largest) ?? curation.ViewModel.Families.FirstOrDefault();
            curation.ViewModel.SelectedFamily = row;
            selectedFamily = row?.FamilyId.ToString(CultureInfo.InvariantCulture) ?? string.Empty;
            selectedName = row?.Name ?? string.Empty;
            selectedProteins = row?.Proteins ?? 0;
            Pump();
            var familyGrid = (DataGrid)curation.FindName("DataGridFamilies");
            // The family pane is widened as a user drags its splitter.
            var splitter = Walk(curation).OfType<GridSplitter>().First(g => g.ResizeDirection == GridResizeDirection.Columns && familyGrid.IsDescendantOf((Visual)g.Parent));
            ColumnDefinition familyPane = ((Grid)splitter.Parent).ColumnDefinitions[0];
            familyPane.Width = new GridLength(FamilyPaneWidth);
            LayoutClient(main, FamiliesClientWidth, FigureClientHeight);
            // A: about nine rows of the family list, from the ID column to the protein count, around the selected family. The
            // table's Full XIC share column is not shown: it is empty for a project quantified by the measured envelope.
            int selectedIndex = row == null ? 0 : Math.Max(0, familyGrid.Items.IndexOf(row));
            int firstFamily = Math.Max(0, selectedIndex - 2);
            FirstRow(familyGrid, firstFamily);
            var columnId = (DataGridColumn)curation.FindName("ColumnFamilyId");
            var columnName = (DataGridColumn)curation.FindName("ColumnFamilyName");
            var columnProteins = (DataGridColumn)curation.FindName("ColumnFamilyProteins");
            // The pane is widened further, as a user drags its splitter, until no shown family name is cut with an ellipsis.
            Untrim(main, FamiliesClientWidth, familyGrid, firstFamily, familyPane, content => TableCrop(content, familyGrid, columnId, columnProteins, 9));
            Capture("families", main, FamiliesClientWidth,
                content => new[] { TableCrop(content, familyGrid, columnId, columnProteins, 9) },
                content => new[] { columnName, columnProteins }.Select(c => AfterText(content, HeaderOf(familyGrid, c))).ToArray());

            // B: the selected family's members, their accession beside their Pfam domains (the two columns moved side by side,
            // as a user drags them), and beside it the Group by evidence steps: family list, evidence, grouping. The two crops of
            // the one screen sit side by side.
            var proteinGrid = (DataGrid)curation.FindName("DataGridResultGrid");
            var columnLocus = (DataGridColumn)curation.FindName("ColumnLocus");
            var columnDomains = (DataGridColumn)curation.FindName("ColumnDomains");
            columnLocus.DisplayIndex = 0;
            columnDomains.DisplayIndex = 1;
            familyPane.Width = new GridLength(NarrowFamilyPaneWidth);
            LayoutClient(main, FamiliesClientWidth, FigureClientHeight);
            FirstRow(proteinGrid, 0);
            // The domain column is widened, as a user drags its edge, until no shown domain list is cut with an ellipsis.
            Untrim(main, FamiliesClientWidth, proteinGrid, 0, null, content => TableCrop(content, proteinGrid, columnLocus, columnDomains, 9));
            // The steps from the family list to the grouping, each with its number and status. The part's own heading ("a Group
            // by evidence", part a of Curate families) is left out: its letter would read as a panel letter in the figure.
            var import = (FrameworkElement)curation.FindName("ButtonImportFamilyList");
            var fetch = (FrameworkElement)curation.FindName("ButtonFetchDomains");
            var group = (FrameworkElement)curation.FindName("ButtonEvidenceGrouping");
            var heading = (FrameworkElement)curation.FindName("TextBlockPartGroupByEvidence");
            var lastStatus = (FrameworkElement)curation.FindName("TextBlockEvidenceGroupingStatus");
            FrameworkElement[] steps = ((Panel)VisualTreeHelper.GetParent(VisualTreeHelper.GetParent(import))).Children.OfType<FrameworkElement>()
                .SkipWhile(e => e != heading).Skip(1).TakeWhile(e => e != lastStatus).Append(lastStatus).Where(e => e.IsVisible)
                .SelectMany(e => e is Grid step ? step.Children.OfType<FrameworkElement>() : new[] { e }).ToArray();
            Capture("family-evidence", main, FamiliesClientWidth,
                content => new[] { TableCrop(content, proteinGrid, columnLocus, columnDomains, 9),
                    Rect.Inflate(steps.Select(e => ContentBounds(content, e)).Aggregate(Rect.Union), 6, 6) },
                content => new[] { AfterText(content, HeaderOf(proteinGrid, columnDomains)), Beside(content, fetch, 1), Beside(content, group, 1) });

            Navigate(main, ShellDestination.Quantify);
            PumpUntil(() => Field<QuantifyControl?>(main, "quantify") is { } shown && Field<Grid>(main, "GridApp").Children.Contains(shown), "Quantify");
            // C: the card with the recorded inputs and settings, from the RAW folder to PatternLab wins, with the length and
            // local confidence filters opened as a user opens them.
            var quantify = Field<QuantifyControl>(main, "quantify");
            foreach (Expander expander in Walk(quantify).OfType<Expander>().Where(e => e.Header as string == "Length and local confidence"))
                expander.IsExpanded = true;
            // The expander opens over several frames; its content is rendered once it has settled.
            for (int frame = 0; frame < 20; frame++) { Pump(); System.Threading.Thread.Sleep(50); }
            var raw = (FrameworkElement)quantify.FindName("TextBoxRawDirectory");
            var patternLab = (FrameworkElement)quantify.FindName("CheckBoxPatternLabWinsScanConflicts");
            var source = Walk(quantify).OfType<FrameworkElement>().First(e => e.Name == "ComboBoxDeNovoSource");
            var points = (FrameworkElement)quantify.FindName("IntegerUpDownMinPoints");
            var isotopes = (FrameworkElement)quantify.FindName("IntegerUpDownIsotopes");
            TextBlock filters = Walk(quantify).OfType<Expander>().Where(e => e.IsExpanded).SelectMany(e => Walk(e).OfType<TextBlock>())
                .First(t => t.Text == "Length and local confidence");
            // The card's settings from the de novo source to PatternLab wins; the input paths above them are left out (a user's
            // path does not belong in a published figure) and the caption names the input files. The card keeps a minimum width,
            // so its settings are crops stacked in reading order, as its wrap panels would place them in a narrower card: the
            // source and the cutoffs it uses, the filters' header with its first two filters, the last filter, and the isotope
            // row with PatternLab wins. A confidence cutoff the recorded source does not use is disabled on the card and is left
            // out with its label (PF3), so an unused setting cannot read as applied; every setting that applies stays.
            var filterControl = (FrameworkElement)quantify.FindName("FilterControl");
            Expander filterExpander = Walk(quantify).OfType<Expander>().First(e => e.IsExpanded && e.Header as string == "Length and local confidence");
            Rect[] SettingsCrops(Visual content)
            {
                Rect B(FrameworkElement e) => BoundsIn(content, e);
                TextBox[] cutoffs = Walk(filterControl).OfType<TextBox>().Where(b => b.IsVisible && !b.IsDescendantOf(filterExpander)).OrderBy(b => B(b).Top).ToArray();
                TextBox[] filterBoxes = Walk(filterExpander).OfType<TextBox>().Where(b => b.IsVisible).OrderBy(b => B(b).Left).ToArray();
                Label lastFilter = Walk(filterExpander).OfType<Label>().OrderBy(l => B(l).Left).Last();
                Label pointsLabel = Walk(quantify).OfType<Label>().First(l => l.Content as string == "Minimum points per peak");
                Label isotopesLabel = Walk(quantify).OfType<Label>().First(l => l.Content as string == "Isotope ceiling");
                double left = B(Walk(filterControl).OfType<Label>().OrderBy(l => B(l).Left).First()).Left - 6;
                double sourceText = ContentBounds(content, Walk(source).OfType<TextBlock>().First(t => Readable(t.Text))).Right;
                double right = Math.Max(sourceText, cutoffs.Where(b => b.IsEnabled).Select(b => B(b).Right).DefaultIfEmpty(0).Max()) + 10;
                // The source row and the cutoff rows in order; each run of shown rows is one crop, kept inside its grid rows so
                // no part of a left-out row's label reaches it.
                Rect Band(FrameworkElement e)
                {
                    var grid = (Grid)VisualTreeHelper.GetParent(e);
                    RowDefinition row = grid.RowDefinitions[Grid.GetRow(e)];
                    return grid.TransformToAncestor(content).TransformBounds(new Rect(0, row.Offset, grid.ActualWidth, row.ActualHeight));
                }
                (FrameworkElement Element, bool Shown)[] rows = new[] { ((FrameworkElement)source, true) }
                    .Concat(cutoffs.Select(b => ((FrameworkElement)b, b.IsEnabled))).ToArray();
                var settings = new List<Rect>();
                for (int i = 0; i < rows.Length; i++)
                {
                    if (!rows[i].Shown) continue;
                    int end = i;
                    while (end + 1 < rows.Length && rows[end + 1].Shown) end++;
                    double top = B(rows[i].Element).Top - 8, bottom = B(rows[end].Element).Bottom + 6;
                    if (i > 0) top = Math.Max(top, Band(rows[i - 1].Element).Bottom);
                    if (end + 1 < rows.Length) bottom = Math.Min(bottom, Band(rows[end + 1].Element).Top);
                    settings.Add(new Rect(new Point(left, top), new Point(right, bottom)));
                    i = end;
                }
                Rect header = new(new Point(B(filterExpander).Left - 2, B(filterExpander).Top - 4), new Point(B(filterBoxes[^2]).Right + 10, B(filterExpander).Bottom + 4));
                Rect last = new(new Point(B(lastFilter).Left - 6, Math.Min(B(lastFilter).Top, B(filterBoxes[^1]).Top) - 6),
                    new Point(B(filterBoxes[^1]).Right + 10, B(filterBoxes[^1]).Bottom + 8));
                Rect isotope = new(new Point(left, Math.Min(B(isotopesLabel).Top, B(isotopes).Top) - 6), new Point(B(points).Right + 10, B(patternLab).Bottom + 8));
                return settings.Append(header).Append(last).Append(isotope).ToArray();
            }
            int quantifyWidth = SmallestShowingWidth(main, content => SettingsCrops(content).Max(r => r.Right));
            Capture("quantify", main, quantifyWidth, SettingsCrops,
                content => new[] { Beside(content, source, -1), AfterText(content, filters),
                    Beside(content, Walk(quantify).OfType<Label>().First(l => l.Content as string == "Minimum points per peak"), -1) }, stacked: true);
            // The source data states the settings the screen shows, read from the same view model; a cutoff the recorded source
            // does not use is kept apart, as recorded but not applied.
            var model = (ComputeXicViewModel)quantify.DataContext;
            (model.Filters.UsesPeaks ? settings : unusedSettings).Add(("PEAKS minimum ALC (%)", model.Filters.PeaksMinimumAlc));
            (model.Filters.UsesDeepNovo ? settings : unusedSettings).Add(("DeepNovo minimum SCORE (%)", model.Filters.DeepNovoMinimumScore));
            shownCutoffs = (model.Filters.UsesPeaks ? 1 : 0) + (model.Filters.UsesDeepNovo ? 1 : 0);
            settings.InsertRange(0, new[] { ("De novo source", source is ComboBox { Text.Length: > 0 } box ? box.Text : model.Filters.ModeTag) });
            settings.AddRange(new[]
            {
                ("Minimum length", model.Filters.MinimumLength),
                ("Consecutive residues", model.Filters.StretchLength), ("At least (%)", model.Filters.StretchFloor),
                ("Isotope ceiling", model.IsotopeCount.ToString(CultureInfo.InvariantCulture)),
                ("Minimum points per peak", model.MinPointsForQuant.ToString(CultureInfo.InvariantCulture)),
                ("PatternLab wins conflicting precursors", model.PatternLabWinsScanConflicts ? "yes" : "no"),
            });

            Navigate(main, ShellDestination.Results);
            PumpUntil(() => Field<AnalyticsControl?>(main, "analytics") != null && !Field<bool>(main, "analyticsInProgress"), "Results", 600);
            // D: the family chart at its smallest choice, ten families, with the rows that close the measured signal: names,
            // the full bar tracks and the value column (identified + de novo); the heading and the legend are in the caption.
            var results = Field<AnalyticsControl>(main, "analytics");
            var topN = (ComboBox)results.FindName("ComboBoxFamilyTopN");
            topN.SelectedItem = topN.Items.OfType<ComboBoxItem>().First(item => item.Tag as string == "10");
            Pump();
            FamilyContributionChart Chart() => Walk((Visual)results.FindName("PanelFamilyChart")).OfType<FamilyContributionChart>().First();
            // No name in D may be cut (PF3), and a reader sees no internal family ID (PF3b). The chart's rows carry each
            // family's full label beside the one the screen shortens at 34 characters; D shows its display name, that label
            // without the "F<id> · " the screen prefixes, and a name two shown families share keeps its ID so the rows stay
            // distinct. The closing rows' one-line descriptions, which the name gutter cuts, are left out (the caption names
            // those rows). Only the drawn rows' text changes, never a value or the order, and the window is widened, as the
            // chart's name gutter grows with it, until no name is cut.
            static string DisplayName(FamilyContributionBar bar)
            {
                string prefix = bar.FamilyUserId is int id ? "F" + id.ToString(CultureInfo.CurrentCulture) + " · " : string.Empty;
                return prefix.Length > 0 && bar.FullLabel.StartsWith(prefix, StringComparison.Ordinal) ? bar.FullLabel[prefix.Length..] : bar.FullLabel;
            }
            var sharedNames = Chart().Bars.Where(bar => bar.Kind == FamilyContributionBarKind.Family && bar.FullLabel.Length > 0)
                .GroupBy(DisplayName).Where(names => names.Count() > 1).Select(names => names.Key).ToHashSet(StringComparer.Ordinal);
            foreach (FamilyContributionBar bar in Chart().Bars)
            {
                if (bar.Kind == FamilyContributionBarKind.Family && bar.FullLabel.Length > 0)
                    bar.Label = sharedNames.Contains(DisplayName(bar)) ? bar.FullLabel : DisplayName(bar);
                else if (bar.Kind != FamilyContributionBarKind.Family) bar.Description = string.Empty;
            }
            Chart().InvalidateVisual();
            Pump();
            int resultsWidth = SmallestShowingWidth(main, content => ChartCrop(content, Chart()).Right, () => ChartCuts(Chart()).Length == 0);
            Capture("results", main, resultsWidth,
                content => new[] { ChartCrop(content, Chart()) },
                content => ChartAnchors(content, Chart()), ChartTextUnits);
            // The readings D shows: the rows the chart draws at its height, and the base its percents divide by.
            FamilyContributionChart chart = Chart();
            shownBars.AddRange(chart.BarsAtHeight(chart.ActualHeight));
            chartHeading = chart.Heading;
            measuredEnvelope = chart.MeasuredEnvelope;
            chartPercent = chart.PercentApplies;
            // Measured as the chart draws them at the captured width: a name still cut refuses the figure.
            chartCut.AddRange(ChartCuts(chart));
            if (chartCut.Count > 0) throw new InvalidOperationException("Panel D shows text cut by the chart: \"" + chartCut[0] + "\".");
        }
        finally { main.Close(); }
        if (FileHash(projectPath) != before) throw new InvalidOperationException("The project changed during the workflow figure.");

        int families = fcf.MyExtendedFastaItems.Where(i => !SequenceLabels.IsDecoy(i.SequenceIdentifier ?? string.Empty)).Select(i => i.UserID).Distinct().Count();
        int proteins = fcf.MyExtendedFastaItems.Count(i => !SequenceLabels.IsDecoy(i.SequenceIdentifier ?? string.Empty));
        int runs = manifest.PerRunTic.Count;
        // The input files by name only, as the project records them (scientific inputs and de novo exports).
        string[] inputFiles = manifest.ScientificInputFingerprints.Keys.Concat(manifest.DeNovoInputs.Select(input => input.FilePath))
            .Select(Path.GetFileName).OfType<string>().Where(name => name.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase)
            .Order(StringComparer.OrdinalIgnoreCase).ToArray();
        double? selectedShare = manifest.FamilyRunShares?.Families.FirstOrDefault(f => f.FamilyUserId.ToString(CultureInfo.InvariantCulture) == selectedFamily)?.MeanShare;
        // The caption is a legend (PF2: under about 1,200 characters); the recorded settings, the family mapping, the input
        // files and D's readings are registered as source data, and the screen sizes and printed text sizes go to the JSON.
        var panels = new[]
        {
            new WorkflowPanel("A", "families", "Families from sequence clustering", "the family table", new[] { "family name", "member proteins" }),
            new WorkflowPanel("B", "family-evidence", "Domain evidence places proteins in list families",
                "a family's proteins and Pfam domains beside the evidence steps", new[] { "domains", "fetch evidence", "group by evidence" }),
            new WorkflowPanel("C", "quantify", "Quantify with the recorded settings", "the recorded Quantify settings",
                new[] { "de novo source and its " + (shownCutoffs == 1 ? "cutoff" : "cutoffs"), "length and local-confidence filters",
                    "isotope ceiling and minimum points per peak" }),
            // D's order is the chart's: largest total (identified + de novo) first, while the number inside a bar is the
            // segment's own share. The title states the order and callout 1 the number, as the app's chart cannot be changed.
            new WorkflowPanel("D", "results", "Family shares of the measured signal, largest total first",
                "the Results chart: the ten largest families, then the rows that close the measured signal",
                new[] { "identified in blue, de novo in green, each segment number its own share", "closing rows" }),
        };
        // The caption is a legend under about 1,200 characters with its label key (PF3b); what it leaves out is kept here
        // for the Methods and written to workflow-figure.json.
        string[] methodsNotes =
        {
            "Project: " + Path.GetFileName(projectPath) + ", " + proteins.ToString("N0", CultureInfo.InvariantCulture) + " target proteins, "
                + families.ToString("N0", CultureInfo.InvariantCulture) + " families, " + runs.ToString(CultureInfo.InvariantCulture) + " runs; the screens are rendered off screen in the light theme and cropped, nothing is drawn by hand.",
            "A: the family table, clustered families grouped with the user's family list, nine rows around the family with the largest stored family-unique share.",
            "B: that family's proteins with accession and Pfam domain columns side by side, beside the Group by evidence steps.",
            "C: the Quantify settings card in " + CountWord(rendered["quantify"].Crops.Length) + " crops stacked in reading order; input paths and any confidence cutoff the recorded de novo source does not use are left out.",
            "D: the Results family chart at ten families with display names (no internal family IDs) and the closing rows (other families, contaminants, shared between families, unattributed) without their one-line descriptions; heading and legend left out.",
        };

        // 2 x 2 at 175 mm. Each panel has its own scale (points per screen unit): a row's two crops fill the width at equal
        // heights where both panels' smallest screen text still prints at 5 pt, otherwise the one below its floor is held at
        // the floor and the other takes the rest. A panel still below 5 pt refuses the figure.
        const double widthPoints = 175 * 72 / 25.4, gap = 8, labelBand = 13;
        double Units(int i, bool width) => (width ? rendered[panels[i].File].PixelWidth : rendered[panels[i].File].PixelHeight) / FigureScale;
        double Floor(int i) => MinimumScreenTextPoints / rendered[panels[i].File].SmallestTextUnits;
        var scale = new double[panels.Length];
        for (int left = 0; left < panels.Length; left += 2)
        {
            int right = left + 1;
            double room = widthPoints - gap;
            double sl = room / (Units(left, true) + Units(right, true) * Units(left, false) / Units(right, false)), sr = sl * Units(left, false) / Units(right, false);
            if (sl < Floor(left)) { sl = Floor(left); sr = (room - Units(left, true) * sl) / Units(right, true); }
            else if (sr < Floor(right)) { sr = Floor(right); sl = (room - Units(right, true) * sr) / Units(left, true); }
            scale[left] = sl; scale[right] = sr;
        }
        for (int i = 0; i < panels.Length; i++)
        {
            double printed = rendered[panels[i].File].SmallestTextUnits * scale[i];
            if (printed < MinimumScreenTextPoints)
                throw new InvalidOperationException("Panel " + panels[i].Letter + "'s smallest screen text prints at " + printed.ToString("0.00", CultureInfo.InvariantCulture)
                    + " pt, below " + MinimumScreenTextPoints.ToString(CultureInfo.InvariantCulture) + " pt: crop tighter or narrow the step's window.");
        }
        double[] rowHeight = { Math.Max(Units(0, false) * scale[0], Units(1, false) * scale[1]), Math.Max(Units(2, false) * scale[2], Units(3, false) * scale[3]) };
        double heightPoints = 2 * labelBand + rowHeight[0] + rowHeight[1] + gap;
        var figure = new PublicationFigure(PublicationSize.DoubleColumn, heightPoints * 25.4 / 72, "FamilyQuant workflow");
        static string P(double value) => value.ToString("R", CultureInfo.InvariantCulture);
        static double? Number(string text) => double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double value) ? value : null;
        double? Share(double value) => chartPercent ? value / measuredEnvelope : null;

        var caption = new StringBuilder();
        // D's own base comes in the first clause (PF3): its percents are of the whole measured signal, not of the signal
        // credited to families, and pooled and mean-of-run aggregations need not order a family's values the same way.
        caption.Append("Figure 1. The FamilyQuant workflow in the program's own screens, with D's ")
            .Append(chartPercent ? "percentages of the whole measured signal" : "values as raw measured signal").Append(" (PSM and de novo), from one saved project (")
            .Append(runs.ToString(CultureInfo.InvariantCulture)).Append(" runs); nothing is drawn by hand. ");
        foreach (WorkflowPanel panel in panels)
            caption.Append(panel.Letter).Append(", ").Append(panel.Caption).Append(" (")
                .Append(string.Join("; ", panel.Callouts.Select((text, c) => (c + 1).ToString(CultureInfo.InvariantCulture) + ", " + text))).Append("). ");
        if (fcf.ReportFamilyNames == ReportFamilyNameChoice.OtherLanguageName)
            caption.Append("A and D show the report display names. ");
        caption.Append("Settings and readings are in the source data.");
        figure.Caption = caption.ToString();
        Console.WriteLine("  caption " + figure.Caption.Length.ToString(CultureInfo.InvariantCulture) + " characters");

        // FIGD source data: the recorded settings, the selected family and D's shown readings, each panel image tied to its
        // study, each callout to its text. The label key lists the abbreviation of each family D shows, from the project's
        // display labels, as the other figures print them in tight space.
        figure.RegisterStudy("project", new { File = Path.GetFileName(projectPath), Sha256 = before, TargetProteins = proteins, Families = families, Runs = runs, InputFiles = inputFiles });
        figure.RegisterStudy("recorded_settings", settings.ToDictionary(s => s.Name, s => s.Value));
        if (unusedSettings.Count > 0)
            figure.RegisterStudy("recorded_settings_not_used_by_the_de_novo_source", unusedSettings.ToDictionary(s => s.Name, s => s.Value));
        if (manifest.FamilyMapping is { } mapping)
            figure.RegisterStudy("family_mapping", new { IdentityPercent = 100 * mapping.MinIdentity, mapping.MinimumHomologyLength,
                SharedDomainAttribution = mapping.SharedDomainAttribution != null, ShortWindowEvidence = mapping.ShortWindowEvidence?.Method });
        figure.RegisterStudy("selected_family", new { FamilyUserId = selectedFamily, DisplayName = selectedName, Proteins = selectedProteins, StoredMeanShare = selectedShare });
        figure.RegisterStudy("results_chart", new
        {
            Heading = chartHeading, MeasuredEnvelope = measuredEnvelope, Percent = chartPercent,
            Rows = shownBars.Select(bar => new { bar.Kind, bar.FamilyUserId, bar.FamilyCount, bar.Label, bar.Identified, bar.DeNovo,
                IdentifiedShare = Share(bar.Identified), DeNovoShare = Share(bar.DeNovo) }),
        });
        figure.RegisterStudy("callouts", panels.ToDictionary(panel => panel.Letter, panel => panel.Callouts));
        var displayLabels = ReportFamilyNames.SourceLabels(fcf);
        foreach (FamilyContributionBar bar in shownBars.Where(bar => bar.Kind == FamilyContributionBarKind.Family))
            if (bar.FamilyUserId is int id && displayLabels.TryGetValue(id, out string? label)) figure.FamilyLabel(label, "", 0, CalloutPoints, tight: true);
        PublicationDatum PanelSource(int i) => panels[i].Letter switch
        {
            "A" or "B" => new(panels[i].Letter, "screen", panels[i].Title, null, "screen image", "selected_family", "FamilyUserId " + selectedFamily,
                Values: new Dictionary<string, double?> { ["member proteins"] = selectedProteins, ["stored mean share of the measured signal"] = selectedShare }),
            "C" => new("C", "screen", panels[i].Title, null, "screen image", "recorded_settings", "settings",
                Values: settings.Where(setting => Number(setting.Value) != null).ToDictionary(setting => setting.Name, setting => Number(setting.Value))),
            _ => new("D", "screen", panels[i].Title, null, chartPercent ? "share of the measured signal" : "measured envelope", "results_chart", "Rows",
                Values: shownBars.SelectMany(bar => new[] { (bar.Label + " | identified", chartPercent ? Share(bar.Identified) : bar.Identified),
                    (bar.Label + " | de novo", chartPercent ? Share(bar.DeNovo) : bar.DeNovo) }).GroupBy(pair => pair.Item1).ToDictionary(g => g.Key, g => g.First().Item2)),
        };
        for (int i = 0; i < panels.Length; i++)
        {
            double s = scale[i];
            double x = i % 2 == 0 ? 0 : Units(i - 1, true) * scale[i - 1] + gap, y = i / 2 * (labelBand + rowHeight[0] + gap);
            double panelWidth = Units(i, true) * s, panelHeight = Units(i, false) * s;
            figure.Text(x, y + 9, panels[i].Letter, 9, bold: true);
            figure.Text(x + 10, y + 9, panels[i].Title, 8);
            using (figure.Source(PanelSource(i)))
                figure.Image(x, y + labelBand, panelWidth, panelHeight, rendered[panels[i].File].Png, panels[i].Title);
            figure.Path("M" + P(x) + " " + P(y + labelBand) + "h" + P(panelWidth) + "v" + P(panelHeight) + "h" + P(-panelWidth) + "z",
                "none", FamilyColours.Neutral("unattributed"), .5);
            // Numbered callouts in figure type, on the named controls' edges, kept inside the panel.
            Callout[] anchors = rendered[panels[i].File].Anchors;
            for (int c = 0; c < anchors.Length; c++)
            {
                double cx = Math.Clamp(x + anchors[c].At.X * s + anchors[c].Side * (CalloutRadius + 1), x + CalloutRadius, x + panelWidth - CalloutRadius);
                double cy = Math.Clamp(y + labelBand + anchors[c].At.Y * s, y + labelBand + CalloutRadius, y + labelBand + panelHeight - CalloutRadius);
                string number = (c + 1).ToString(CultureInfo.InvariantCulture);
                using (figure.Source(new PublicationDatum(panels[i].Letter, "callout", number + ", " + panels[i].Callouts[c], null, "callout", "callouts",
                    panels[i].Letter + "[" + c.ToString(CultureInfo.InvariantCulture) + "]", Cell: "callout " + panels[i].Letter + number)))
                {
                    // A badge, not a data marker: a filled round path under its number (circles are markers to the geometry gate).
                    figure.Path("M" + P(cx - CalloutRadius) + " " + P(cy) + "a" + P(CalloutRadius) + " " + P(CalloutRadius) + " 0 1 0 " + P(2 * CalloutRadius)
                        + " 0a" + P(CalloutRadius) + " " + P(CalloutRadius) + " 0 1 0 " + P(-2 * CalloutRadius) + " 0z", FamilyColours.PublicationInk);
                    figure.Text(cx, cy + CalloutPoints * .35, number, CalloutPoints, "middle", FamilyColours.PublicationPaper, bold: true);
                }
            }
        }
        PublicationFigureFiles files = PublicationFigureWriter.Write(figure, Path.Combine(output, "workflow_175mm"));

        File.Copy(files.Caption, Path.Combine(output, "caption.txt"));
        File.WriteAllText(Path.Combine(output, "workflow-figure.json"), JsonSerializer.Serialize(new
        {
            Project = projectPath, ProjectSha256 = before, ProjectUnchanged = true, SelectedFamilyUserId = selectedFamily,
            ScreenTextScalePointsPerUnit = scale, ClientHeight = FigureClientHeight, PixelScale = FigureScale, Theme = "light",
            WindowsOnDesktop = 0, RecordedSettings = settings.ToDictionary(s => s.Name, s => s.Value),
            RecordedSettingsNotUsed = unusedSettings.ToDictionary(s => s.Name, s => s.Value), ChartTextCut = chartCut,
            ChartRows = "display names: the chart row's full label without its internal family ID, kept only for a name two shown families share; closing rows without their descriptions",
            MethodsNotes = methodsNotes,
            ChartHeading = chartHeading, CaptionCharacters = figure.Caption.Length,
            Panels = panels.Select((p, i) => new { p.Letter, p.Title, p.Callouts, Png = "panels/" + p.File + ".png", Window = "panels/" + p.File + "-window.png",
                rendered[p.File].ClientWidth, rendered[p.File].PixelWidth, rendered[p.File].PixelHeight,
                Crops = rendered[p.File].Crops.Select(c => new[] { c.X, c.Y, c.Width, c.Height }),
                SmallestTextUnits = rendered[p.File].SmallestTextUnits, SmallestTextPoints = rendered[p.File].SmallestTextUnits * scale[i] }),
            Figure = new[] { files.Svg, files.Png, files.Pdf, files.SourceData, files.SourceStudy, files.LabelKey, files.Caption }.Select(Path.GetFileName),
        }, new JsonSerializerOptions { WriteIndented = true }), new UTF8Encoding(false));
        Console.WriteLine("Workflow figure: " + files.Png);
        return 0;
    }

    private static string CountWord(int count) => count is >= 1 and <= 6
        ? new[] { "one", "two", "three", "four", "five", "six" }[count - 1] : count.ToString(CultureInfo.InvariantCulture);

    private static Rect BoundsIn(Visual content, FrameworkElement element) =>
        element.TransformToAncestor(content).TransformBounds(new Rect(0, 0, element.ActualWidth, element.ActualHeight));
    /// <summary>An element's bounds, narrowed to its text for a stretched text block, so a crop follows what is shown.</summary>
    private static Rect ContentBounds(Visual content, FrameworkElement element)
    {
        double width = element is TextBlock text ? Math.Min(element.ActualWidth, text.DesiredSize.Width - text.Margin.Left - text.Margin.Right) : element.ActualWidth;
        return element.TransformToAncestor(content).TransformBounds(new Rect(0, 0, Math.Max(1, width), element.ActualHeight));
    }
    /// <summary>A callout just outside an element's left (-1) or right (+1) edge, at its middle.</summary>
    private static Callout Beside(Visual content, FrameworkElement element, int side)
    {
        Rect r = BoundsIn(content, element);
        return new(new Point(side < 0 ? r.Left : r.Right, r.Top + r.Height / 2), side);
    }
    /// <summary>A callout just after the text a header shows.</summary>
    private static Callout AfterText(Visual content, FrameworkElement header)
    {
        TextBlock text = Walk(header).OfType<TextBlock>().First(t => Readable(t.Text));
        Rect r = ContentBounds(content, text);
        return new(new Point(r.Right, r.Top + r.Height / 2), 1);
    }

    private static DataGridColumnHeader HeaderOf(DataGrid grid, DataGridColumn column) =>
        Walk(grid).OfType<DataGridColumnHeader>().First(header => ReferenceEquals(header.Column, column));

    /// <summary>Scrolls a table so <paramref name="index"/> is its first row (item scrolling) and to its left edge.</summary>
    private static void FirstRow(DataGrid grid, int index)
    {
        ScrollViewer viewer = Walk(grid).OfType<ScrollViewer>().First();
        viewer.ScrollToHorizontalOffset(0);
        viewer.ScrollToVerticalOffset(index);
        Pump();
        grid.UpdateLayout();
    }

    /// <summary>A table's header and its first <paramref name="rows"/> shown rows, from one column's left edge to another's right edge.</summary>
    private static Rect TableCrop(Visual content, DataGrid grid, DataGridColumn first, DataGridColumn last, int rows)
    {
        Rect header = Rect.Union(BoundsIn(content, HeaderOf(grid, first)), BoundsIn(content, HeaderOf(grid, last)));
        Rect table = BoundsIn(content, grid);
        Rect[] shown = Walk(grid).OfType<DataGridRow>().Where(r => r.IsVisible).Select(r => BoundsIn(content, r))
            .Where(r => r.Top >= header.Bottom - 1 && r.Bottom <= table.Bottom + 1).OrderBy(r => r.Top).Take(rows).ToArray();
        double bottom = shown.Length == 0 ? header.Bottom : shown[^1].Bottom;
        // Flush with the first column (no row-header sliver) and with the last row (no part of the next one).
        var crop = new Rect(header.Left + 1, header.Top - 2, header.Width - 1, bottom - header.Top + 3);
        crop.Intersect(table);
        return crop;
    }

    /// <summary>Widens what cuts the crop's text with an ellipsis, as a user drags a column edge or the pane splitter: a column
    /// of fixed width by its missing width, a star column (or a header) through <paramref name="pane"/>. The table is scrolled
    /// back to <paramref name="first"/> after each pass, so the same rows are measured.</summary>
    private static void Untrim(Window window, int width, DataGrid grid, int first, ColumnDefinition? pane, Func<Visual, Rect> crop)
    {
        for (int pass = 0; ; pass++)
        {
            var cut = Trimmed((Visual)window.Content, crop((Visual)window.Content)).ToArray();
            if (cut.Length == 0) return;
            if (pass == 6) throw new InvalidOperationException("Text stays cut with an ellipsis: \"" + cut[0].Text.Text + "\".");
            var honoured = new List<Func<bool>>();
            foreach (var column in cut.GroupBy(t => Ancestor<DataGridCell>(t.Text)?.Column))
            {
                double missing = Math.Ceiling(column.Max(t => t.Missing)) + 2;
                Console.WriteLine("    widen " + (column.Key?.Header ?? "pane") + " by " + missing.ToString("0", CultureInfo.InvariantCulture) + " units");
                if (column.Key is { Width.IsStar: false } fixedWidth)
                {
                    // A star column takes back width given to a fixed one, so the table's star columns are first fixed at their
                    // shown width, as dragging their edges would fix them.
                    foreach (DataGridColumn star in grid.Columns.Where(c => c.Width.IsStar)) star.Width = new DataGridLength(star.ActualWidth);
                    double target = fixedWidth.ActualWidth + missing;
                    fixedWidth.Width = new DataGridLength(target);
                    honoured.Add(() => fixedWidth.ActualWidth >= target - .5);
                }
                else if (pane != null)
                {
                    double target = pane.ActualWidth + missing;
                    pane.Width = new GridLength(target);
                    honoured.Add(() => pane.ActualWidth >= target - .5);
                }
                else throw new InvalidOperationException("No column or pane to widen for \"" + column.First().Text.Text + "\" at "
                    + BoundsIn((Visual)window.Content, column.First().Text).ToString(CultureInfo.InvariantCulture) + ".");
            }
            LayoutClient(window, width, FigureClientHeight);
            // The layout takes a few frames to honour a new width.
            for (int frame = 0; frame < 40 && !honoured.All(done => done()); frame++) { Pump(); System.Threading.Thread.Sleep(25); }
            FirstRow(grid, first);
        }
    }

    /// <summary>The shown one-line text blocks inside <paramref name="region"/> (at least half their height visible in it) whose
    /// text is wider than the block, which the layout cuts with an ellipsis, with the width each is missing.</summary>
    private static IEnumerable<(TextBlock Text, double Missing)> Trimmed(Visual content, Rect region) => Walk(content).OfType<TextBlock>()
        .Where(t => t.IsVisible && t.ActualWidth > 0 && t.TextTrimming != TextTrimming.None && t.TextWrapping == TextWrapping.NoWrap && Readable(t.Text))
        .Where(t => Rect.Intersect(region, VisibleBounds(content, t)) is { IsEmpty: false, Width: > 1 } shown && shown.Height >= t.ActualHeight / 2)
        .Select(t => (t, new FormattedText(t.Text, CultureInfo.CurrentCulture, t.FlowDirection, new Typeface(t.FontFamily, t.FontStyle, t.FontWeight, t.FontStretch),
            t.FontSize, Brushes.Black, VisualTreeHelper.GetDpi(t).PixelsPerDip).WidthIncludingTrailingWhitespace - (t.ActualWidth - t.Padding.Left - t.Padding.Right)))
        .Where(t => t.Item2 > .5);

    /// <summary>An element's bounds as far as they are shown: clipped by every scrolling or clipping ancestor, so a cell under
    /// a narrow pane's edge is not read as text beside it.</summary>
    private static Rect VisibleBounds(Visual content, FrameworkElement element)
    {
        Rect shown = BoundsIn(content, element);
        for (DependencyObject? node = VisualTreeHelper.GetParent(element); node != null && !ReferenceEquals(node, content); node = VisualTreeHelper.GetParent(node))
            if (node is FrameworkElement clip && (clip is ScrollContentPresenter || clip.ClipToBounds))
                shown.Intersect(BoundsIn(content, clip));
        return shown;
    }

    private static T? Ancestor<T>(DependencyObject element) where T : DependencyObject
    {
        for (DependencyObject? node = element; node != null; node = VisualTreeHelper.GetParent(node))
            if (node is T found) return found;
        return null;
    }

    /// <summary>The names and row descriptions the chart cuts with an ellipsis at its size, measured as it draws them: the
    /// fold shortens a family name to 34 characters (its full name stays in FullLabel), and the name gutter is 42% of the
    /// chart's width, at most 300 units.</summary>
    private static string[] ChartCuts(FamilyContributionChart chart)
    {
        double barLeft = Math.Min(300, chart.ActualWidth * 0.42), gutter = Math.Max(20, barLeft - 10);
        var drawn = FamilyContributionPlot.FitToHeight(chart.Bars, FamilyContributionPlot.BarCapacity(chart.ActualHeight));
        double area = Math.Max(1, chart.ActualHeight - FamilyContributionPlot.TopBand - FamilyContributionPlot.LegendBand);
        double step = (area + FamilyContributionPlot.BarGap) / drawn.Count;
        double gap = step < 1 + FamilyContributionPlot.BarGap ? Math.Max(0, step - 1) : FamilyContributionPlot.BarGap;
        double barHeight = Math.Min(FamilyContributionPlot.MaxBarHeight, Math.Max(1, step - gap));
        static double Width(string text, double size, bool bold) => new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
            new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, bold ? FontWeights.Bold : FontWeights.Normal, FontStretches.Normal), size, Brushes.Black, 96).Width;
        var cut = new List<string>();
        foreach (FamilyContributionBar bar in drawn)
        {
            // The fold itself shortens a family name to 34 characters; its full name stays in FullLabel.
            if (bar.FullLabel.Length > 0 && !bar.FullLabel.EndsWith(bar.Label, StringComparison.Ordinal)) cut.Add(bar.FullLabel + " (shown as \"" + bar.Label + "\")");
            double name = Width(bar.Label, 11, bar.Kind != FamilyContributionBarKind.Family);
            if (name > gutter - 6) { cut.Add(bar.Label); name = gutter - 6; }
            double room = barLeft - 10 - (4 + name + 8);
            if (bar.Kind != FamilyContributionBarKind.Contaminants && bar.Description.Length > 0 && room > 30 && barHeight >= 11 && Width(bar.Description, 10, false) > room)
                cut.Add(bar.Label + ": " + bar.Description);
        }
        return cut.ToArray();
    }

    /// <summary>The chart's rows below its heading: names, full bar tracks and the value column to the end of its longest label
    /// (the chart's own label text, measured as the chart draws it). The legend below the rows is left out; the caption names
    /// the colours.</summary>
    private static Rect ChartCrop(Visual content, FamilyContributionChart chart)
    {
        Rect bounds = BoundsIn(content, chart);
        double barLeft = Math.Min(300, chart.ActualWidth * 0.42), trackRight = barLeft + Math.Max(1, chart.ActualWidth - barLeft - 224);
        double values = chart.BarsAtHeight(chart.ActualHeight).Select(bar => new FormattedText(chart.BarValueLabel(bar), CultureInfo.CurrentCulture,
            FlowDirection.LeftToRight, new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal,
                bar.Kind == FamilyContributionBarKind.Family ? FontWeights.Normal : FontWeights.Bold, FontStretches.Normal), 10, Brushes.Black, 96).Width)
            .DefaultIfEmpty(0).Max();
        double right = Math.Min(chart.ActualWidth, trackRight + 8 + values + 6);
        // The last row ends at the legend band, so 4 units below it keep its outline whole (PF3b); the legend starts 6 below.
        return new Rect(bounds.Left - 6, bounds.Top + FamilyContributionPlot.TopBand - 8, right + 6,
            chart.ActualHeight - FamilyContributionPlot.TopBand - FamilyContributionPlot.LegendBand + 8 + 4);
    }

    /// <summary>The smallest client width, from <see cref="NarrowestClientWidth"/> in steps of 20, at which the panel's right
    /// edge is inside the window (and <paramref name="whole"/>, when given, holds): the screens keep a minimum content width
    /// and clip, rather than reflow, a narrower window.</summary>
    private static int SmallestShowingWidth(Window window, Func<Visual, double> right, Func<bool>? whole = null)
    {
        for (int width = NarrowestClientWidth; width < WidestClientWidth; width += 20)
        {
            LayoutClient(window, width, FigureClientHeight);
            if (right((Visual)window.Content) <= width - 2 && (whole?.Invoke() ?? true)) return width;
        }
        return WidestClientWidth;
    }

    /// <summary>The second family's bar and the first row that is not a family, at the right end of their tracks (left of
    /// it, where a bar below the largest leaves the track empty), from the chart's own row layout.</summary>
    private static Callout[] ChartAnchors(Visual content, FamilyContributionChart chart)
    {
        Rect bounds = BoundsIn(content, chart);
        var drawn = FamilyContributionPlot.FitToHeight(chart.Bars, FamilyContributionPlot.BarCapacity(chart.ActualHeight));
        double area = Math.Max(1, chart.ActualHeight - FamilyContributionPlot.TopBand - FamilyContributionPlot.LegendBand);
        double step = (area + FamilyContributionPlot.BarGap) / drawn.Count, barLeft = Math.Min(300, chart.ActualWidth * 0.42);
        double trackRight = barLeft + Math.Max(1, chart.ActualWidth - barLeft - 224);
        int closing = Math.Max(0, drawn.FindIndex(bar => bar.Kind != FamilyContributionBarKind.Family));
        Callout Row(int index) => new(new Point(bounds.Left + trackRight, bounds.Top + FamilyContributionPlot.TopBand + (index + .5) * step), -1);
        return new[] { Row(Math.Min(1, drawn.Count - 1)), Row(closing) };
    }

    /// <summary>The text shown inside <paramref name="region"/>: text blocks and text boxes with text, with their font sizes.
    /// Icon glyphs (characters of the Private Use Area, as the icon font draws chevrons and checks) are not text.</summary>
    private static IEnumerable<(double Size, string Text, string Kind)> ShownText(Visual content, Rect region) => Walk(content).OfType<FrameworkElement>()
        .Where(e => e.IsVisible && e.ActualWidth > 0 && e.ActualHeight > 0
            && e switch { TextBlock t => Readable(t.Text), TextBox b => Readable(b.Text), _ => false })
        .Where(e => region.IntersectsWith(BoundsIn(content, e)))
        .Select(e => e is TextBlock t ? (t.FontSize, t.Text, e.GetType().Name + " in " + VisualTreeHelper.GetParent(e)?.GetType().Name)
            : (((TextBox)e).FontSize, ((TextBox)e).Text, "TextBox"));

    private static bool Readable(string? text) => !string.IsNullOrWhiteSpace(text) && text.Any(c => !char.IsWhiteSpace(c) && c is < '' or > '');

    /// <summary>The smallest font among the text shown inside <paramref name="region"/>.</summary>
    private static double SmallestText(Visual content, Rect region) =>
        ShownText(content, region).Select(t => t.Size).DefaultIfEmpty(double.PositiveInfinity).Min();

    /// <summary>Every shown window must sit off screen, where <see cref="ShowOffScreen"/> puts it: none may reach the desktop.</summary>
    private static void RequireOffScreen()
    {
        foreach (Window window in Application.Current.Windows)
            if (window.IsVisible && !(window.Left <= -10000 && window.Top <= -10000))
                throw new InvalidOperationException("A window reached the desktop: " + window.GetType().Name + " \"" + window.Title + "\".");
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
            RequireOffScreen();
            System.Threading.Thread.Sleep(50);
        }
        Pump();
    }

    /// <summary>Sizes the window's client view and lays it out, so bounds read now match what is rendered.</summary>
    private static void LayoutClient(Window window, int width, int height)
    {
        window.Width = width;
        window.Height = height;
        Pump();
        var content = (FrameworkElement)window.Content;
        content.Measure(new Size(width, height));
        content.Arrange(new Rect(0, 0, width, height));
        content.UpdateLayout();
        Pump();
    }

    /// <summary>A window's client view drawn at <paramref name="scale"/> times the pixel density, as <see cref="Save"/> draws it at 1.</summary>
    private static BitmapSource RenderBitmap(Window window, int width, int height, double scale)
    {
        LayoutClient(window, width, height);
        var content = (FrameworkElement)window.Content;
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
