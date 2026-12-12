using FamilyQuant.Homology;
using FamilyQuant.DeNovo;
using FamilyQuant.Report;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace FamilyQuant.Tests;

internal static partial class Program
{
    private static (FamilyClusterFile Project, List<QuantRow> Rows, QuantManifest Manifest) SensitivityProjectFixture()
    {
        var input = SensitivityInput();
        var project = SwCuration(input);
        var rows = new List<QuantRow>();
        void Add(string run, string side, string sequence, double signal)
        {
            int scan = rows.Count + 1;
            rows.Add(new() { Run = run, Side = side, Sequence = sequence, Scan = scan, Charge = 2, PrecursorMz = 400 + 20 * scan,
                EnvelopeSum = signal, IsotopeAreas = new[] { signal, 0d, 0, 0, 0, 0 } });
        }
        Add("one", "identified", "ACDEFGHWK", 80); Add("one", "identified", "ACDEFGHFK", 20);
        Add("two", "identified", "ACDEFGHWK", 40); Add("two", "identified", "ACDEFGHFK", 60);
        Add("one", "de novo", "ACDTFAAWK", 50); Add("two", "de novo", "ACDTFAAWK", 25);
        // Use native side constants: neither the fixture nor the runner guesses route names.
        foreach (var row in rows.Where(r => r.Side == "de novo")) row.Side = NativeQuantFractions.SideDeNovo;
        var rule = SwRule(HomologyShortWindowEvidenceForm.ShortWindowIdentity, HomologyShortWindowEvidenceDefaults.Minimum)
            .WithScope(HomologyShortWindowEvidenceScope.IdentifiedOnly);
        var manifest = new QuantManifest { FamilyMapping = FamilyEnvelopeQuant.ProvenanceForScience(project, .8, null, 7, rule), TaxonLineages = input.Lineages };
        var options = HomologyDefaults.ForStoredMapping(manifest.FamilyMapping);
        var hits = FamilyEnvelopeQuant.SearchCuration(rows, project, options);
        var attribution = FamilyEnvelopeQuant.AttributePeptides(FamilyEnvelopeQuant.PreparePeptides(rows), FamilyEnvelopeQuant.AttributeHits(hits, project));
        manifest.FamilyRunShares = FamilyCompositionStudy.BuildRunShares(attribution);
        manifest.FamilyProteinCounts = FamilyCompositionStudy.BuildProteinCounts(attribution, project.MyExtendedFastaItems);
        return (project, rows, manifest);
    }

    private static void ShortWindowProjectSensitivityTests(string folder)
    {
        Directory.CreateDirectory(folder);
        var fixture = SensitivityProjectFixture();
        var panel = ShortWindowCalibration.RunSensitivity(SensitivityInput());
        var plan = WithholdingLadder.Plan(fixture.Project, 1001, fixture.Manifest.TaxonLineages);
        string before = JsonSerializer.Serialize(fixture.Manifest), proteins = JsonSerializer.Serialize(fixture.Project), quant = JsonSerializer.Serialize(fixture.Rows);
        var result = ShortWindowProjectSensitivity.Run(fixture.Project, fixture.Rows, fixture.Manifest, plan, panel);
        var selected = result.Points.FirstOrDefault(p => p.Cut is { Series: "stored_gate", Control: "identity", Minimum: .89 });
        Check("SB2 the frozen0.89 row reproduces every stored family mean", result.FrozenRowReproducesStored == true && selected?.LargestFamilyChangePoints == 0
            && selected.Families.All(f => f.Mean == f.StoredMean && f.MeasuredMean == f.StoredMeasuredMean));
        Check("SB2 the frozen0.89 row reproduces per-run signals, shares and sample SD", selected!.Families.All(f =>
        {
            var stored = fixture.Manifest.FamilyRunShares!.Families.Single(s => s.FamilyUserId == f.FamilyId);
            return f.SampleSd == stored.StandardDeviation && f.Runs.All(r =>
            {
                var old = stored.Runs.Single(s => s.Run == r.Run);
                return r.Signal == old.Signal && r.AssignedFraction == old.ShareOfAssignedSignal && r.MeasuredFraction == old.ShareOfMeasuredSignal
                    && r.StoredAssignedFraction == old.ShareOfAssignedSignal && r.StoredMeasuredFraction == old.ShareOfMeasuredSignal;
            });
        }));
        var legacy = SensitivityProjectFixture();
        legacy.Manifest.FamilyMapping = FamilyEnvelopeQuant.ProvenanceForScience(legacy.Project, .8, null, null,
            SwRule(HomologyShortWindowEvidenceForm.ShortWindowIdentity, .89).WithScope(HomologyShortWindowEvidenceScope.IdentifiedOnly));
        var legacyResult = ShortWindowProjectSensitivity.Run(legacy.Project, legacy.Rows, legacy.Manifest, plan, panel);
        Check("SB2 a legacy mapping uses the program-default minimum-length fallback and frozen genus result",
            legacyResult.Points.Single(p => p.Cut is { Series: "stored_gate", Control: "identity", Minimum: .89 }).Options.MinimumHomologyLength
                == new DeNovoFilterCriteria().MinLength
            && legacyResult.Points.Single(p => p.Cut is { Series: "stored_gate", Control: "identity", Minimum: .89 }).GenusRecoveryPercent == selected.GenusRecoveryPercent
            && legacyResult.Points.Single(p => p.Cut is { Series: "stored_gate", Control: "identity", Minimum: .89 }).GenusWrongPercent == selected.GenusWrongPercent);
        var perturbed = SensitivityProjectFixture();
        perturbed.Manifest.FamilyRunShares!.Families[0].Runs[0].ShareOfAssignedSignal += 5e-13;
        var perturbedResult = ShortWindowProjectSensitivity.Run(perturbed.Project, perturbed.Rows, perturbed.Manifest, plan, panel);
        Check("SB2 frozen reproduction rejects a sub-tolerance stored-share difference", perturbedResult.FrozenRowReproducesStored == false);
        var keys = CompositionFigureData.Build(fixture.Project, fixture.Manifest).AllFamilies.Select(f => f.Key).Order().ToArray();
        Check("SB2 all cuts retain the native composition family keys and run means", result.Points.Count == ShortWindowProjectSensitivity.Cuts(panel, .8).Count
            && result.Points.All(p => p.Families.Select(f => f.Key).Order().SequenceEqual(keys) && p.Families.All(f => f.Runs.Count == 2)));
        var loose = result.Points.FirstOrDefault(p => p.Cut is { Series: "stored_gate", Control: "identity", Minimum: .85 });
        Check("SB2 genus wrong-family credit changes across the8of9boundary", loose?.GenusWrongPercent is > 0 && selected?.GenusWrongPercent == 0
            && loose.GenusRuns == 2 && selected.GenusRuns == 2 && loose.GenusRecoveryPercent.HasValue && selected.GenusRecoveryPercent.HasValue);
        var lowered = result.Points.FirstOrDefault(p => p.Cut is { Series: "lowered_gate", Control: "identity", Minimum: .6 });
        Check("SB2 lowering the general gate can change full-database composition", lowered?.LargestFamilyChangePoints is > 0
            && result.Points.All(p => p.Options.ShortWindowEvidence?.Calibration == null));
        Check("SB2 settings, stored studies, proteins and measured rows remain byte-identical in memory", before == JsonSerializer.Serialize(fixture.Manifest)
            && proteins == JsonSerializer.Serialize(fixture.Project) && quant == JsonSerializer.Serialize(fixture.Rows));
        string projectPath = Path.Combine(folder, "computed-" + Guid.NewGuid().ToString("N") + ".fqproj");
        ProjectStore.WriteFqproj(projectPath, fixture.Project, fixture.Rows, fixture.Manifest);
        string projectHash = FileFingerprint.Sha256(projectPath);
        string panelFolder = Path.Combine(folder, "public-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(panelFolder);
        string panelPath = Path.Combine(panelFolder, "calibration.json"); File.WriteAllText(panelPath, JsonSerializer.Serialize(panel, ShortWindowCalibration.JsonOptions));
        string panelHash = FileFingerprint.Sha256(panelPath), output = Path.Combine(folder, "native-" + Guid.NewGuid().ToString("N"));
        int exit = ShortWindowProjectSensitivityCommand(new[] { "--short-window-project-sensitivity", projectPath, "1001", panelFolder, output, "--no-fetch" });
        Check("SB2 native command preserves input and exact working-copy bytes", exit == 0 && FileFingerprint.Sha256(projectPath) == projectHash
            && FileFingerprint.Sha256(Path.Combine(output, "input_copy.fqproj")) == projectHash && FileFingerprint.Sha256(panelPath) == panelHash);
        Check("SB2 exports full composition, curve and native ladder source tables for every cut", new[] { "family_mean_sensitivity.csv", "family_run_sensitivity.csv", "project_curve.csv", "project_sensitivity.json", "provenance.json", "method.txt" }
            .All(file => File.Exists(Path.Combine(output, file))) && ShortWindowProjectSensitivity.Cuts(panel, .8).All(cut =>
                LadderSummary.SourceFiles.Append("ladder_summary.csv").All(file => File.Exists(Path.Combine(output, "cuts", cut.DirectoryKey, file)))));
        var nativeSummary = ReportCsvTable.Build("native", "", File.ReadAllText(Path.Combine(output, "cuts", "stored_gate", "identity_0_85", "ladder_summary.csv")), "");
        Check("SB2 pooled genus values equal the native ladder summary", loose?.GenusWrongPercent == double.Parse(
            nativeSummary.Rows.Single(r => r[0] == "wrong_family_rate_after")[4], CultureInfo.InvariantCulture));
        Check("SB2 native command refuses a completed output directory", Throws<IOException>(() => ShortWindowProjectSensitivityCommand(new[]
            { "--short-window-project-sensitivity", projectPath, "1001", panelFolder, output, "--no-fetch" })));
        string storedOut = Path.Combine(folder, "stored-only-" + Guid.NewGuid().ToString("N"));
        ShortWindowProjectSensitivityCommand(new[] { "--short-window-project-sensitivity", projectPath, "1001", panelFolder, storedOut, "--series", "stored_gate", "--no-fetch" });
        var storedOnly = JsonSerializer.Deserialize<ShortWindowProjectSensitivityResult>(File.ReadAllText(Path.Combine(storedOut, "project_sensitivity.json")), ShortWindowCalibration.JsonOptions)!;
        Check("SB3c selector executes and exports stored gate only; default retains both", storedOnly.Points.Count * 2 == result.Points.Count
            && storedOnly.Points.All(p => p.Cut.Series == "stored_gate") && result.Points.Select(p => p.Cut.Series).Distinct().Count() == 2
            && !Directory.Exists(Path.Combine(storedOut, "cuts", "lowered_gate")) && storedOnly.FrozenRowReproducesStored == true
            && FileFingerprint.Sha256(projectPath) == projectHash && FileFingerprint.Sha256(Path.Combine(storedOut, "input_copy.fqproj")) == projectHash);
        storedOnly.Points.RemoveAll(p => p.Cut.Series != "stored_gate");
        var storedFigure = ShortWindowSensitivityFigure.Build(panel, storedOnly, PublicationSize.DoubleColumn);
        var drawn = PublicationFigureSourceData.Read(storedFigure.SourceDataCsv("stored-only.source_study.json"));
        Check("SB3c stored-only figure scopes the lowered series to public A/B", storedFigure.Caption.Contains("lowered-gate series appears in public panels A and B only", StringComparison.OrdinalIgnoreCase)
            && drawn.Any(r => r["source_study"] == "public" && r["series_or_family"].StartsWith("lowered_gate:", StringComparison.Ordinal))
            && !drawn.Any(r => r["source_study"] == "project" && r["series_or_family"].StartsWith("lowered_gate:", StringComparison.Ordinal)));
        var absent = JsonSerializer.Deserialize<QuantManifest>(JsonSerializer.Serialize(fixture.Manifest))!; absent.FamilyRunShares = null;
        Check("SB2 refuses missing computed shares rather than inventing a baseline", Throws<InvalidDataException>(() =>
            ShortWindowProjectSensitivity.Run(fixture.Project, fixture.Rows, absent, plan, panel)));
        var incomplete = JsonSerializer.Deserialize<QuantManifest>(JsonSerializer.Serialize(fixture.Manifest))!;
        incomplete.FamilyRunShares!.Method = "Unspecified partial study";
        Check("SB2 a partial study cannot establish zero for an omitted baseline family", Throws<InvalidDataException>(() =>
            ShortWindowProjectSensitivity.Run(fixture.Project, fixture.Rows, incomplete, plan, panel)));
        var merged = EffectivePanelFixture();
        var mergedRule = SwRule(HomologyShortWindowEvidenceForm.ShortWindowIdentity, .89).WithScope(HomologyShortWindowEvidenceScope.IdentifiedOnly);
        merged.Manifest.FamilyMapping = FamilyEnvelopeQuant.ProvenanceForScience(merged.File, .8, null, 7, mergedRule);
        var mergedHits = FamilyEnvelopeQuant.SearchCuration(merged.Rows, merged.File, HomologyDefaults.ForStoredMapping(merged.Manifest.FamilyMapping));
        var mergedAssigned = FamilyEnvelopeQuant.AttributePeptides(FamilyEnvelopeQuant.PreparePeptides(merged.Rows), FamilyEnvelopeQuant.AttributeHits(mergedHits, merged.File));
        FamilyCompositionStudy.StoreRunShares(merged.Manifest, mergedAssigned);
        EffectivePanelFamilyStudy.Store(merged.Manifest, mergedAssigned, mergedHits, merged.File);
        var fullOnly = new WithholdingLadderPlan { Steps = new() { new() { Index = 0, Label = "Full database", Rank = "full" } } };
        var mergedResult = ShortWindowProjectSensitivity.Run(merged.File, merged.Rows, merged.Manifest, fullOnly, panel);
        var mergedSelected = mergedResult.Points.Single(p => p.Cut is { Series: "stored_gate", Control: "identity", Minimum: .89 });
        Check("SB2 merged panel candidates collapse before native family-unique credit", mergedResult.FrozenRowReproducesStored == true
            && mergedSelected.Families.Single(f => f.Key == "panel:main").Mean == .5
            && mergedSelected.Families.Select(f => f.Key).Order().SequenceEqual(CompositionFigureData.Build(merged.File, merged.Manifest).AllFamilies.Select(f => f.Key).Order()));
        Check("SB2 unavailable genus measurements remain null with a notice", mergedResult.Notices.Count > 0
            && mergedResult.Points.All(p => p.GenusWrongPercent == null && p.GenusRecoveryPercent == null && p.GenusRuns == 0));
        Console.WriteLine("SB2 synthetic packet: " + output);
    }
}
