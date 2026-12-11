# 2.1.21 release command and Help audit (RL13b)

Static documentation audit. It launches no suite, package or analysis producer;
the separate RL13c-early full-suite result belongs to `731569e3`.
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
| `--withholding-ladder` | FamilyQuant.Tests/Program.WithholdingLadder.cs | WithholdingLadderHelp.cs; docs/INDEX.md taxon argument and --no-fetch; LXA-code 74e800d9 for both independent scope flags |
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

D160/D162 wording was checked against LXA-code `74e800d9`, supplied by the desk
while in review. New computations default both rules to IdentifiedOnly for
identified rescue, including rescue after withholding. Rule A's default remains
pending Paulo's confirmation. AllRoutes is the independently recorded alternative
for either rule. The exact compute.json names are SharedDomainAttributionScope
and ShortWindowEvidenceScope; the ladder flags are --shared-domain-attribution-scope
and --short-window-evidence-scope. Existing stored scopes and legacy guard
semantics are retained. This wording stages the target; it does not merge the
in-review code or extend the early suite's validation to it.

D164 records the three study-constant provenance texts once per export in
peptide_sharing_provenance.csv beside peptide_sharing.csv. The notes and release
page draft describe that sidecar; the other sharing-table columns stay unchanged.

D155 concerns freshness of 1,950 historical ledger test receipts. Release notes
state the explicit skip and why the legacy execution/source artifact set cannot
be established as current proof here. Other structural and functional checks
still run. No new proof count or completed full-suite result is claimed at RL13b.
RL13c performs refresh/full suite after integration.

The new section has no em or en dash. Historical release notes are preserved
unchanged. The release remains staged, not published.
