using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Windows;

namespace FamilyQuant;

public partial class MainWindow
{
    public static Action<ReferenceComparisonWindow>? ReferenceComparisonPresenterOverride { get; set; }
    public ReferenceComparisonWindow? CreateReferenceComparisonEditor()
    {
        if (cgc == null || loadedManifest?.FamilyRunShares == null || Operations.IsBusy || saveInProgress) return null;
        var project = cgc; var manifest = loadedManifest;
        return new ReferenceComparisonWindow(project.fcf, manifest, references =>
        {
            if (!ReferenceEquals(cgc, project) || !ReferenceEquals(loadedManifest, manifest) || Operations.IsBusy || saveInProgress)
                throw new InvalidOperationException("The open project changed. Open the reference editor again.");
            bool changed = project.ViewModel.ApplyReferenceCompositions(references);
            changed |= FamilyColours.AssignFromHeadline(project.fcf, manifest);
            if (changed)
            {
                DocumentState.MarkModified();
                StatusModel.ShowMessage("References updated. Undo restores the previous references; Save keeps them in the project.");
            }
        });
    }

    public void OpenReferenceComparisonEditor()
    {
        var editor = CreateReferenceComparisonEditor();
        if (editor == null)
        {
            ShellMessages.Report(this, "Open a results project with current per-run family shares and finish the current operation first.", "Published composition"); return;
        }
        if (ReferenceComparisonPresenterOverride != null) { ReferenceComparisonPresenterOverride(editor); return; }
        if (!ShellDialogs.IsDisplayed(this)) return;
        editor.Owner = this; editor.ShowDialog();
    }
}

public sealed partial class CurationViewModel
{
    public bool ApplyReferenceCompositions(IReadOnlyList<ReferenceComposition> references)
    {
        foreach (var reference in references) _ = ReferenceComparisonStudy.Expand(reference);
        if (references.Select(r => r.Id).Distinct(StringComparer.Ordinal).Count() != references.Count)
            throw new InvalidOperationException("Reference IDs must be unique.");
        var copy = JsonSerializer.Deserialize<List<ReferenceComposition>>(JsonSerializer.Serialize(references))!;
        if (JsonSerializer.Serialize(Document.ReferenceCompositions ?? new()) == JsonSerializer.Serialize(copy)) return false;
        UndoStack.Add(GroupingSnapshot.CaptureReferences(Document));
        if (UndoStack.Count > 50) UndoStack.RemoveAt(0);
        Document.ReferenceCompositions = copy;
        NotifyDocumentChanged(); return true;
    }
}
