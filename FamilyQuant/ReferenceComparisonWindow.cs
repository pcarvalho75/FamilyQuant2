using FamilyQuant.Report;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;

namespace FamilyQuant;

public sealed class ReferenceRowEditor
{
    public string Label { get; set; } = "";
    public string Percent { get; set; } = "";
    public string FamilyKey { get; set; } = "";
}

public sealed class ReferenceComparisonWindow : Window
{
    private readonly FamilyClusterFile source;
    private readonly QuantManifest manifest;
    private readonly Action<IReadOnlyList<ReferenceComposition>> apply;
    private readonly List<ReferenceComposition> draft;
    private readonly IReadOnlyList<ReferenceFamilyOption> families;
    private ReferenceComposition? current;
    private ReferenceMappingVariant? activeVariant;
    private bool loading;
    public ListBox ReferenceList { get; } = new() { DisplayMemberPath = "Name", MinHeight = 90, ToolTip = "Choose a stored reference to edit its draft; Save references applies changes to the project as one Undo step." };
    public TextBox NameEditor { get; } = Box("Reference name; required free text, initially empty. Editing changes only this draft until Save references.");
    public TextBox FigureTitleEditor { get; } = Box("Short one- or two-word publication figure title, up to 28 characters; leave empty to derive it from the reference name. Save references stores this choice and Undo restores it.");
    public TextBox FigureSubtitleEditor { get; } = Box("One-line method subtitle beneath the figure title, up to 38 characters; leave empty to derive it from the basis note. Save references stores this choice and Undo restores it.");
    public TextBox CitationEditor { get; } = Box("Citation as free text, initially empty; no imposed format. Save references stores it with the raw table and Undo restores the prior text.");
    public TextBox BasisEditor { get; } = Box("Describe the published measurement basis and any mapping rationale, initially empty. Free text is kept verbatim in the project and all reports.");
    public ComboBox BaseEditor { get; } = new() { DisplayMemberPath = "Value", SelectedValuePath = "Key", ToolTip = "Choose the native per-run headline share base; default PSM and de novo. Comparison profiles are rescaled over positive common families; Save references stores this choice and Undo restores it." };
    public ComboBox VariantEditor { get; } = new() { ToolTip = "Choose As mapped or a named mapping variant. Variants share the same raw rows and change only their family mappings; Save references stores them and Undo restores the prior variants." };
    public TextBox VariantNameEditor { get; } = Box("Name this mapping variant; required free text for an alternative, empty for As mapped. Save references stores it and Undo restores the previous name.");
    public TextBox VariantReasonEditor { get; } = Box("Explain why this variant uses different mappings; required free text. The reason is printed with its results and Undo restores the previous note after Save references.");
    public DataGrid Rows { get; } = new() { AutoGenerateColumns = false, CanUserAddRows = true, CanUserDeleteRows = true, MinHeight = 180,
        ToolTip = "Type label and numeric percent or traces, and choose a family. Several rows may map to one family and are summed; blank mapping excludes a row. Changes remain a draft until Save references." };
    public Button SaveButton { get; }

    private static TextBox Box(string tip) => new() { ToolTip = tip, MinHeight = 28, Margin = new Thickness(0, 0, 0, 6) };
    public ReferenceComparisonWindow(FamilyClusterFile project, QuantManifest stored, Action<IReadOnlyList<ReferenceComposition>> save)
    {
        source = project; manifest = stored; apply = save;
        draft = JsonSerializer.Deserialize<List<ReferenceComposition>>(JsonSerializer.Serialize(project.ReferenceCompositions ?? new()))!;
        families = ReferenceComparisonStudy.Options(project);
        Title = "Compare with a published composition"; Width = 1060; Height = 850; MinWidth = 720; MinHeight = 560;
        ShowInTaskbar = false; WindowStartupLocation = WindowStartupLocation.CenterOwner; SecondaryWindowView.Theme(this);
        var layout = new DockPanel();
        var explanation = SecondaryWindowView.Text("Enter published percentages, map their rows, and compare common families.", true);
        DockPanel.SetDock(explanation, Dock.Top); layout.Children.Add(explanation);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        actions.Children.Add(SecondaryWindowView.Help(Title, ReferenceComparisonHelp.Text, this));
        Button Action(string label, string tip, Action action)
        {
            var button = new Button { Content = label, ToolTip = tip, Margin = new Thickness(6, 4, 0, 4) };
            button.Click += (_, _) => Run(action); return button;
        }
        actions.Children.Add(Action("Preview", "Draw the draft comparisons with linked family highlights. This changes no project data or file; invalid rows must be corrected first.", Preview));
        var cancel = new Button { Content = "Cancel", IsCancel = true, ToolTip = "Discard this entire editor draft without changing the project.", Margin = new Thickness(6, 4, 0, 4) };
        cancel.Click += (_, _) => Close(); actions.Children.Add(cancel);
        SaveButton = Action("Save references", "Apply all reference tables, mappings, notes and variants to the project as one Undo step. File > Save keeps them on disk; empty drafts or invalid rows must be corrected first.", Save);
        SaveButton.IsDefault = true; SaveButton.SetResourceReference(StyleProperty, "PrimaryButton"); actions.Children.Add(SaveButton);
        DockPanel.SetDock(actions, Dock.Bottom); layout.Children.Add(actions);
        var content = new Grid(); content.ColumnDefinitions.Add(new() { Width = new GridLength(225) }); content.ColumnDefinitions.Add(new());
        var listPanel = new DockPanel { Margin = new Thickness(0, 0, 14, 0) };
        var listActions = new WrapPanel(); DockPanel.SetDock(listActions, Dock.Bottom);
        listActions.Children.Add(Action("Add", "Add a new raw reference table to this draft. Save references stores it in the project and Undo removes the addition.", () =>
        {
            Capture(); var added = new ReferenceComposition { Name = "New reference" }; draft.Add(added); RefreshList(); ReferenceList.SelectedItem = added;
        }));
        listActions.Children.Add(Action("Edit", "Load the selected stored reference into the draft fields. No project change occurs until Save references.", () => { Capture(); Load(ReferenceList.SelectedItem as ReferenceComposition); }));
        listActions.Children.Add(Action("Remove", "Remove the selected reference and all its variants from this draft. Save references applies it; Undo restores the removed reference.", () =>
        {
            if (ReferenceList.SelectedItem is not ReferenceComposition selected) return;
            current = null; draft.Remove(selected); RefreshList(); ReferenceList.SelectedItem = draft.FirstOrDefault(); if (draft.Count == 0) Load(null);
        }));
        listPanel.Children.Add(listActions); listPanel.Children.Add(ReferenceList); content.Children.Add(listPanel);
        var fields = new StackPanel(); Grid.SetColumn(fields, 1);
        void Field(string label, Control control) { fields.Children.Add(new Label { Content = label, Target = control, ToolTip = control.ToolTip }); fields.Children.Add(control); }
        Field("Name", NameEditor); Field("Figure title", FigureTitleEditor); Field("Figure method subtitle", FigureSubtitleEditor);
        Field("Citation", CitationEditor); Field("Published basis and note", BasisEditor);
        Field("Normalize to", BaseEditor); BaseEditor.ItemsSource = ReferenceComparisonStudy.Bases;
        var variantActions = new WrapPanel();
        variantActions.Children.Add(Action("Add mapping variant", "Create an alternative mapping of the same raw table; enter a name and reason. Only mappings vary; Save references stores the variant and Undo removes it.", () =>
        {
            Capture(); if (current == null) return;
            var variant = new ReferenceMappingVariant { Name = "Variant " + (current.Variants.Count + 1) };
            if (activeVariant != null) variant.Mappings = new(activeVariant.Mappings, StringComparer.Ordinal);
            current.Variants.Add(variant); LoadVariants(current.Variants.Count);
        }));
        variantActions.Children.Add(Action("Remove variant", "Remove the current alternative mapping from this draft. As mapped cannot be removed separately; Undo restores this removal after Save references.", () =>
        { if (current != null && activeVariant != null) { current.Variants.Remove(activeVariant); LoadVariants(0); } }));
        Field("Mapping variant", VariantEditor); fields.Children.Add(variantActions); Field("Variant name", VariantNameEditor); Field("Variant reason", VariantReasonEditor);
        var paste = Action("Paste rows", "Replace draft rows with tab-separated or CSV label, percent and optional family columns from the clipboard. A header is optional. Raw rows can be pasted only under As mapped; Save references applies them and Undo restores the prior table.", Paste);
        fields.Children.Add(paste);
        Rows.Columns.Add(new DataGridTextColumn { Header = "Reference label", Binding = new Binding("Label") { UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged }, Width = new DataGridLength(1, DataGridLengthUnitType.Star),
            HeaderStyle = SecondaryWindowView.HeaderTip("Unique published category label; required free text. Keep the raw label even when folding several rows into one family.") });
        Rows.Columns.Add(new DataGridTextColumn { Header = "Percent or traces", Binding = new Binding("Percent") { UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged }, Width = 120,
            HeaderStyle = SecondaryWindowView.HeaderTip("Raw published percent, at least zero, or traces for presence without a numeric value. Input totals need not equal 100 and are never corrected silently.") });
        var missing = draft.SelectMany(r => r.Rows.Select(row => row.FamilyKey).Concat(r.Variants.SelectMany(v => v.Mappings.Values)))
            .OfType<string>().Where(key => !families.Any(f => f.Key == key)).Distinct(StringComparer.Ordinal)
            .Select(key => new ReferenceFamilyOption(key, "Missing family: " + key, Array.Empty<string>()));
        var mappingChoices = new[] { new ReferenceFamilyOption("", "Unmapped", Array.Empty<string>()) }.Concat(families).Concat(missing).ToArray();
        Rows.Columns.Add(new DataGridComboBoxColumn { Header = "Project family", ItemsSource = mappingChoices, DisplayMemberPath = "Label", SelectedValuePath = "Key",
            SelectedValueBinding = new Binding("FamilyKey") { UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged }, Width = new DataGridLength(1, DataGridLengthUnitType.Star),
            HeaderStyle = SecondaryWindowView.HeaderTip("Map this row to a panel family, or a database family when no panel is stored. Several rows sum into the selected family; Unmapped explicitly excludes this row.") });
        foreach (var column in Rows.Columns)
        {
            var style = new Style(typeof(DataGridCell)); style.Setters.Add(new Setter(ToolTipProperty, "Edit this draft cell. Raw label and percent stay fixed for mapping variants; use As mapped to edit raw rows.")); column.CellStyle = style;
        }
        Rows.AddHandler(DataObject.PastingEvent, new DataObjectPastingEventHandler((_, e) =>
        {
            if (e.DataObject.GetData(DataFormats.UnicodeText) is string text && (text.Contains('\t') || text.Contains('\n') || text.Contains(',')))
            { e.CancelCommand(); Run(() => PasteText(text)); }
        }));
        fields.Children.Add(Rows);
        content.Children.Add(new ScrollViewer { Content = fields, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }.AtColumn(1));
        layout.Children.Add(content); Content = SecondaryWindowView.Frame(layout);
        ReferenceList.SelectionChanged += (_, _) =>
        {
            if (loading) return;
            try { Capture(); Load(ReferenceList.SelectedItem as ReferenceComposition); }
            catch (InvalidDataException ex) { loading = true; ReferenceList.SelectedItem = current; loading = false; ShellMessages.Report(this, ex.Message, Title); }
        };
        VariantEditor.SelectionChanged += (_, _) =>
        {
            if (loading) return;
            try { int index = VariantEditor.SelectedIndex; Capture(); LoadVariant(index); }
            catch (InvalidDataException ex)
            { loading = true; VariantEditor.SelectedIndex = activeVariant == null ? 0 : current!.Variants.IndexOf(activeVariant) + 1; loading = false; ShellMessages.Report(this, ex.Message, Title); }
        };
        CommandBindings.Add(new CommandBinding(ApplicationCommands.Help, (_, _) => TextReportWindow.Show(Title, ReferenceComparisonHelp.Text, this, true)));
        InputBindings.Add(new KeyBinding(ApplicationCommands.Help, Key.F1, ModifierKeys.None));
        RefreshList(); if (draft.Count > 0) ReferenceList.SelectedIndex = 0; else Load(null);
    }

    private void Run(Action action) { try { action(); } catch (Exception ex) when (ex is InvalidDataException or InvalidOperationException or FormatException or ArgumentException) { ShellMessages.Report(this, ex.Message, Title); } }
    private void RefreshList() { loading = true; ReferenceList.ItemsSource = null; ReferenceList.ItemsSource = draft; loading = false; }
    private void Load(ReferenceComposition? reference)
    {
        loading = true; current = reference; activeVariant = null;
        NameEditor.Text = reference?.Name ?? ""; FigureTitleEditor.Text = reference?.FigureTitle ?? "";
        FigureSubtitleEditor.Text = reference?.FigureSubtitle ?? ""; CitationEditor.Text = reference?.Citation ?? ""; BasisEditor.Text = reference?.BasisNote ?? "";
        BaseEditor.SelectedValue = reference?.NormalizeTo ?? "IdentifiedAndDeNovo"; loading = false; LoadVariants(0);
    }
    private void LoadVariants(int index)
    {
        loading = true; VariantEditor.ItemsSource = new[] { "As mapped" }.Concat(current?.Variants.Select(v => v.Name) ?? Array.Empty<string>()).ToArray();
        VariantEditor.SelectedIndex = index; loading = false; LoadVariant(index);
    }
    private void LoadVariant(int index)
    {
        activeVariant = index > 0 && current != null ? current.Variants[index - 1] : null;
        VariantNameEditor.Text = activeVariant?.Name ?? ""; VariantReasonEditor.Text = activeVariant?.Reason ?? "";
        VariantNameEditor.IsEnabled = VariantReasonEditor.IsEnabled = activeVariant != null;
        Rows.Columns[0].IsReadOnly = Rows.Columns[1].IsReadOnly = activeVariant != null;
        Rows.CanUserAddRows = Rows.CanUserDeleteRows = activeVariant == null;
        Rows.ItemsSource = new ObservableCollection<ReferenceRowEditor>((current?.Rows ?? new()).Select(r => new ReferenceRowEditor { Label = r.Label,
            Percent = r.Percent?.ToString("R", CultureInfo.InvariantCulture) ?? "traces",
            FamilyKey = (activeVariant != null && activeVariant.Mappings.TryGetValue(r.Label, out string? key) ? key : r.FamilyKey) ?? "" }));
    }
    public void Capture()
    {
        if (current == null) return;
        Rows.CommitEdit(DataGridEditingUnit.Cell, true); Rows.CommitEdit(DataGridEditingUnit.Row, true);
        current.Name = NameEditor.Text.Trim(); current.FigureTitle = FigureTitleEditor.Text.Trim();
        current.FigureSubtitle = FigureSubtitleEditor.Text.Trim(); current.Citation = CitationEditor.Text; current.BasisNote = BasisEditor.Text;
        current.NormalizeTo = BaseEditor.SelectedValue as string ?? "IdentifiedAndDeNovo";
        var edits = ((IEnumerable<ReferenceRowEditor>)Rows.ItemsSource).Where(r => r.Label.Length > 0 || r.Percent.Length > 0 || r.FamilyKey.Length > 0).ToArray();
        if (activeVariant == null)
            current.Rows = edits.Select(r => new ReferenceCompositionRow { Label = r.Label.Trim(), Percent = r.Percent.Trim().Equals("traces", StringComparison.OrdinalIgnoreCase) ? null
                : double.TryParse(r.Percent, NumberStyles.Float, CultureInfo.InvariantCulture, out double v) ? v : throw new InvalidDataException("Type a decimal percent or traces."),
                FamilyKey = string.IsNullOrWhiteSpace(r.FamilyKey) ? null : r.FamilyKey }).ToList();
        else
        {
            activeVariant.Name = VariantNameEditor.Text.Trim(); activeVariant.Reason = VariantReasonEditor.Text;
            activeVariant.Mappings = edits.ToDictionary(r => r.Label, r => string.IsNullOrWhiteSpace(r.FamilyKey) ? null : r.FamilyKey, StringComparer.Ordinal);
        }
    }
    public void PasteText(string text)
    {
        if (current == null) throw new InvalidOperationException("Add a reference before pasting rows.");
        if (activeVariant != null) throw new InvalidOperationException("Select As mapped to replace the raw rows.");
        string sep = text.Contains('\t') ? "\t" : ",";
        string start = text.TrimStart();
        if (!start.StartsWith("label" + sep, StringComparison.OrdinalIgnoreCase) && !start.StartsWith("category" + sep, StringComparison.OrdinalIgnoreCase))
            text = "label" + sep + "percent" + sep + "family\n" + text;
        var parsed = ReferenceCompositionText.Read("#name" + sep + "Draft\n" + text, families, validate: false);
        current.Rows = parsed.Rows; LoadVariant(0);
    }
    private void Paste() => PasteText(Clipboard.GetText());
    public void Save()
    {
        Capture(); foreach (var reference in draft) _ = ReferenceComparisonStudy.Expand(reference);
        apply(draft); Close();
    }
    private void Preview()
    {
        Capture(); var temporary = source.DeepCopy(); temporary.ReferenceCompositions = draft;
        var comparisons = ReportReferenceComparison.Build(temporary, manifest);
        if (comparisons.Count == 0) throw new InvalidOperationException("Add a reference first.");
        var colours = temporary.FamilyColours ?? new FamilyColours(); colours.Ensure(FamilyColours.Headline(temporary, manifest));
        new ReferenceComparisonPreviewWindow(ReferenceComparisonFigure.All(comparisons, colours, temporary, manifest), temporary, manifest) { Owner = this }.ShowDialog();
    }
}

internal static class ReferenceGridPlacement
{
    internal static T AtColumn<T>(this T control, int column) where T : UIElement { Grid.SetColumn(control, column); return control; }
}
