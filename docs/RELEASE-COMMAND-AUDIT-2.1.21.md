# 2.1.21 release command and Help audit (RL13b2)

Static documentation audit after release branch `677c89f9`, using the command catalog at analyses `d30399fb` and later merged S6/INT1 code through `72469d85`, including LXA-off. No application, scientific producer, suite or package is run. The early full-suite result at `731569e3` predates these changes and does not validate the later code.

Names and catalogued argument order come from `d30399fb:docs/INDEX.md`, with registrations and technical references checked at the same commit. Catalog gaps are explicit: FIG1 is verified from its registration; POS1 is verified at merged source 2f6b9d47. Test-only commands stay in the test catalog.

The catalog lists 11 of the 21 audited operational names. Its missing entries are --peptide-sharing, --peptide-sharing-figure, --reference-comparison, the four short-window calibration/share commands, --workflow-figure, --fetch-domain-positions and --family-sensitivity. Their exact names are verified against the registered handlers below; no spelling is inferred from a feature name. RL13b2 leaves the catalog itself unchanged.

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

It writes positions.fqproj, positions_fetch.csv and summary.json on a copy. Reuse requires the same accession and sequence and keeps the original source record; the remaining proteins are fetched. Domain-derived studies can become stale and need recomputation. Neither input project is rewritten. POS1 is now merged in analyses 9a350425; its command was absent from the older d30399fb snapshot.

S6-cmd `5dda7e4e` is now merged in analyses `d25bce24`. Its registration supplies `--family-sensitivity <computed.fqproj> <fresh-outdir> [--compare <computed.fqproj>]`. The command runs the Results screen's native sensitivity workflow off screen, writes a saved copy and native CSV, and keeps both source projects unchanged. The command is absent from the older d30399fb catalog; its spelling and optional argument are verified against the merged handler.

## Behavior changes checked

- ENL selects approved other-language display names through the list's existing column; figures do not join an external label table.
- SUPP1 S3 plots retained Rule B calibration, both forms/populations, the recorded point and unavailable accepted denominators.
- FIGD adds exact drawn-value CSV, native study JSON, caption and full label key. Replay reads the CSV alone and recomputes no scientific quantity.
- COMP1 reuses native means, SD, CV and identified/de novo parts. Optional PU1/CF1/decoy inputs use native formats and recorded hashes; unavailable cells retain NA and a reason.
- RC1-geo2 places labels inside their bands, clears near-zero markers and lifts wide titles. Both 85 and 175 mm scenes pass the same gate; plotted values do not change.
- D164 writes three study-constant texts once in peptide_sharing_provenance.csv beside peptide_sharing.csv; numeric columns stay unchanged. HTML is written in parts. OOM2 disk-backed tables and bounded previews are 2.1.22 work, not claimed here.
- QS1 restores recorded paths and Quantify choices. QS1-T6 changes only the older three-isotope/one-point pair to six/three for the next Quantify. Other positive recorded pairs restore, and saved results remain unchanged.
- INT1 (merged at 14de7d31) aligns source/response retrieval timestamps, restores cached credit routes and repairs the native Excel validation layout. These are integration fixes, not a new scientific analysis.
- CA1 refuses a sister with a different or mixed UniProt family; shared domains alone do not override that refusal.

## Pending Rule A default and release gates

**Rule A:** IdentifiedOnly by default, pending Paulo's confirmation (D162).

That isolated sentence is repeated verbatim in the release notes and both public drafts so it can be changed independently. Rule B defaults to IdentifiedOnly (D160). The independent compute.json names are SharedDomainAttributionScope and ShortWindowEvidenceScope: Rule A accepts Off, IdentifiedOnly or AllRoutes, while Rule B accepts IdentifiedOnly or AllRoutes. Ladder flags are --shared-domain-attribution-scope and --short-window-evidence-scope. Explicit Off leaves Rule A unconfigured while retaining its selection in settings, provenance and cache identity. AllRoutes remains an explicit alternative. Reopened projects retain recorded scopes; an absent guard stays OFF, and a historical guard without Scope keeps its original AllRoutes meaning. Identified-only includes rescue after withholding.

D155 explicitly skips freshness validation of 1,950 historical ledger receipts whose current execution/source artifacts cannot be established as a complete set. Structural and functional checks still run. This audit claims no new receipt proof count, completed final full suite, package validation or publication. RL13c performs final integration checks; publication still needs Paulo's word.

The current release section and updated drafts contain no em or en dash. Historical release sections are preserved byte for byte. No program file, pinned ledger row or scientific result is changed by RL13b2.
