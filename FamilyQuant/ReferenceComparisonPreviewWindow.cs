using FamilyQuant.Report;
using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Xml.Linq;

namespace FamilyQuant;

/// <summary>Paints the same vector scene as the publication SVG. Hover/focus changes only
/// opacity and centre readings, never the source profiles or percentages.</summary>
public sealed class ReferencePublicationView : FrameworkElement
{
    private static readonly Brush InkBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(FamilyColours.PublicationInk));
    private static readonly Brush PaperBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(FamilyColours.PublicationPaper));
    private readonly ReferenceComparisonDrawing drawing;
    private readonly XElement[] marks;
    private readonly string[] drawnKeys;
    private readonly List<(Geometry Geometry, string Family)> hits = new();
    private double scale = 1;
    public string? HighlightedFamily { get; private set; }
    public ReferencePublicationView(ReferenceComparisonDrawing drawing)
    {
        this.drawing = drawing; marks = XElement.Parse(drawing.Scene.BuildSvg()).Elements().ToArray();
        drawnKeys = marks.Select(mark => mark.Attribute("data-family")?.Value).OfType<string>()
            .Where(key => key.Length > 0).Distinct(StringComparer.Ordinal).ToArray();
        ToolTip = "Hover a family or use arrow keys to highlight it across all profiles. Shares use the comparison table's one-decimal display.";
        Focusable = true;
        MouseMove += (_, e) => HighlightAt(e.GetPosition(this));
        MouseLeave += (_, _) => Highlight(null);
        KeyDown += (_, e) =>
        {
            if (e.Key is Key.Right or Key.Down) MoveHighlight(1);
            else if (e.Key is Key.Left or Key.Up) MoveHighlight(-1);
            else if (e.Key == Key.Escape) { Highlight(null); e.Handled = true; return; } else return;
            e.Handled = true;
        };
    }
    public void HighlightAt(Point point)
    {
        if (scale <= 0) return;
        point = new(point.X / scale, point.Y / scale);
        Highlight(hits.LastOrDefault(hit => hit.Geometry.FillContains(point)
            || hit.Geometry.StrokeContains(new Pen(InkBrush, 5), point)).Family);
    }
    public void MoveHighlight(int direction)
    {
        if (drawnKeys.Length == 0 || direction == 0) return;
        int index = Array.IndexOf(drawnKeys, HighlightedFamily);
        index = index < 0 ? direction > 0 ? 0 : drawnKeys.Length - 1
            : (index + Math.Sign(direction) + drawnKeys.Length) % drawnKeys.Length;
        Highlight(drawnKeys[index]);
    }
    /// <summary>The named table's display cell, used verbatim in the highlighted centre.</summary>
    public string? HighlightedShareText(int profile)
    {
        if (HighlightedFamily == null || profile < 0 || profile >= drawing.Profiles.Count) return null;
        string? cell = drawing.ThreeProfileTable.Rows.FirstOrDefault(row => row[0] == "Default"
            && row[1] == drawing.Profiles[profile].Name && row[2] == HighlightedFamily)?[5];
        return string.IsNullOrEmpty(cell) ? null : cell;
    }
    public void Highlight(string? key)
    {
        if (key != null && !drawnKeys.Contains(key, StringComparer.Ordinal)) key = null;
        if (HighlightedFamily == key) return;
        HighlightedFamily = key;
        ToolTip = key == null ? "Hover a family or use arrow keys to highlight it across all profiles. Shares use the comparison table's one-decimal display."
            : string.Join("; ", drawing.ThreeProfileTable.Rows.Where(row => row[2] == key)
                .Select(row => row[1] + ": " + row[3] + " " + (row[5].Length > 0 ? row[5] + "%" : row[6])));
        InvalidateVisual();
    }
    protected override Size MeasureOverride(Size available)
    {
        double width = double.IsFinite(available.Width) ? available.Width : 960;
        return new(width, width * drawing.Scene.Height / drawing.Scene.Width);
    }
    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc); hits.Clear(); dc.DrawRectangle(PaperBrush, null, new Rect(RenderSize));
        scale = RenderSize.Width / drawing.Scene.Width; dc.PushTransform(new ScaleTransform(scale, scale));
        double Num(XElement e, string name, double fallback = 0) => double.TryParse(e.Attribute(name)?.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double value) ? value : fallback;
        Brush? Colour(string? value) => value is null or "none" ? null : new SolidColorBrush((Color)ColorConverter.ConvertFromString(value));
        foreach (var mark in marks)
        {
            string? key = mark.Attribute("data-family")?.Value;
            bool dim = HighlightedFamily != null && !string.IsNullOrEmpty(key) && key != HighlightedFamily;
            if (dim) dc.PushOpacity(.16);
            Brush? fill = Colour(mark.Attribute("fill")?.Value);
            Brush? stroke = Colour(mark.Attribute("stroke")?.Value);
            Pen? pen = stroke == null ? null : new(stroke, Num(mark, "stroke-width", .8));
            Geometry? geometry = null;
            switch (mark.Name.LocalName)
            {
                case "path": geometry = Geometry.Parse(mark.Attribute("d")!.Value); break;
                case "circle": geometry = new EllipseGeometry(new Point(Num(mark, "cx"), Num(mark, "cy")), Num(mark, "r"), Num(mark, "r")); break;
                case "line": dc.DrawLine(pen ?? new Pen(InkBrush, .6), new(Num(mark, "x1"), Num(mark, "y1")), new(Num(mark, "x2"), Num(mark, "y2"))); break;
                case "text":
                    string text = mark.Value;
                    if (HighlightedFamily != null && mark.Attribute("data-label")?.Value is "centre-runs" or "centre-overlap" or "centre-rho")
                    {
                        string kind = mark.Attribute("data-label")!.Value;
                        int profile = kind == "centre-runs" ? 0 : drawing.Comparisons.ToList().FindIndex(c => c.Reference.Id == mark.Attribute("data-profile")?.Value) + 1;
                        string? label = drawing.ThreeProfileTable.Rows.FirstOrDefault(row => row[2] == HighlightedFamily)?[3];
                        text = kind == "centre-rho"
                            ? HighlightedFamily.StartsWith("panel:", StringComparison.Ordinal) ? HighlightedFamily[6..]
                                : label is { Length: > 12 } ? label[..12] + "..." : label ?? ""
                            : HighlightedShareText(profile) is string displayed ? displayed + "%" : "excluded";
                    }
                    var formatted = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                        new Typeface(new FontFamily("Arial"), mark.Attribute("font-style")?.Value == "italic" ? FontStyles.Italic : FontStyles.Normal,
                            mark.Attribute("font-weight")?.Value is "500" or "bold" ? FontWeights.Medium : FontWeights.Normal, FontStretches.Normal),
                        Num(mark, "font-size", 8), fill ?? InkBrush, VisualTreeHelper.GetDpi(this).PixelsPerDip);
                    double x = Num(mark, "x"), y = Num(mark, "y") - formatted.Baseline;
                    string anchor = mark.Attribute("text-anchor")?.Value ?? "start";
                    if (anchor == "middle") x -= formatted.Width / 2; else if (anchor == "end") x -= formatted.Width;
                    dc.DrawText(formatted, new Point(x, y)); break;
            }
            if (geometry != null)
            {
                dc.DrawGeometry(fill, pen, geometry);
                if (!string.IsNullOrEmpty(key)) hits.Add((geometry, key));
            }
            if (dim) dc.Pop();
        }
        dc.Pop();
    }
}

public sealed class ReferenceComparisonPreviewWindow : Window
{
    public ReferenceComparisonPreviewWindow(IReadOnlyList<ReferenceComparisonDrawing> drawings,
        FamilyClusterFile? project = null, QuantManifest? manifest = null)
    {
        Title = "Published composition preview"; Width = 1080; Height = 850; MinWidth = 600; MinHeight = 500;
        SecondaryWindowView.Theme(this); WindowStartupLocation = WindowStartupLocation.CenterOwner;
        CommandBindings.Add(new CommandBinding(ApplicationCommands.Help, (_, _) => TextReportWindow.Show(Title, ReferenceComparisonHelp.Text, this, true)));
        InputBindings.Add(new KeyBinding(ApplicationCommands.Help, Key.F1, ModifierKeys.None));
        var stack = new StackPanel();
        foreach (var drawing in drawings)
        {
            stack.Children.Add(SecondaryWindowView.Text(string.Join(" / ", drawing.Comparisons.Select(c => c.Reference.Name))));
            foreach (var comparison in drawing.Comparisons)
                stack.Children.Add(SecondaryWindowView.Text(comparison.Reference.Citation + ". " + comparison.Reference.BasisNote, true));
            stack.Children.Add(new ReferencePublicationView(drawing));
            var actions = new WrapPanel { Margin = new Thickness(0, 8, 0, 20) };
            var sizes = new ComboBox { Width = 170, ItemsSource = new[] { "175 mm, double column", "85 mm, single column" }, SelectedIndex = 0,
                ToolTip = "Choose publication width: 175 mm (default) or 85 mm. Text remains at least 7 pt; this affects new figure files only." };
            var dpi = new TextBox { Width = 60, Text = "300", ToolTip = "PNG resolution in dots per inch, default 300; allowed range 72 to 1200. SVG and PDF remain vectors at the selected physical width." };
            actions.Children.Add(new Label { Content = "Width", Target = sizes, ToolTip = sizes.ToolTip }); actions.Children.Add(sizes);
            actions.Children.Add(new Label { Content = "PNG DPI", Target = dpi, ToolTip = dpi.ToolTip }); actions.Children.Add(dpi);
            var export = new Button { Content = "Export publication figure...", Margin = new Thickness(10, 0, 0, 0),
                ToolTip = "Write SVG with text retained, PNG at the chosen DPI and PDF from this same scene to a new basename. These files do not change the project and Undo does not remove them." };
            export.Click += async (_, _) =>
            {
                if (!int.TryParse(dpi.Text, out int resolution) || resolution < 72 || resolution > 1200) { ShellMessages.Report(this, "Choose 72 to 1200 PNG DPI.", Title); return; }
                var dialog = new SaveFileDialog { Filter = "Publication SVG (*.svg)|*.svg", DefaultExt = ".svg", AddExtension = true, FileName = "comparison.svg" };
                if (dialog.ShowDialog(this) != true) return;
                export.IsEnabled = false;
                try
                {
                    var colours = new FamilyColours { ByFamily = drawing.Inputs.Rows.Where(r => r[3].Length > 0)
                        .GroupBy(r => r[3], StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First()[6], StringComparer.Ordinal) };
                    var selected = ReferenceComparisonFigure.Build(drawing.Comparisons, colours,
                        sizes.SelectedIndex == 1 ? PublicationSize.SingleColumn : PublicationSize.DoubleColumn,
                        project, manifest, drawing.Variants);
                    string basename = Path.Combine(Path.GetDirectoryName(dialog.FileName)!, Path.GetFileNameWithoutExtension(dialog.FileName));
                    await Task.Run(() => ReferenceComparisonFigure.Write(selected, basename, resolution));
                }
                catch (Exception ex) { ShellMessages.Report(this, "The publication figure could not be written. " + ex.Message, Title); }
                finally { export.IsEnabled = true; }
            };
            actions.Children.Add(export); stack.Children.Add(actions);
        }
        Content = SecondaryWindowView.Frame(new ScrollViewer { Content = stack, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            ToolTip = "Inspect the comparison figures and their reference bases. Hover a family or use arrow keys on the chart to highlight the same family in every profile." });
    }
}
