using FamilyQuant.DeNovo;
using FamilyQuant.Operations;
using FamilyQuant.Report.Captions;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace FamilyQuant.Report;

public sealed record ReportProjectExport(ReportDocument Document, IReadOnlyDictionary<string, ReportCsvContent> CsvExports,
    IReadOnlyList<ReportPlacedFigure> Figures) : IDisposable
{
    public ReportProjectExport(ReportDocument document, IReadOnlyDictionary<string, string> exports, IReadOnlyList<ReportPlacedFigure> figures)
        : this(document, exports.ToDictionary(pair => pair.Key, pair => ReportCsvContent.From(pair.Value), StringComparer.Ordinal), figures) { }
    public IReadOnlyList<PublicationGeometryResult> PublicationGeometry { get; init; } = Array.Empty<PublicationGeometryResult>();
    public IReadOnlyList<ReportSupplementSheet> SupplementSheets { get; init; } = Array.Empty<ReportSupplementSheet>();
    public ReportSelection? Selection { get; init; }
    public HtmlReportContext HtmlContext { get; init; } = new();

    public void Dispose()
    {
        var resources = new HashSet<IDisposable>(ReferenceEqualityComparer.Instance);
        foreach (var csv in CsvExports.Values) resources.Add(csv);
        foreach (var table in Document.Sections.SelectMany(s => s.Blocks).OfType<ReportTable>().Concat(SupplementSheets.Select(s => s.Table)))
        {
            if (table.Rows is IDisposable rows) resources.Add(rows);
            if (table.SupplementSource is { } source) resources.Add(source.Csv);
            foreach (var column in table.ListColumns) if (column.Items is IDisposable items) resources.Add(items);
        }
        foreach (var resource in resources) resource.Dispose();
    }
}

/// <summary>Program-owned saved-project route shared by the shell and reproducibility command.</summary>
public static class ReportProjectExporter
{
    public static ReportProjectExport Build(IReadOnlyList<QuantRow> rows, QuantManifest manifest,
        FamilyClusterFile curation, string pngFolder, ReportDetails? details = null,
        ReportInputProvenance? provenance = null, FamilyEnvelopeQuantResult? familyResults = null, AnalyticsData? analyticsData = null,
        OperationContext? operation = null, string? homologyCacheDirectory = null)
    {
        if (rows.Count == 0) throw new InvalidOperationException("No full XIC results are stored. Compute and save results before exporting a report.");
        FamilyStudyMembership.RequireCurrent(curation, manifest);
        if (manifest.PeptideSharing is { } sharing) PeptideSharingStudy.RequireCurrent(sharing, rows, curation);
        var sourceStudies = manifest;
        void Data(int item, string title) => operation?.Report("report-data", "Data step " + item.ToString(CultureInfo.InvariantCulture)
            + " of 8: " + title, item, 8);
        operation?.Report("report-data", "Preparing stored report data", 0, 8);
        Data(1, "Analyzing stored quantitation");
        manifest = FamilyUnobservedStudies.View(curation, manifest);
        // Refuse an unavailable collapsed unit before any optional expensive source-family search.
        if (curation.FamilyPanel != null && manifest.EffectivePanelFamilies == null && EffectivePanelFamilyStudy.HasMultipleUserIds(curation))
            _ = ReportCompositionBasis.Select(curation, manifest);
        var data = analyticsData ?? AnalyticsBuilder.Build(rows, manifest.PerRunTic);
        if (analyticsData == null && manifest.DerivedFractions.Count > 0) NativeQuantFractions.ApplyDetectedToFractions(data.Fractions, data.Grouped, manifest.DerivedFractions);
        var options = Homology.HomologyDefaults.ForStoredMapping(manifest.FamilyMapping);
        Data(2, "Attributing current families");
        var families = familyResults;
        if (families == null && curation.MyExtendedFastaItems.Count > 0)
        {
            operation?.Report("report-primary-start", "Data step 2: primary homology lookup and search", 2, 8);
            var hits = CurationHomologyCache.GetOrSearch(rows, curation, homologyCacheDirectory, options,
                progress: hit => operation?.Report("report-primary-cache", hit
                    ? "Data step 2: primary homology cache hit" : "Data step 2: primary homology cache miss", 2, 8),
                cancellationToken: operation?.CancellationToken ?? default);
            operation?.Report("report-primary-end", "Data step 2: primary homology lookup and search complete", 2, 8);
            string? censusCacheDirectory = homologyCacheDirectory == null ? null : Path.Combine(homologyCacheDirectory, "source-census");
            families = FamilyEnvelopeQuant.BuildFromAttribution(rows, FamilyEnvelopeQuant.AttributeHits(hits, curation), operation, censusCacheDirectory);
        }
        Data(3, "Preparing current result tables");
        var grouping = manifest.FamilyRunShares == null ? null : FamilyReportThreshold.Build(manifest.FamilyRunShares, curation);
        var labels = ReportFamilyNames.SourceLabels(curation, families?.Families.ToDictionary(f => f.FamilyUserId, f => f.Description));
        var contaminantFamilies = FamilyContaminants.OnlyIds(curation);
        var result = ReportCurrentResults.Build(data, manifest, families, manifest.FamilyRunShares?.Policy ?? SharedPeptidePolicy.FamilyUnique, grouping, labels, contaminantFamilies);
        if (manifest.FamilySensitivity is { } sensitivity && (sensitivity.CurationFingerprint != FamilySensitivityStudy.CurationFingerprint(curation)
            || sensitivity.Variants.Count == 0 || sensitivity.Variants[0].SourceSha256 != FamilySensitivityStudy.CurrentFingerprint(rows, manifest, curation)))
            throw new InvalidDataException("Stored sensitivity results do not match this project's current quantitation and grouping. Recompute the sensitivity study before reporting it.");
        Data(4, "Applying stored studies");
        result = ReportStoredResults.Apply(result, manifest, labels, grouping, curation);
        var compositionBasis = ReportCompositionBasis.Select(curation, manifest, labels);
        result = compositionBasis.Apply(result);
        var referenceComparisons = ReportReferenceComparison.Build(curation, manifest);
        result = ReportReferenceComparison.Apply(result, referenceComparisons);
        var referenceColours = curation.FamilyColours ?? new FamilyColours();
        IReadOnlyList<ReferenceComparisonDrawing> referenceDrawings = Array.Empty<ReferenceComparisonDrawing>();
        if (referenceComparisons.Count > 0)
        {
            referenceColours.Ensure(FamilyColours.Headline(curation, manifest));
            referenceDrawings = ReferenceComparisonFigure.All(referenceComparisons, referenceColours, curation, manifest);
            var referenceSections = result.Sections.Select(s => s.Id == ReportSectionIds.Results
                ? s with { Blocks = s.Blocks.Concat(referenceDrawings.Select(d => (ReportBlock)d.ThreeProfileTable))
                    .Concat(referenceDrawings.Select(d => (ReportBlock)d.Inputs)).ToArray() } : s).ToArray();
            var referenceExports = new Dictionary<string, ReportCsvContent>(result.CsvExports, StringComparer.Ordinal);
            for (int i = 0; i < referenceDrawings.Count; i++)
                referenceExports.Add("three_profile_comparison_" + (i + 1).ToString(CultureInfo.InvariantCulture) + ".csv",
                    ReportReferenceComparison.Csv(referenceDrawings[i].ThreeProfileTable));
            result = new(referenceSections, referenceExports);
        }
        if (compositionBasis.UsesPanel && ReportFindings.InputFromProject(curation, compositionBasis.Studies,
            compositionBasis.Grouping, compositionBasis.Labels) is { } panelFindings)
        {
            panelFindings = panelFindings with
            {
                PanelKeyByUserId = compositionBasis.Map!.UserFamilies.ToDictionary(pair => pair.Key,
                    pair => pair.Value.HasConflict ? null : pair.Value.PanelFamilyKey),
                MembersByPanelKey = panelFindings.MembersByPanelKey
                    .GroupBy(pair => Panels.FamilyPanelValidation.ResolveFamilyKey(curation.FamilyPanel!, pair.Key), StringComparer.Ordinal)
                    .Where(group => group.Key != null).ToDictionary(group => group.Key!, group => group.Sum(pair => pair.Value), StringComparer.Ordinal),
            };
            var findings = ReportFindings.Build(panelFindings);
            var selectedExports = new Dictionary<string, ReportCsvContent>(result.CsvExports, StringComparer.Ordinal)
            {
                ["panel_family_report_findings.csv"] = findings.Csv,
            };
            result = new(result.Sections.Where(section => section.Id != ReportSectionIds.Findings).Append(findings.Section).ToArray(), selectedExports);
        }
        Data(5, "Preparing report sections");
        var replacements = result.Sections.ToDictionary(s => s.Id, StringComparer.Ordinal);
        bool hasConflicts = replacements.ContainsKey(ReportSectionIds.AssignmentConflicts);
        int panelCount = curation.FamilyPanel?.Families.Count ?? 0;
        var document = ReportDocumentBuilder.Build(curation, manifest, details, provenance, operation,
            panelCount + (hasConflicts ? 1 : 0)) with { ApplicationVersion = AppVersionInfo.Current() };
        int sectionTotal = document.Sections.Count + panelCount + (hasConflicts ? 1 : 0);
        var panelSections = ReportPanelSections.BuildFromResults(curation, manifest, compositionBasis.SourceMembership() ?? grouping,
            operation, document.Sections.Count, sectionTotal);
        if (hasConflicts)
            operation?.Report("report-prepare-section", "Section " + sectionTotal.ToString(CultureInfo.InvariantCulture) + " of "
                + sectionTotal.ToString(CultureInfo.InvariantCulture) + ": " + replacements[ReportSectionIds.AssignmentConflicts].Title, sectionTotal, sectionTotal);
        Data(6, "Planning report figures");
        var plan = ReportFigureRenderer.Plan(data, manifest, curation, families, grouping);
        if (compositionBasis.UsesPanel) plan = ReportFigureRenderer.SourceUnitSupplement(plan);
        Data(7, "Rendering report figures");
        // Check every reference before the first study figure or figure-details CSV is written.
        // The publication writer retains its own gate; successful output is unchanged.
        var referenceGeometry = new List<PublicationGeometryResult>();
        foreach (var drawing in referenceDrawings)
        {
            operation?.ThrowIfCancellationRequested();
            referenceGeometry.Add(PublicationFigureGeometry.Check(drawing.Scene));
            referenceGeometry.Add(PublicationFigureGeometry.Check(ReferenceComparisonFigure.Build(
                drawing.Comparisons, referenceColours, PublicationSize.SingleColumn, curation, manifest, drawing.Variants).Scene));
        }
        if (referenceGeometry.Any(result => !result.IsValid)) throw new PublicationGeometryException(referenceGeometry);
        var studies = ReportStudyFigures.BuildForBasis(manifest, curation, pngFolder, compositionBasis, topProteinsPerPanelFamily: 1,
            reportGrouping: grouping, operation: operation, otherFigureCount: plan.Charts.Count);
        var publicationGeometry = new List<PublicationGeometryResult>();
        var referenceFigures = new List<ReportPlacedFigure>();
        for (int index = 0; index < referenceDrawings.Count; index++)
        {
            var drawing = referenceDrawings[index];
            operation?.ThrowIfCancellationRequested();
            try
            {
                string stem = referenceDrawings.Count == 1
                    ? "reference_comparison"
                    : "reference_comparison_" + (index + 1).ToString(CultureInfo.InvariantCulture);
                var files = ReferenceComparisonFigure.Write(drawing, Path.Combine(pngFolder, stem + "_175mm"));
                publicationGeometry.Add(files.Geometry);
                var narrowDrawing = ReferenceComparisonFigure.Build(drawing.Comparisons, referenceColours,
                    PublicationSize.SingleColumn, curation, manifest, drawing.Variants);
                var narrowFiles = ReferenceComparisonFigure.Write(narrowDrawing, Path.Combine(pngFolder, stem + "_85mm"));
                publicationGeometry.Add(narrowFiles.Geometry);
                referenceFigures.Add(new(ReportSectionIds.Results, new ReportFigure("figure:" + drawing.Id, "Published composition comparison",
                    File.ReadAllBytes(files.Png), drawing.Inputs.Caption, files.PixelWidth, files.PixelHeight)));
            }
            catch (PublicationGeometryException error) { publicationGeometry.AddRange(error.Results); }
        }
        if (publicationGeometry.Any(result => !result.IsValid)) throw new PublicationGeometryException(publicationGeometry);
        var figures = ReportFigureRenderer.Render(plan, pngFolder, operation: operation, figureOffset: studies.Figures.Count,
            figureTotal: plan.Charts.Count + studies.Figures.Count).Concat(studies.Figures).Concat(referenceFigures).ToArray();
        var unavailable = plan.Unavailable.Concat(studies.Unavailable).ToArray();
        Data(8, "Assembling captions and supplement");
        document = document with
        {
            Sections = document.Sections.Select(original =>
            {
                var section = replacements.GetValueOrDefault(original.Id) ?? original;
                var blocks = section.Blocks.ToList();
                if (section.Id == ReportSectionIds.Summary && curation.FamilyPanel == null)
                    blocks.Insert(0, new ReportParagraph("current-grouping-notice",
                        "Draft of the saved current grouping. No family panel is stored in this project. Group-specific, shared and unattributed signal remain separate; panel-based assignments can change both the grouping and its shared-signal fraction."));
                blocks.AddRange(figures.Where(f => f.SectionId == section.Id).Select(f => (ReportBlock)f.Figure));
                ReportFigureAvailabilityBlocks.Append(blocks, section.Id, unavailable);
                return section with { Blocks = blocks };
            }).ToArray(),
        };
        var sections = document.Sections.ToList();
        if (replacements.TryGetValue(ReportSectionIds.AssignmentConflicts, out var conflictSection))
            sections.Insert(sections.FindIndex(s => s.Id == ReportSectionIds.Results) + 1, conflictSection);
        int familyPosition = sections.FindIndex(s => s.Id == ReportSectionIds.AssignmentConflicts);
        familyPosition = familyPosition >= 0 ? familyPosition + 1 : sections.FindIndex(s => s.Id == ReportSectionIds.Results) + 1;
        sections.InsertRange(familyPosition, panelSections.Select(section => section with
        {
            Blocks = section.Blocks.Concat(figures.Where(f => f.SectionId == section.Id).Select(f => (ReportBlock)f.Figure))
                .Concat(unavailable.Where(f => f.SectionId == section.Id).Select((f, index) => (ReportBlock)new ReportParagraph(section.Id + ":unavailable-map:" + index.ToString(CultureInfo.InvariantCulture), f.Title + ": " + f.Reason))).ToArray(),
        }));
        var sourceWorld = manifest.FamilyWorldResult?.ForLength(manifest.DatabaseGapMinimumTagLength ?? FamilyWorldOptions.DefaultMinimumTagLength);
        if (sourceWorld != null)
            for (int i = 0; i < sections.Count; i++)
            {
                var blocks = sections[i].Blocks.ToList();
                int sourcePosition = blocks.FindLastIndex(b => b is ReportFigure figure && figure.Id.StartsWith("figure:family_signal_sources", StringComparison.Ordinal));
                if (sourcePosition >= 0)
                {
                    blocks.Insert(sourcePosition + 1, ReportSourceSupport.Build(sourceWorld, grouping));
                    sections[i] = sections[i] with { Blocks = blocks };
                }
            }
        document = document with { Sections = sections };
        var figureCaptions = plan.Charts.ToDictionary(c => "figure:" + c.FileName,
            c => c.CaptionInput ?? throw new InvalidOperationException("Caption data are unavailable for " + c.FileName), StringComparer.Ordinal);
        foreach (var binding in studies.CaptionBindings) figureCaptions.Add(binding.Key, binding.Value);
        foreach (var drawing in referenceDrawings) figureCaptions.Add("figure:" + drawing.Id,
            new FigureCaptionInput("Published composition comparison", drawing.Inputs.Caption, Array.Empty<CaptionNumber>()));
        var tableCaptions = document.Sections.SelectMany(s => s.Blocks).OfType<ReportTable>().ToDictionary(t => t.Id,
            t => new TableCaptionInput(t.Title, string.IsNullOrWhiteSpace(t.Caption)
                ? "Read across each row using the named columns and units" : t.Caption,
                SummaryColumns: Array.Empty<int>()), StringComparer.Ordinal);
        document = ReportCaptionBuilder.WithCaptions(document, figureCaptions, tableCaptions);
        var exports = new Dictionary<string, ReportCsvContent>(result.CsvExports, StringComparer.Ordinal)
        {
            ["protein_audit.csv"] = PanelAuditCsv.BuildCsv(curation, curation.PanelProteinAssignments == null
                ? Array.Empty<PanelFamilyAuditEvidence>()
                : Evidence.PanelAssignmentEvidenceStore.RequireCurrent(curation).Select(PanelAuditCsv.ToAuditEvidence).ToArray()),
        };
        foreach (var (auditFile, auditCsv) in Evidence.EvidenceExports.ReportFiles(curation)) exports.Add(auditFile, auditCsv);
        for (int i = 0; i < referenceDrawings.Count; i++) exports.Add("reference_figure_" + (i + 1).ToString(CultureInfo.InvariantCulture) + ".csv", ReportReferenceComparison.Csv(referenceDrawings[i].Inputs));
        if (sourceWorld != null && studies.Figures.Any(f => f.Figure.Id.StartsWith("figure:family_signal_sources", StringComparison.Ordinal)))
            exports.Add("family_sources_support.csv", ReportStudyExports.SourceSupport(sourceWorld));
        var layout = ReportSupplementLayout.Apply(document, exports);
        var familyFigures = HtmlFamilyFigurePacket.Prepare(studies, plan, compositionBasis, manifest, families, labels,
            contaminantFamilies); // Native drawing inputs, including pooled Pie.
        var sensitivityFigures = HtmlSensitivityFigurePacket.Prepare(plan); // U3d exact native inputs.
        exports.Add(FigureLayout.DetailFileName, studies.FigureDetailsCsv);
        var sheets = layout.Sheets.Concat(ReportStudyFigures.CombineFigureSupplements(studies.FigureDetailSheets,
            ReportCaptionTrace.Build(document, figureCaptions))).Concat(familyFigures.Sheets).Concat(sensitivityFigures.Sheets).ToArray();
        var panelKeys = compositionBasis.Map?.UserFamilies.Values.Where(f => !f.HasConflict && f.PanelFamilyKey != null)
            .ToDictionary(f => f.FamilyUserId.ToString(CultureInfo.InvariantCulture), f => f.PanelFamilyKey!, StringComparer.Ordinal)
            ?? new Dictionary<string, string>(StringComparer.Ordinal);
        return new(layout.Document, exports, figures)
        {
            PublicationGeometry = publicationGeometry,
            SupplementSheets = ReportTableSupplements.Complete(layout.Document, sheets), Selection = curation.ReportSelection,
            HtmlContext = new()
            {
                ChartAnalytics = data, // U3b uses the same analytics instance as the Word/native charts.
                ReferenceDrawings = referenceDrawings,
                UsesPanel = compositionBasis.UsesPanel, IsIdentity = compositionBasis.IsIdentity,
                IsAdditive = compositionBasis.Studies.FamilyRunShares?.Policy != SharedPeptidePolicy.CountInEveryFamily,
                StoredStudies = compositionBasis.Studies, PanelKeys = panelKeys,
                FamilyFiguresProvider = familyFigures.Build, // U3c
                SensitivityFiguresProvider = sensitivityFigures.Build, // U3d
                DatabaseEntryCounts = FamilyDatabaseEntryCounts.Read(curation),
                SourceUserIds = compositionBasis.SourceUserIds,
                ConflictingFamilyIds = compositionBasis.Map?.ConflictingUserIds ?? Array.Empty<int>(),
                FigureDetailsCsv = studies.FigureDetailsCsv,
                FamilySections = panelKeys.ToDictionary(pair => pair.Key, pair => ReportSectionIds.FamilyPrefix + pair.Value, StringComparer.Ordinal),
                World = sourceWorld, SourceGrouping = compositionBasis.SourceMembership(),
                CoverageCatalogProvider = currentSelection => HtmlCoverageCatalogBuilder.Build(curation, sourceStudies,
                    compositionBasis.SourceMembership() ?? grouping, compositionBasis.SourceUserIds, compositionBasis.Labels,
                    compositionBasis.SourceUserIds.SelectMany(pair => pair.Value.Select(id => (Id: id, Owner:
                        panelKeys.TryGetValue(pair.Key.ToString(CultureInfo.InvariantCulture), out string? key) ? ReportSectionIds.FamilyPrefix + key : ReportSectionIds.Results)))
                        .ToDictionary(pair => pair.Id, pair => pair.Owner), currentSelection),
                CoverageProvider = (id, addField, currentSelection) =>
                {
                    if (!int.TryParse(id, NumberStyles.Integer, CultureInfo.InvariantCulture, out int familyId)
                        || !compositionBasis.SourceUserIds.TryGetValue(familyId, out var sourceIds))
                        return Array.Empty<HtmlReportCoverage>();
                    string? owner = panelKeys.TryGetValue(id, out string? key) ? ReportSectionIds.FamilyPrefix + key : null;
                    return HtmlReportCoverageBuilder.Build(layout.Document, curation, sourceStudies, sourceIds,
                        addField, currentSelection, owner);
                },
            },
        };
    }

    public static void Write(ReportProjectExport export, string docxPath, ReportSelection? selection = null, OperationContext? operation = null)
    {
        selection ??= export.Selection;
        string destination = Path.GetFullPath(docxPath);
        string parent = Path.GetDirectoryName(destination)!;
        string stage = Path.Combine(parent, ".fq-report-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(stage);
        bool recovery = false;
        try
        {
            string word = Path.Combine(stage, Path.GetFileName(destination));
            string workbook = ReportSupplementWorkbook.PathForReport(word);
            var native = StageCsv(export, word, destination, operation);
            ReportSupplementWorkbook.WriteStaged(workbook, export.Document, export.SupplementSheets, selection, operation);
            File.WriteAllBytes(word, WordReportWriter.BuildBytes(export.Document, selection, operation));
            WriteHtml(export, word, selection, operation);
            ReportArtifactPublication.Publish(word, workbook, destination, operation ?? new OperationContext(), companionFiles: native);
        }
        catch (ReportPublicationRecoveryException) { recovery = true; throw; }
        finally
        {
            if (!recovery && string.Equals(Path.GetDirectoryName(Path.GetFullPath(stage)), parent, StringComparison.OrdinalIgnoreCase)
                && Path.GetFileName(stage).StartsWith(".fq-report-", StringComparison.Ordinal))
                try { Directory.Delete(stage, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    public static IReadOnlyList<(string Source, string Destination)> StageCsv(ReportProjectExport export, string stagedWord,
        string destinationWord, OperationContext? operation = null)
    {
        string Folder(string word) => Path.Combine(Path.GetDirectoryName(Path.GetFullPath(word))!, Path.GetFileNameWithoutExtension(word) + "_data");
        string stage = Folder(stagedWord), destination = Folder(destinationWord); Directory.CreateDirectory(stage);
        var files = new List<(string, string)>(); int written = 0;
        operation?.Report("report-csv", "Writing native report CSV files", 0, export.CsvExports.Count);
        foreach (var csv in export.CsvExports)
        {
            if (Path.GetFileName(csv.Key) != csv.Key) throw new InvalidDataException("A native report export needs a file name without a directory.");
            operation?.Report("report-csv", "CSV " + (++written).ToString(CultureInfo.InvariantCulture) + " of "
                + export.CsvExports.Count.ToString(CultureInfo.InvariantCulture) + ": " + csv.Key, written, export.CsvExports.Count);
            string path = Path.Combine(stage, csv.Key); csv.Value.WriteTo(path, operation?.CancellationToken ?? default);
            files.Add((path, Path.Combine(destination, csv.Key)));
        }
        return files;
    }

    public static void WriteHtml(ReportProjectExport export, string wordPath, ReportSelection? selection = null, OperationContext? operation = null)
    {
        operation?.Report("report-html", "Writing the interactive HTML report", 0, 1);
        operation?.ThrowIfCancellationRequested();
        selection ??= export.Selection;
        var payload = HtmlReportPayloadBuilder.Build(export.Document, export.SupplementSheets, selection,
            export.HtmlContext, Path.GetFileName(wordPath));
        payload = HtmlReportFigures.Build(payload, export.Document, selection);
        payload = payload with { Composition = payload.Composition with
            { ContributionRunCount = payload.Composition.ContributionRows.Count == 0 ? null
                : export.HtmlContext.StoredStudies?.FamilyRunShares?.Runs.Count } };
        HtmlReportWriter.Write(HtmlReportWriter.PathForReport(wordPath), payload, operation);
        operation?.Report("report-html", "Interactive HTML report written", 1, 1);
    }
}
