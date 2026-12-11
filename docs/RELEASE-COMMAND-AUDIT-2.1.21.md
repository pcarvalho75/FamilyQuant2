# 2.1.21 release command and Help audit (RL13b)

Static audit only. No full suite, package or analysis producer was launched.
Published 2.1.20 (`ea4913f1`) versus integration `f27d4b4c` has nine new operational
commands. Four more come from frozen LX1-B `0d1ae575`, merged later with
SEAM1/LX1. All thirteen are listed in RELEASE_NOTES.md with argument order and
source mutability. Test-only commands remain in the test catalog and inventory.

| Command | Registration/source | Help/reference checked |
| --- | --- | --- |
| `--resolve-panel-conflicts` | FamilyQuant.Tests/Program.PanelConflicts.cs | PanelReportHelp.cs, conflict resolution |
| `--curation-sister-audit` | FamilyQuant.Tests/Program.CurationSisterAudit.cs | PanelReportHelp.cs, sister audit; docs/INDEX.md |
| `--resolve-sister-families` | FamilyQuant.Tests/Program.CurationSisterAudit.cs | PanelReportHelp.cs, sister resolution; docs/INDEX.md |
| `--curation-leave-one-out` | FamilyQuant.Tests/Program.CurationLeaveOneOut.cs | Evidence/PanelEvidenceHelp.cs; docs/CURATION-LEAVE-ONE-OUT.md |
| `--peptide-sharing` | FamilyQuant.Tests/Program.Commands.PeptideSharing.cs | HelpContent.cs, stored sharing study; docs/TEST-COMMANDS.md |
| `--peptide-sharing-figure` | FamilyQuant.Tests/Program.Commands.PeptideSharing.cs | HelpContent.cs, read-only figure command |
| `--reference-comparison` | FamilyQuant.Tests/Program.ReferenceComparisonCommand.cs | ReferenceComparisonHelp.cs, full invocation and geometry contract |
| `--withholding-ladder` | FamilyQuant.Tests/Program.WithholdingLadder.cs | WithholdingLadderHelp.cs; docs/INDEX.md taxon argument and --no-fetch |
| `--nterm-measure` | FamilyQuant.Tests/Program.TerminalMarkers.cs | HelpContent.cs, read-only terminal-marker measurement |
| `--prepare-short-window-calibration` | Frozen LX1-B 0d1ae575, Program.ShortWindowEvidence.cs | docs/SHORT-WINDOW-EVIDENCE.md and docs/calibration/LX1-B/README.md at that commit; pending integration |
| `--rebuild-short-window-source` | Frozen LX1-B 0d1ae575, Program.ShortWindowEvidence.cs | docs/SHORT-WINDOW-EVIDENCE.md and docs/calibration/LX1-B/README.md at that commit; pending integration |
| `--calibrate-short-window-evidence` | Frozen LX1-B 0d1ae575, Program.ShortWindowEvidence.cs | docs/SHORT-WINDOW-EVIDENCE.md and docs/calibration/LX1-B/README.md at that commit; pending integration |
| `--short-window-share-change` | Frozen LX1-B 0d1ae575, Program.ShortWindowEvidence.cs | docs/SHORT-WINDOW-EVIDENCE.md and docs/calibration/LX1-B/README.md at that commit; pending integration |

The audit corrects the draft's copy/read-only distinction and replaces the old
repository-project calibration claim with approved reviewed Swiss-Prot 2026_04.
The required de novo protein-unique definition is retained verbatim.

Help gaps for sister audit/resolution, terminal-marker measurement and stored-study
figure export are filled in general terms. Calibration commands use their
explicit technical reference instead of adding implementation detail to Results.

D160 wording was checked against the current desk roadmap and LX1's options:
AllRoutes is the staged default; IdentifiedOnly is the recorded override for
identified rescue, including rescue after withholding. Rule A is independent.
Final default choice and merged Help coherence remain part of the LX1 gate.

D155 concerns freshness of 1,950 historical ledger test receipts. Release notes
state the explicit skip and why the legacy execution/source artifact set cannot
be established as current proof here. Other structural and functional checks
still run. No new proof count or completed full-suite result is claimed at RL13b.
RL13c performs refresh/full suite after integration.

The new section has no em or en dash. Historical release notes are preserved
unchanged. The release remains staged, not published.
