# 2.1.21 release command and Help audit (NOTES3)

Static documentation refresh against `05696df7:docs/INDEX.md`, the current respin preparation catalog. All 21 operational command names in RELEASE_NOTES.md are now catalogued; the earlier RL13b2 catalog gaps have been filled. Registrations and the references below retain their checked argument order and copy/read-only limits.

ENG-CUR `c90b2c3f` supplies the shared Curate/Results/report label path; POS2 `abf90aa4` and `00b16b7b` separate grouping stamps from stored positions; PF2-FIG4 `9ec88342` joins the other figure polish. RA-DEF `fd932602` changes the default for new computations while retaining stored scope semantics. These are respin inputs, with their changed lines scheduled for REV-B. This documentation audit runs no scientific producer or package and claims no final release-suite result.

| Command | Registration/source under FamilyQuant.Tests | Help/reference checked |
| --- | --- | --- |
| `--resolve-panel-conflicts` | Program.PanelConflicts.cs | PanelReportHelp.cs; docs/INDEX.md; copy, moves and undecided cases |
| `--curation-sister-audit` | Program.CurationSisterAudit.cs | PanelReportHelp.cs; read-only audit and membership-checked shares |
| `--resolve-sister-families` | Program.CurationSisterAudit.cs | PanelReportHelp.cs; copy-only joins and strict UniProt family verdicts |
| `--curation-leave-one-out` | Program.CurationLeaveOneOut.cs | Evidence/PanelEvidenceHelp.cs; docs/CURATION-LEAVE-ONE-OUT.md |
| `--peptide-sharing` | Program.Commands.PeptideSharing.cs | HelpContent.cs; CSV/provenance, workbook, HTML and Word on a copy |
| `--peptide-sharing-figure` | Program.Commands.PeptideSharing.cs | HelpContent.cs; read-only stored-study figures |
| `--reference-comparison` | Program.ReferenceComparisonCommand.cs | ReferenceComparisonHelp.cs; mapping, typed values and strict geometry |
| `--withholding-ladder` | Program.WithholdingLadder.cs | WithholdingLadderHelp.cs; taxon, --no-fetch and independent scope flags |
| `--nterm-measure` | Program.TerminalMarkers.cs | HelpContent.cs; read-only measurement, saved results unchanged |
| `--prepare-short-window-calibration` | Program.ShortWindowEvidence.cs | docs/SHORT-WINDOW-EVIDENCE.md; docs/calibration/LX1-B/README.md; merged preparation |
| `--rebuild-short-window-source` | Program.ShortWindowEvidence.cs | Same references; retained-source replay offline |
| `--calibrate-short-window-evidence` | Program.ShortWindowEvidence.cs | Same references; both forms/populations and recorded selection criteria |
| `--short-window-share-change` | Program.ShortWindowEvidence.ShareChange.cs | Same references; read-only stored-measurement comparison |
| `--set-display-labels` | Program.DisplayLabels.cs | docs/INDEX.md; ENL copy, row_code/english_label into other-language names; original text, rules, memberships and numbers retained |
| `--calibration-figure` | Program.CalibrationFigure.cs | docs/INDEX.md; docs/CALIBRATION-FIGURE.md; retained curves/selection, no fetch or recalibration |
| `--replot-publication-figure` | Program.PublicationSourceData.cs | docs/INDEX.md; docs/PUBLICATION-SOURCE-DATA.md; exact CSV-only scene replay |
| `--composition-figure` | Program.Commands.Composition.cs | docs/INDEX.md; docs/COMPOSITION-FIGURE.md; --pu1, --cf1-moves, --decoys, --top; native input hashes and explicit unavailable cells |
| `--homology-rule-study` | Program.HomologyRuleStudy.cs | docs/INDEX.md; copy, full-database per-run shares, credit changes and position provenance |
| `--workflow-figure` | Program.Commands.Look.cs; ScreenHarness.WorkflowFigure.cs | Registration requires project then fresh output; project screens rendered off screen |
| `--fetch-domain-positions` | POS1 2f6b9d47, Program.DomainPositionFetch.cs | docs/DOMAIN-POSITION-FETCH.md on that branch; --scope and --reuse; absent from d30399fb |
| `--family-sensitivity` | Program.FamilySensitivityCommand.cs, merged S6-cmd 5dda7e4e | Native Results Calculate/Compare workflow on a copy; optional --compare reads a compatible computed project |

RELEASE_NOTES.md lists complete invocations. The four earlier calibration commands now refer to merged LX1-B rather than claiming that integration is pending.

POS1's checked syntax is:

```text
--fetch-domain-positions <project.fqproj> <fresh-outdir>
    [--scope hit-targets|neighbourhood|all|list <file>]
    [--reuse <earlier.fqproj>]
```

It writes positions.fqproj, positions_fetch.csv and summary.json on a copy. Reuse requires the same accession and sequence and keeps the original source record; the remaining proteins are fetched. POS2 leaves current grouping facts, subclass labels and confirmed tasks current when only positions change; position-derived studies can still need recomputation. Neither input project is rewritten. POS1 is now merged in analyses 9a350425; its command is now in the current catalog.

S6-cmd `5dda7e4e` is now merged in analyses `d25bce24`. Its registration supplies `--family-sensitivity <computed.fqproj> <fresh-outdir> [--compare <computed.fqproj>]`. The command runs the Results screen's native sensitivity workflow off screen, writes a saved copy and native CSV, and keeps both source projects unchanged. The command is now in the current catalog; its spelling and optional argument remain verified against the merged handler.

## Behavior changes checked

- ENL selects approved other-language display names through the list's existing column. ENG-CUR uses the same SourceLabels resolver in the Curate table and selected-family heading as Results/reports, with Name behaviour, fallback, curation bytes and stored numbers retained.
- SUPP1 S3 plots retained Rule B calibration, both forms/populations, the recorded point and unavailable accepted denominators.
- FIGD adds exact drawn-value CSV, native study JSON, caption and full label key. Replay reads the CSV alone and recomputes no scientific quantity.
- COMP1 reuses native means, SD, CV and identified/de novo parts. Optional PU1/CF1/decoy inputs use native formats and recorded hashes; unavailable cells retain NA and a reason.
- RC1-geo2 places labels inside their bands, clears near-zero markers and lifts wide titles. Both 85 and 175 mm scenes pass the same gate; plotted values do not change.
- D164 writes three study-constant texts once in peptide_sharing_provenance.csv beside peptide_sharing.csv; numeric columns stay unchanged. HTML is written in parts. OOM2 disk-backed tables and bounded previews are 2.1.22 work, not claimed here.
- QS1 restores recorded paths and Quantify choices. QS1-T6 changes only the older three-isotope/one-point pair to six/three for the next Quantify. Other positive recorded pairs restore, and saved results remain unchanged.
- INT1 (merged at 14de7d31) aligns source/response retrieval timestamps, restores cached credit routes and repairs the native Excel validation layout. These are integration fixes, not a new scientific analysis.
- CA1 refuses a sister with a different or mixed UniProt family; shared domains alone do not override that refusal.

## Rule A default and release gates

Rule A: Off by default (D170); IdentifiedOnly and AllRoutes are recorded alternatives

This default applies to new computations. Stored projects keep their recorded scopes and saved results; Rule B remains IdentifiedOnly by default.

FQLoo supplied that isolated sentence verbatim with READY RA-DEF `fd932602` (M46). It is identical in the release notes and both public drafts. Rule B defaults to IdentifiedOnly (D160). The independent compute.json names are SharedDomainAttributionScope and ShortWindowEvidenceScope: Rule A accepts Off, IdentifiedOnly or AllRoutes, while Rule B accepts IdentifiedOnly or AllRoutes. Ladder flags are --shared-domain-attribution-scope and --short-window-evidence-scope. Explicit Off leaves Rule A unconfigured while retaining its selection in settings, provenance and cache identity. AllRoutes remains an explicit alternative. Reopened projects retain recorded scopes; an absent guard stays OFF, and a historical guard without Scope keeps its original AllRoutes meaning. Identified-only includes rescue after withholding.

D155 explicitly skips freshness validation of 1,950 historical ledger receipts whose current execution/source artifacts cannot be established as a complete set. Structural and functional checks still run. This audit claims no new receipt proof count, completed final full suite, package validation or publication. RL13e starts the full suite beside REV-B; RL13f packages only after their gates are met. Publication still needs Paulo's word.

The current release section and updated drafts contain no em or en dash. Historical release sections are preserved byte for byte. No program file, pinned ledger row or scientific result is changed by NOTES3.
