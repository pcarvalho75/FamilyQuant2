using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using FamilyQuant.DeNovo;
using FamilyQuant.Evidence;

namespace FamilyQuant.Report;

public sealed record StudySummaryRow(string Statistic, string Basis, string Scope, string Value, string Unit,
    string SourceStudy, string Definition);

/// <summary>Arithmetic over stored completed studies only; never searches, fits or attributes peptides.</summary>
public static partial class StudySummary
{
    public const int DefaultTopN = 5;
    public static IReadOnlyList<StudySummaryRow> Build(FamilyClusterFile project, IReadOnlyList<QuantRow> quant,
        QuantManifest manifest, int topN = DefaultTopN)
    {
        ArgumentNullException.ThrowIfNull(project); ArgumentNullException.ThrowIfNull(quant); ArgumentNullException.ThrowIfNull(manifest);
        if (topN <= 0) throw new ArgumentOutOfRangeException(nameof(topN));
        return new Builder(project, quant, manifest, topN).Build();
    }

    private sealed partial class Builder(FamilyClusterFile project, IReadOnlyList<QuantRow> quant, QuantManifest manifest, int topN)
    {
        private readonly List<StudySummaryRow> rows = new();
        private string? peptideProblem;
        private const string All = "all";
        private static string N(double value) => value.ToString("R", CultureInfo.InvariantCulture);
        private void Text(string key, string basis, string scope, string? value, string unit, string source, string definition, string? unavailable = null)
            => rows.Add(new(key, basis, scope, unavailable == null ? value ?? "NA" : "NA", unit, source,
                definition + (unavailable == null ? "" : " Unavailable: " + unavailable)));
        private void Number(string key, string basis, string scope, double? value, string unit, string source, string definition, string? unavailable = null)
            => Text(key, basis, scope, value.HasValue && double.IsFinite(value.Value) ? N(value.Value) : null, unit, source, definition,
                unavailable ?? (value.HasValue && double.IsFinite(value.Value) ? null : "the stored value or denominator is unavailable or non-finite."));
        private string? Problem(IFamilyMembershipStudy? study)
        {
            if (study == null) return "the study was not stored.";
            return FamilyStudyMembership.Problem(project, new QuantManifest { FamilyMapping = manifest.FamilyMapping,
                FamilyRunShares = study as FamilyRunSharesResult, PeptideSharing = study as PeptideSharingResult,
                EffectivePanelFamilies = study as EffectivePanelFamilyResult });
        }
        internal IReadOnlyList<StudySummaryRow> Build()
        {
            var targets = project.MyExtendedFastaItems.Where(p => p != null && p.HasUserId
                && !SequenceLabels.IsDecoy(p.SequenceIdentifier) && !SequenceLabels.IsContaminant(p.SequenceIdentifier)).ToList();
            var ids = targets.Select(p => p.UserID).ToHashSet();
            var labels = FamilyNaming.Names(targets);
            Number("clustered_family_total", "Source UserID families", All, ids.Count, "families", "Curation.UserID",
                "Distinct recorded UserIDs among non-decoy, non-contaminant target entries; not a protein or gene count.",
                targets.Count == 0 ? "no clustered target assignments are stored." : null);
            AutomaticClusters();
            var panel = project.EvidenceSource?.ReferencePanel;
            var reviewed = panel?.Entries.Where(e => e.Evidence.Reviewed == true).ToArray();
            Number("reviewed_panel_proteins", "Stored reference panel", All, reviewed?.Select(e => e.Accession).Distinct(StringComparer.OrdinalIgnoreCase).Count(),
                "proteins", "EvidenceSource.ReferencePanel", "Distinct accessions explicitly marked reviewed (Swiss-Prot); unreviewed and unknown flags are not counted.",
                panel == null ? "no reference panel is stored." : panel.Entries.Any(e => e.Evidence.Reviewed == null) ? "an entry has unknown reviewed status."
                    : reviewed!.Any(e => string.IsNullOrWhiteSpace(e.Accession)) ? "a reviewed entry has no accession." : null);
            Representatives();
            var shares = manifest.FamilyRunShares;
            Families(shares, labels, ids, "Source UserID families", "FamilyRunShares", Problem(shares), ReportFamilyNames.SourceLabels(project, labels));
            Outside(shares, ids, "Source UserID families", "FamilyRunShares", Problem(shares));
            if (manifest.EffectivePanelFamilies is { } effective)
            {
                var slots = effective.Families.Where(s => s.Kind is EffectivePanelFamilyKind.PanelFamily or EffectivePanelFamilyKind.OutsidePanel).ToArray();
                var eligible = slots.Where(s => s.SourceUserIds.Any(ids.Contains)).Select(s => s.StudyFamilyId).ToHashSet();
                var names = slots.ToDictionary(s => s.StudyFamilyId, s => s.DisplayName);
                Families(effective.RunShares, names, eligible, "Effective panel families", "EffectivePanelFamilies.RunShares", Problem(effective), SlotReportNames(slots));
                Outside(effective.RunShares, eligible, "Effective panel families", "EffectivePanelFamilies.RunShares", Problem(effective),
                    slots.Where(s => s.Kind == EffectivePanelFamilyKind.OutsidePanel).Select(s => s.StudyFamilyId).ToHashSet());
            }
            else if (peptideProblem == null && manifest.PeptideSharing?.UsesPanelFamilies == true && project.FamilyPanel != null)
            {
                var map = PanelAssignmentEvidenceStore.GetCurrentFamilyMap(project);
                if (map.IsCurrent)
                {
                    var slots = EffectivePanelFamilyStudy.Slots(project, map).Where(s => s.Kind is EffectivePanelFamilyKind.PanelFamily or EffectivePanelFamilyKind.OutsidePanel).ToArray();
                    Families(null, slots.ToDictionary(s => s.StudyFamilyId, s => s.DisplayName),
                        slots.Where(s => s.SourceUserIds.Any(ids.Contains)).Select(s => s.StudyFamilyId).ToHashSet(), "Effective panel families",
                        "PeptideSharing.Representatives", "no effective-panel run-shares study is stored; ownership supplies counts only.", SlotReportNames(slots));
                }
            }
            ListFamiliesReached(ids);
            Tic(shares, Problem(shares)); Sensitivity(); World();
            return rows;
        }
        private void Representatives()
        {
            var study = manifest.PeptideSharing; string? problem = Problem(study);
            if (problem == null)
                try { PeptideSharingStudy.RequireCurrent(study!, quant, project); }
                catch (InvalidDataException error) { problem = error.Message; }
            if (problem == null && study!.Representatives.Any(r => !double.IsFinite(r.Envelope) || r.Envelope < 0))
                problem = "a stored representative has invalid signal.";
            peptideProblem = problem;
            foreach (var side in new[] { (NativeQuantFractions.SideIdentified, "identified_representatives"), (NativeQuantFractions.SideDeNovo, "de_novo_representatives") })
                Number(side.Item2, "Stored measured representatives", All, study?.Representatives.Count(r => r.Side == side.Item1), "representatives", "PeptideSharing.Representatives",
                    "Count of stored per-run, side, peptidoform and charge representatives, including shared and unattributed signal; not distinct sequences or spectra.", problem);
        }
    }

    public static string BuildCsv(IEnumerable<StudySummaryRow> rows)
    {
        var text = new StringBuilder("statistic,basis,scope,value,unit,source_study,definition\n");
        foreach (var row in rows) text.AppendJoin(',', new[] { row.Statistic, row.Basis, row.Scope, row.Value, row.Unit,
            row.SourceStudy, row.Definition }.Select(CsvFormatting.AlwaysQuoted)).Append('\n');
        return text.ToString();
    }
}
