# FamilyQuant release notes

This file preserves historical release notes, including their original pending-publish labels. It is not the current
checkout release status. Current work and release gates are in [the roadmap](docs/ROADMAP.md), with build/test commands
in [the catalog](docs/INDEX.md). No historical version heading is changed by this note.

## 2.1.22 (release validation, not published)

- **Large report tables stream to disk.** CSV producers and workbook worksheets write through temporary files instead of assembling each complete table in memory. Full native tables keep their rows, order and numeric formatting. Sharing tables above 1,000 rows embed a bounded summary preview in the HTML report, with a link to the full CSV in the report's companion data folder. The workbook retains the complete table. Report publication includes the companion CSVs in the same rollback operation.
- **Captions identify their rule keys.** Withholding leak captions name the rule key used by their data instead of assigning a manuscript supplement number.

- **Study the short-window identity cut without changing the frozen rule.** The public calibration mode compares observed identity cuts and reference cuts with OFF and exact-only controls, retaining the full error and recovery denominators. A companion command reattributes a computed project copy at those cuts and writes native family shares, changes from stored composition and per-cut withholding-ladder results. `--series` selects the stored general gate, the lowered-gate alternative or both. The Figure 5 command reads the completed studies and writes six-panel figures at 85 and 175 mm with exact source tables; `--project-label` sets the project subtitle. Each cut and lowered-gate alternative is a transient study parameter. The frozen production Rule B minimum remains **0.89**, and the production general identity gate remains **0.80**. Source project settings and measured envelopes remain unchanged. Public accepted-error rates and project genus wrong-family shares use different denominators and are reported separately.

All commands below are run with `FamilyQuant.Tests.exe`. Use fresh output directories. The [study reference](docs/SHORT-WINDOW-SENSITIVITY.md) defines the series, controls, missing-value reasons and input-preservation checks.

| Invocation | Purpose |
|---|---|
| `--calibrate-short-window-evidence <known-answers.json[.gz]> <fresh-outdir> --sensitivity [--reference-record <provenance.json>]` | Run the public identity-cut study offline on retained calibration input. The repository input is `docs/calibration/LX1-B/public-input.json.gz`; its frozen reference is `docs/calibration/LX1-B/provenance.json`. |
| `--short-window-project-sensitivity <computed.fqproj> <sample-taxon-id> <public-sensitivity-directory> <fresh-outdir> [--no-fetch] [--series both or stored_gate or lowered_gate]` | Reattribute a byte-identical project copy. Missing lineage support remains unavailable with `--no-fetch`; otherwise missing lineages can be fetched separately. The default series is `both`. |
| `--short-window-sensitivity-figure <public-sensitivity-directory> <project-sensitivity-directory> <fresh-outdir> [--project-label <label>]` | Render the completed studies as SVG, PNG and PDF with CSV/JSON sources, fitted-guide provenance and geometry checks, without rerunning attribution. |

**Release status.** Version identities are 2.1.22 and approved SB7 is merged. The release-page text is a [reviewable draft](docs/RELEASE-PAGE-2.1.22-DRAFT.md). Full-suite and test-mode package results are recorded separately with their exact source commit and asset hashes; this release text does not claim validation of historical feature-ledger receipt freshness. Publication remains subject to Paulo's word (D181).

## 2.1.21 (staged, not published)

- **N-terminal modifications are no longer read as an asparagine.** PatternLab writes a modified peptide start as "n[mass]" before the first residue (and a modified end as "c[mass]" after the last). FamilyQuant read that "n" as the residue N, so many identified peptides with a modified start matched no protein exactly and reached their families through look-alike proteins instead of the proteins that contain them. The marker is now dropped in the one place sequences are cleaned; a real N or C residue and every other modification keep their meaning. Projects keep their stored numbers until you run **Quantify** again.
- **Mixed families resolved by the evidence.** When Apply grouping gave a row of your family list the number of an earlier family, that family could hold members the new proposal places elsewhere. A new command (FamilyQuant.Tests --resolve-panel-conflicts, on a copy of the project) reads the current proposal for each member: members already applied stay, a member placed in another row joins the family that holds that row, and members the rules leave outside your list move to a new locked family named after their proteins. A member the evidence cannot place, or one you moved by hand, is not moved but listed with its reason. One exception follows the domains: a member refused only because it also carries a domain another row lists stays in its family's row when the Pfam domains of every member support that row alone, and the refusal is recorded as overruled. It is one Undo step; a project with no conflict is left as it is.
- **Review and resolve sister families.** The sister audit (`--curation-sister-audit`) lists families outside every row of the family list that share a row's Pfam domain or a member's UniProt family. It gives the stored evidence, same-protein-type decision, reason for exclusion and shares where memberships agree with the quantified project. `--resolve-sister-families` applies the same-protein-type joins to a project copy in one Undo step. A row with no held family can take its largest compatible sister. A sister carrying a different UniProt family, or mixed UniProt family evidence, is not joined just because it shares a domain. Joined sisters do not become new evidence for a cascade; ambiguous and hand-moved cases stay for review.
- **Check your curation one protein at a time.** Curation leave-one-out (FamilyQuant.Tests --curation-leave-one-out, on a copy of a saved project) hides each protein's family, leaves its entry and isoforms out of the training, and asks the program to place it again with your recorded grouping options. It counts right, wrong, abstained and unscorable answers per family, marks a wrong answer that shares a Pfam domain with the right family, and, where the quantitation can be attributed to one protein, weights the answers by that protein's signal. It measures agreement with your stored curation, not biological truth.
- **Protein-unique against family-unique signal.** A new study (FamilyQuant.Tests --peptide-sharing, which writes a project copy) shows how much measured peptide signal belongs to a single protein and how much to a single family, with shared-between-family, unattributed, contaminant-only and assignment-conflict signal kept apart, per run with mean and SD. PSM only is the headline; PSM and de novo is a supplement, where a de novo peptide counts as protein-unique only if all its best-score homology hits fall in one protein. Stored in a project, the study appears in the CSV, workbook, Word report and the Families table of the HTML report. The CSV export writes its three study-constant provenance texts once in `peptide_sharing_provenance.csv`, beside `peptide_sharing.csv` (D164).
- **Compare with a published composition.** On Results, **Compare with a published composition...** stores a published percentage table with its citation in the project. You map each published row to one of your families; families present in both are rescaled to 100%, and the comparison gives the profile overlap (the sum of the smaller percentages), Spearman rho with its n and the difference for each family, in the HTML, Word, workbook and CSV. "traces" is kept as presence, never as zero, and published totals that are not 100 stay as printed. A publication figure (two references as donuts beside a dot plot) is exported as SVG, PNG and PDF at 85 or 175 mm, and every export first measures its own layout: labels that would collide stop the export with a geometry report naming them, so a published figure never hides a label. Family labels now sit inside their bands, near-zero markers clear the labels and long value titles lift when needed; the same geometry gate checks both widths without changing plotted values.
- **The withholding ladder.** A new check (FamilyQuant.Tests --withholding-ladder) asks how family attribution holds when the sample's own species is missing from the database. On a copy of a computed project it withholds the proteins of the sample's species, genus and subfamily (from UniProt taxonomy) from attribution only, attributes the same measured peptides again, and reports where each family's signal goes, how much the homology search brings back and how the composition moves, with tables, a workbook and publication figures. Each peptide is compared with itself, so ionization cancels; a new database search is not part of this check, and the output says so. It labels the rule set and the independent Rule A and Rule B scopes in each comparison, including the old rule, HR1 and HR1 plus the new resemblance rules. The leak-detail table names the peptide, its source and destination, the route and the matched window, so a leak can be followed back to its evidence.
- **Short peptides are no longer credited by resemblance.** Family attribution can credit a peptide to a protein that only resembles it. That now needs the peptide to be at least as long as the de novo minimum length you choose for Quantify (7 residues by default); a shorter peptide, identified or de novo, counts only for proteins that contain it exactly. One length governs every such match. This changes which family is credited, never the measured signal: a short peptide's signal stays in every total and is reported as unattributed when no protein contains it. It applies when you run **Quantify** again; a project computed earlier keeps its numbers when reopened.
- **Optional shared-domain check and calibrated short-window evidence.** Two independently scoped rules are available for homology-only credit. When enabled, Rule A makes a peptide shared between families when its aligned window lies at least 50% inside a Pfam domain carried by two or more curated families. Targets without recorded domain positions are counted; the domain rule does not guess their positions. Rule B requires window identity of at least **0.89 for aligned windows of 10 residues or fewer**; longer windows are unchanged by Rule B. The value was frozen from known answers on reviewed Swiss-Prot **2026_04** (error-free in-silico tryptic peptides, 7 to 25 residues and at most one missed cleavage), using the approved keyword-or-tissue scope and excluding genus **Bothrops**. Peptides were evaluated by genus withholding, with each distinct I/L peptide weighted once across its source genera. Selection used wrong/(same+wrong) among accepted homology-needed credits, at most 1%, with maximum same-family recovery. Exact I/L-folded containment is exempt. These rules change attribution, never the measured envelope, when you run **Quantify** again.
- **English display labels on a project copy.** `--set-display-labels` writes approved English labels into the family list's other-language names and selects those names for reports. The Curate families table and its selected-family heading now use the same display names and fallback as Results and reports. Choosing Name keeps the curation's annotation and description labels. Viewing or selecting a family leaves curation, evidence, memberships and stored quantitation unchanged.
- **Publication source data and a full label key.** Shared publication exports include the exact drawn values, native study snapshot, caption and abbreviation-to-full-name key. `--replot-publication-figure` redraws the saved scene from its source CSV without reopening a project or recalculating statistics.
- **Clearer publication figures.** The workflow's Curate, grouping and Quantify panels show their text without ellipses; protein-unique bars have centred labels and distinct residual colours; composition and withholding plots have clearer labels, axes and units; published-composition headers and donut labels align at both widths. Captions state their bases; the published-composition caption defines overlap as the sum of smaller rescaled family percentages. Every shown value stays traced to its native study, and the shared geometry checks still refuse collisions.
- **Composition and calibration figures.** `--composition-figure` exports stored family run means, sample SD, individual runs, CV tables and signal-closure tables. Optional companion study outputs have recorded file hashes and explicit reasons for unavailable values. `--calibration-figure` draws the retained Rule B calibration curves and recorded selected point. Both use the shared publication writer at 85 and 175 mm.
- **A workflow figure from the project.** `--workflow-figure` renders the project's own screens off screen and writes a publication figure with its source data.
- **Fetch and reuse domain positions.** `--fetch-domain-positions` fetches sequence-checked Pfam coordinates into a project copy for a chosen protein scope. `--reuse` carries matching positions and their original source records from an earlier project, then fetches the rest. Fetching positions no longer marks family grouping out of date when the grouping facts and memberships are unchanged. Studies that use domain positions still require current coordinates and can need recomputation.
- **Quantify opens with the project's recorded settings.** Input paths and analysis choices are restored when a project opens. An older record with a three-isotope setting and one-point rule opens the next Quantify at six and three; other recorded pairs keep their settings. Stored results stay as saved until Quantify runs again.
- **The Results sensitivity table from a saved project.** `--family-sensitivity` runs the Results screen's Calculate workflow on a computed project copy and exports its stored table. `--compare` uses a compatible saved computed project as a second variant. Both source projects remain unchanged.
- **Figure colours that read apart in print.** The first seven family colours now come from seven different hue families, checked on small swatches at print resolution and under simulated colour blindness, and every figure uses one text ink that stays readable on every fill.
- **Reliable provenance and cache replay.** Evidence-fetch resume keeps source and response retrieval timestamps aligned, and cached family attribution restores each recorded credit route. Native workbook validation follows the reviewed table layout.
- **Test fixes.** Checks that failed only on this machine's high-DPI screen, or lagged behind this release's own changes, are fixed, and the remaining machine limits are documented.

**For analysts.** Decisions D139 to D173 record the release choices. NT1 (D146) corrects terminal markers; HR1 (D150) records the de novo minimum length as the minimum for every homology credit. LX1 (D154) adds the shared-domain rule and the frozen 0.89 short-window identity rule, with provenance and cache separation. Their scopes are independent: `SharedDomainAttributionScope` (Rule A) accepts `Off`, `IdentifiedOnly` or `AllRoutes`, and `ShortWindowEvidenceScope` (Rule B) accepts `IdentifiedOnly` or `AllRoutes` in `compute.json`. Rule B defaults to IdentifiedOnly for identified-peptide rescue, including rescue after withholding (D160). The identified-only setting leaves de novo under its existing gates. Reopened projects retain their recorded scopes; an absent guard stays OFF, and a historical guard record without a scope keeps its original AllRoutes meaning. Benchmark and sensitivity outputs label both scopes. CF1 and D151 use the program's own family-move code, keep evidence facts current and record each move or overruled refusal. Published-composition comparisons use typed percentages and preserve doubtful rows, citations and mapping variants. Figures keep their stored family colours and common text ink. Stored studies retain their values until the appropriate recomputation. The operational commands below are checked against their Help/reference text; synthetic test commands remain in the test catalog.

Rule A: Off by default (D170); IdentifiedOnly and AllRoutes are recorded alternatives

This default applies to new computations. Stored projects keep their recorded scopes and saved results; Rule B remains IdentifiedOnly by default.

**Feature ledger and receipt skip (D155).** The 2.1.21 release-suite run explicitly **SKIPS freshness validation of the 1,950 historical ledger test receipts**. The older receipt register refers to archived execution artifacts and frozen source snapshots whose matching current evidence cannot be established as a complete set for this checkout. The release-suite output states which receipts were skipped and why. Structural ledger guards and functional tests still run. The 1,950 historical statuses are not a new count of proofs executed for 2.1.21; final suite and package results follow the integration gate.

**New analyst commands.** Prefix each invocation with `FamilyQuant.Tests.exe`. Inputs are never overwritten. These tools are not new automatic analyses on opening a project; see [the command catalog](docs/INDEX.md) and [the test-command inventory](docs/TEST-COMMANDS.md).

| Command | Help/reference behavior |
| --- | --- |
| `--resolve-panel-conflicts <project.fqproj> <fresh-outdir>` | Resolve conflicts on a project copy; write moves and undecided cases. |
| `--curation-sister-audit <project.fqproj> <fresh-outdir> [--shares <quantified.fqproj>]` | Read-only sister audit; optional stored quantitation is used only when membership agrees. |
| `--resolve-sister-families <project.fqproj> <fresh-outdir> [--shares <quantified.fqproj>]` | Apply sister joins on a project copy; keep the audit and move tables. |
| `--curation-leave-one-out <project.fqproj> <fresh-outdir>` | Check recorded curation on a byte-identical working copy. |
| `--peptide-sharing <project.fqproj> <fresh-outdir>` | Compute and store the study on a copy; write CSV with its provenance sidecar, workbook, HTML and Word. |
| `--peptide-sharing-figure <project-with-stored-study.fqproj> <fresh-outdir>` | Read-only SVG/PNG/PDF export of the stored study. |
| `--reference-comparison <project.fqproj> <reference.csv-or-tsv> <fresh-outdir>` | Add the published table to a copy; export comparisons, reports and checked publication figures. |
| `--withholding-ladder <project.fqproj> <taxon-id> <fresh-outdir> [--no-fetch] [--shared-domain-attribution-scope <scope>] [--short-window-evidence-scope <scope>]` | Run the ladder on a project copy, with stored or fetched lineages and labelled fallback behavior. `--shared-domain-attribution-scope` accepts `Off`, `IdentifiedOnly` or `AllRoutes`; `--short-window-evidence-scope` accepts `IdentifiedOnly` or `AllRoutes`. Omitted flags follow the recorded scopes, else the defaults. |
| `--nterm-measure <project.fqproj> <fresh-outdir>` | Read-only terminal-marker impact measurement from stored quantitation. |
| `--prepare-short-window-calibration <approved-request.json> <fresh-outdir>` | Prepare the approved reviewed public set with query, release, taxonomy and source counts. |
| `--rebuild-short-window-source <retained-input.json> <fresh-outdir>` | Replay public-source digestion and ambiguity filtering offline, with annotation aliases retained. |
| `--calibrate-short-window-evidence <known-answers.json> <fresh-outdir>` | Write both forms and both population curves; report selection without editing global defaults. |
| `--short-window-share-change <computed.fqproj> <fresh-outdir>` | Read-only HR1 versus frozen-Rule-B family-share comparison; any omitted unrelated legacy audit is explicit in an analysis copy. |
| `--set-display-labels <project.fqproj> <labels.csv> <fresh-outdir>` | Store approved other-language display labels on a project copy; leave evidence, memberships and numbers unchanged. |
| `--replot-publication-figure <source_data.csv> <fresh-basename> [dpi]` | Recreate publication graphics and their source sidecars from the exact saved scene; no project or study recomputation. |
| `--calibration-figure <calibration-directory-or-provenance.json> <new-output-directory>` | Plot retained Rule B curves and the recorded selection; no fetch or recalibration. |
| `--composition-figure <computed.fqproj> <fresh-outdir> [--pu1 <folder>] [--cf1-moves <moves.csv>] [--decoys <summary.txt>] [--top <N>]` | Read-only stored composition, closure and CV export; optional inputs are checked and hashed. |
| `--homology-rule-study <project.fqproj> <new-output-directory>` | Compare attribution rules on a project copy using stored measurements, with per-run shares and position-coverage provenance. |
| `--workflow-figure <project.fqproj> <fresh-outdir>` | Render the project's own workflow screens off screen, with publication source data. |
| `--fetch-domain-positions <project.fqproj> <fresh-outdir> [--scope <scope>] [--reuse <earlier.fqproj>]` | Fetch sequence-checked positions on a project copy; scope choices and list-file syntax are in the technical reference. Reuse keeps the original source records. |
| `--family-sensitivity <computed.fqproj> <fresh-outdir> [--compare <computed.fqproj>]` | Run the Results screen's sensitivity calculation or saved-project comparison on a copy; export the native table and retain both inputs. |

**Staging status.** Operational names match the command catalog at respin preparation `05696df7`. ENG-CUR, POS2, the figure polish and the new Rule A default are targeted for the RL13e respin. Its full suite and REV-B bundle review precede RL13f package checks; no final suite, package or publication result is claimed here. Publication remains subject to Paulo's word (D148, D152).

## 2.1.20 (published 2026-11-14)

- **Contaminants get their own row.** A family made only of contaminants (every target member marked with the contaminant_ prefix, such as bovine and porcine trypsin or keratins) is no longer ranked as a family: its signal goes to one "contaminants" row beside shared between families and unattributed, in the Results chart and pie, the HTML report (its diversity chart included) and the Word and workbook tables. A family that also holds other proteins stays a family, and no other value changes.
- **Save the curated families on their own.** File > Save families as (.fcf) writes the curated and grouped families, their evidence and your family list without any sample's quantitation, so the curated tool and the results project are separate files. File > Save keeps saving the results project (.fqproj).
- **From TIC to families on the Results screen.** A panel follows the recorded TIC down to the isotope envelopes measured, the PSM and de novo signal and the signal credited to families, with the PSM and de novo parts and the peptide and family counts; each line names its source.
- **One name per base.** The bases are now called PSM only, PSM and de novo, Isotope envelopes (measured), Isotope envelopes (measured and identified) and TIC, the same in Normalize to, the charts, the Signal recovery cards, Results and Help. Under TIC, the part outside the shown families is split into peptide signal outside them and signal not explained by PSM and de novo.
- **Log-log diversity chart.** The HTML report's abundance against database-protein diversity chart uses logarithmic axes; zero values sit on the axis floor with their own mark.

**Feature ledger.** 1,950 checks proved for 2.1.20. The 8 rows that pinned the old Export > Families save message, replaced on purpose by Save families as (.fcf), stay open to verify again, listed in [docs/LEDGER-REVERIFY-2.1.20.md](docs/LEDGER-REVERIFY-2.1.20.md); the 4 Families counter rows changed on purpose in 2.1.16 stay open as before.

## 2.1.19 (published 2026-11-14)

- **The report exports after Fetch UniProt families.** Fetching the UniProt families after Apply grouping no longer stops Export with "Family assignment evidence is missing or out of date": that download is used only by the Database gap estimate, and grouping never reads it. A project already saved in that state needs no new grouping: when the assignments look out of date, Export first computes the proposal again from the current evidence, and goes on when no protein would get another family; otherwise it says how many would.
- **Review grouping shows only tabs with something in them.** A tab under Show all options that has no row for your project is hidden and comes back as soon as it has one; Proteins, Panel links and Family checklist always stay.

**Feature ledger.** 1,958 checks proved for 2.1.19, as for 2.1.18; the 4 Families counter rows changed on purpose in 2.1.16 stay open to verify again, listed in [docs/LEDGER-REVERIFY-2.1.16.md](docs/LEDGER-REVERIFY-2.1.16.md).

## 2.1.18 (published 2026-11-13)

- **A family of your list keeps its members.** A row of your list that names a UniProt family (2.1.16) took only proteins whose own UniProt entry names that family, so unreviewed entries without a family annotation of their own stayed outside even when their domains and their reviewed neighbour put them in that row. Such a protein now joins the row when the row lists every one of its Pfam domains and is its best row; a protein whose own UniProt family is a different one is still kept out, and the scope words work as before. No question is added.
- **The report exports after you curate.** Moving proteins after Apply grouping (Edit selected proteins, a typed User ID, Group by keywords or Recluster by words) no longer stops the report with "Family assignment evidence is missing or out of date". The moved proteins keep their evidence with the reason "Moved by you" or "Regrouped by words" in the protein audit, Undo restores both, and a project whose list, database or evidence really changed still asks you to group again.
- **Your sheet is taken as written.** Pfam codes in your family list are accepted as you wrote them even before Fetch evidence; Import family list asks only about a cell that names a domain without its code. Any row can be un-confirmed later, in the import summary or in Family checklist (**Un-confirm matches**). The Columns page shows Notes, Decision and Subclass names only when your sheet has such a column, and says why Next is unavailable.
- **The grouping steps in working order.** The Grouping panel reads a Group by evidence (Import family list, Fetch evidence, Group by evidence), b Group by words (optional), then **Fetch UniProt families (optional)** and **Quantify** last. Fetch evidence already brings each protein's own UniProt family; Fetch UniProt families downloads their reviewed relatives for the Database gap estimate, which grouping does not need.
- **Family names in your language.** File > Export has **Family names**: Name or Other-language name. The HTML, Word and workbook reports and the Results chart use it; a family without an other-language name keeps its Name.
- **A pie chart.** The HTML report's family chart and the Results screen's Family chart offer **Pie**: one numbered slice per family shown, then other families, shared between families and unattributed, on all measured peptide-feature signal, summing to 100%. The bars and the ring keep their values.

**Feature ledger.** 1,958 checks proved for 2.1.18, as for 2.1.17; the 4 Families counter rows changed on purpose in 2.1.16 stay open to verify again, listed in [docs/LEDGER-REVERIFY-2.1.16.md](docs/LEDGER-REVERIFY-2.1.16.md).

## 2.1.17 (published 2026-11-11)

- **Review grouping fits a laptop screen.** "Where proteins go" opens to its three counts and their explanations and closes without leaving a gap; the two status lines under the scope stay readable; the Family checklist spans the window and shows its rows, with the reasons below. Projects, groupings and numbers are unchanged.

**Feature ledger.** 1,958 checks proved for 2.1.17, as for 2.1.16; the 4 Families counter rows changed on purpose in 2.1.16 stay open to verify again, listed in [docs/LEDGER-REVERIFY-2.1.16.md](docs/LEDGER-REVERIFY-2.1.16.md).

## 2.1.16 (published 2026-11-11)

- **Quantify no longer stops when a run has no de novo calls.** Since 2.1.14, Quantify warns when a RAW run has no calls in the chosen de novo source. That warning reached the window from the computing thread, and Windows stopped the computation with "The calling thread cannot access this object because a different thread owns it". Progress and warnings now always reach the window on its own thread; Build, Fetch evidence, Fetch UniProt families, Quantify and Export were all checked for the same fault.
- **Import family list is simpler.** "Save a template" is now **Use template**: an empty sheet with the program's columns and a **Subclasses** sheet, without the Notes and Decision columns or the colour legend. The program's own template imports as it is, Instructions sheet included. A sheet with the program's columns goes through three pages: file, columns, summary; other pages appear only when something needs your choice. Pfam codes you give are taken as given. **Accept** closes the window and **File > Save** keeps the list at once. "Try with the example" and the colour categories are gone; older sheets with Decision, Notes or colours still import.
- **A UniProt family column.** A row of your list can name its UniProt families. When rows share a Pfam domain, a row that names a UniProt family takes exactly that family's proteins, so two families with the same domain stay apart. Your Panel links choices are written into this column when you save the panel as a sheet, and a new project restores them without asking again.
- **Fewer Panel links questions.** When a protein matches several rows of your list, the row whose own Pfam list the protein covers most completely wins; only real ties are asked, and your choices always win. Apply grouping says how many choices it waits for and opens them in one click, and each Panel links row shows an example protein and its UniProt family.
- **Where every protein goes.** Review grouping shows three counts: proteins in a family of your list, in-scope proteins in no family of your list (they keep their sequence family and are measured together in it), and proteins outside the scope. The Family checklist gives every row of your list its state: proteins, a choice waiting in Panel links, no Pfam code, no protein in the scope, proteins that went to another row.
- **Clearer names and screens.** **Fetch family world** is now **Fetch UniProt families**, and its Help says what it fetches. Every tab under **Show all options** starts with a sentence saying what it is for. The selected protein details grow to show all their lines, the alignment says how many proteins are yours and how many are references, and the Families count names the filters that hide families. After **Build**, Curate families opens on the new file.

**Feature ledger.** 1,958 checks proved for 2.1.16; 4 rows of the Families counter, whose text changed on purpose in this release, are open to verify again after release, listed in [docs/LEDGER-REVERIFY-2.1.16.md](docs/LEDGER-REVERIFY-2.1.16.md).

## 2.1.15 (published 2026-11-10)

- **Every chart in the HTML report is drawn in the page.** The pictures pasted into 2.1.14's tabs are gone: Families, Signal recovery, Mass and isotopes, Database gap, Quality and Sensitivity now draw their charts in the page from the program's own numbers. Point, tap or use the keyboard to read an exact value and what it is a percentage of; every chart names its base, says when a value is a mean of runs or all runs pooled, and works in light and dark, on a phone and in print. The Word report keeps its pictures.
- **Every protein's coverage.** The Coverage tab lists every family, including those below the report threshold and Others, and every protein with placed peptides, with the same maps as the program.
- **The family ring follows Normalize to.** The ring, its centre and the selected-family card use the chosen base (PSM only, PSM and de novo, Detector envelopes or TIC) on a true 0 to 100% scale, with the part outside the shown families labelled.
- **Recovery explained again.** The Signal recovery tab has a new guide: what each of the four readings divides by, what the gaps between them can and cannot mean, pooled runs against run means, and percentage points against the relative increase.
- **Recovery by mass range.** The "percent of ion current by mass" chart becomes recovery by mass range: measured peptide envelope signal divided by the detector's envelope signal in each 500 Da range, in the program and in the HTML report. Projects quantified by an earlier version ask you to run **Quantify** again for this chart.
- **Plainer words.** Family names drop the database header fields (the full header shows on hover and in the family details). A "What the numbers mean" panel defines the reference totals and the peptide feature (one peptide at one charge in one elution peak, counted once). Each chart names its base once, and the Compare family measures chart follows Normalize to with readable labels. A project without families says to curate families and run Quantify, instead of asking for a newer version.

**Feature ledger.** 1,962 checks proved for 2.1.15; 28 rows changed on purpose by this release are open to verify again after release, listed in [docs/LEDGER-REVERIFY-2.1.15.md](docs/LEDGER-REVERIFY-2.1.15.md).

## 2.1.14 (published 2026-11-09)

- **Each peptide counts once.** The family contribution chart credits a peptide to at most one family: shared peptides sit in their own bar beside unattributed signal, and the bars add up to 100%. The "count in every family" choice is gone; family-unique and split remain. A project saved with "every family" opens with family-unique and says so once.
- **De novo peptides use their measured envelope.** The per-interval multiplier that scaled a de novo peptide's M+0 by a ratio learned from identified peptides is gone; de novo peptides are measured like identified ones. On a three-run test project, recovery of the TIC rose by about 7 points per run, while the family shares of credited signal moved by less than half a point. Results computed by an earlier version ask you to run **Quantify** again.
- **Everything in the HTML report.** The report opens in tabs (Families, Signal recovery, Mass and isotopes, Coverage, Database gap, Quality, Sensitivity), with every Results figure inside and a plain legend under each. A **Normalize to** choice at the top redraws the family ranking and the family contribution chart as a percentage of PSM only, PSM and de novo, Detector envelopes or TIC. **Spread** explains itself, and the bars say they are the mean of the runs.
- **A simpler program.** **Review grouping** opens in a Simple view with the essentials, and **Show all options** opens the rest. Results shows one family chart in percent of all peptide features, with its Top N choice right above it. All exports are in one window, **File > Export**; Screen figures (PNG) and the Presentation evidence pack are gone, since the figures live in the HTML report.
- **Smaller fixes.** The recovery chart shows M+0 and the measured envelope with the real isotope range. Quantify warns when a run has no de novo calls. New projects start at isotope ceiling 6. **Import family list** appears as an optional first step of the guided order.

**Feature ledger.** 1,990 checks proved for 2.1.14; 110 rows retired by Paulo's decisions of 9 November; 146 rows changed on purpose by this release are open to verify again after release, listed in [docs/LEDGER-REVERIFY-2.1.14.md](docs/LEDGER-REVERIFY-2.1.14.md).

## 2.1.13 (published 2026-11-09)

- **Read database and scope works while UniProt's bulk downloads are down.** It now uses the keyword categories that **Fetch evidence** already saved in the project, and reads UniProt's keyword list only for keywords without one, page by page. Species lineages are read page by page too. On 9 November 2026 UniProt's bulk keyword and taxonomy downloads failed for hours (HTTP 502) while its page-by-page searches worked, and 2.1.12 stopped with "UniProt refused the keyword vocabulary".
- **The Scope box is always visible.** In **Review grouping > Evidence**, the Scope box and **Update proposal** sit directly under **Database and scope** and no longer scroll out of sight. In 2.1.12, at the window's normal size, the tables below left room only for the section title.

## 2.1.12 (published 2026-11-08)

- **AI Help.** **Help > Ask AI Help** (Ctrl+H, from any FamilyQuant window) answers questions about FamilyQuant. It sends your question, what the program shows (version, screen, project, last error and the last lines of the log) and, only when you tick it, a picture of the window to Claude with your own Anthropic key, the same key as the AI draft. For technical questions it reads the FamilyQuant source code on GitHub and names the files and lines it used. **What AI Help sends** shows the text before you ask.
- **GitHub's limits.** GitHub allows 10 code searches a minute and 5,000 file reads an hour for all FamilyQuant users together. When a limit is reached, AI Help says so and when reading resumes.
- **Report this as a bug.** From AI Help, **Report this as a bug...** opens an editable report, then a new issue on the FamilyQuant releases page on GitHub with the full report on the clipboard and the picture saved for you to drag in. You submit it from your own GitHub account; issues there are public.
- **AI assistant key.** The key window says the same key is used by AI Help.

**Feature ledger.** 2,225 checks proved for 2.1.12; 3,235 remain open to verify again after release, listed in [docs/LEDGER-REVERIFY-2.1.11.md](docs/LEDGER-REVERIFY-2.1.11.md).

## 2.1.11 (published 2026-11-07)

- **Import a whole workbook.** **File > Import family list** opens **Review your workbook**, bringing the family list, columns, sheet roles, colours, decisions, Pfam matches, subclass proposals and source notes together. Open a section to change its choices, then press **Accept and import** to keep the reviewed list in one undoable step. Nothing changes in the project before that press. <!-- Z16a1 Z16a3 Z16a9 Z16a9a -->
- **Use your workbook's legend.** The workbook map lists every sheet and lets you change its role. Confirming the current family sheet keeps your reviewed choices; choosing another asks before clearing them. Colour names and decision meanings come from the legend. Required choices need your decision before import; optional findings stay listed and do not block it. A clear explanation appears when no Decision column is chosen. <!-- Z16a1 Z16a2 Z16a3 Z16a3c Z16a9 Z16a11 Z16a11b Z12p2f3 -->
- **Review subclass rules and keep source notes.** Inspect the original subclass rows, choose the family and review which recognized Pfam domains are required or absent. Overlapping definitions are named before import so you can review them. Edit or leave out a proposal before accepting it. Unmatched expected subclass names and other text the program cannot interpret stay as notes. Source notes survive Save and reopen and are listed in the editor and report Methods. <!-- Z16a5 Z16a6 Z16a9b Z16a10 Z16a12 Z16a12b Z12p5y1 -->
- **Clearer import screens and guide.** Special rows show their full source messages and the fields for each action. Duplicate abbreviations offer a proposed rename. Review tables and controls fit smaller windows; required choices are distinct from optional findings, and cell tooltips explain the column and its value, including blank cells. Workbook messages use plain words and point to the named review section. Try the example, save a template, or use **F1** or **Help** for the illustrated workbook guide. <!-- Z12p2ea Z12p2eb Z12p2eb2 Z12p2ec Z12p2ed Z16a8 Z16a13 Z12p2f1 Z12p2f2 Z12p2f3 Z12p5y2 -->
- **Family checklist and choices by hand.** **Family checklist** shows matching proteins and explains why any remain outside the proposal. **Add to scope** previews a keyword's effect before **Update proposal**. **Add to family** records explicit choices as **Added by hand**, with an optional note. Families added by hand are displayed by name. Matching labels alone does not move proteins. <!-- Z12p5g Z12p5g2 Z12p5h Z12k5c Z12p5y2 -->
- **Review evidence matches.** Each suggestion shows how many database proteins it covers. Pfam accessions written in a family row come first, ticked and marked **from your sheet**; you can edit or untick them. A broad match asks an extra counted question before confirmation. <!-- Z12p5a1b Z12p5i Z12p5i2 Z16a4 -->
- **Fetch a reference panel for your scope.** Set the scope before fetching, and use **Fetch missing panel** after widening it. **Full panel** remains available and is used automatically for a broad scope. Older projects keep their full stored panel until you explicitly fetch again. <!-- Z15a1 Z15a2 Z15a3 Z15a3b Z15a4 Z15a5 Z15a6 -->
- **Large projects and smaller saves.** Curation reads, writes and copies use streams instead of one large text string. Compact storage keeps repeated evidence and grouping records once. Match preparation runs in the background with Cancel available. On the reviewed 1.08 GB synthetic proof, import peak memory fell from 6.66 GB to 2.31 GB, about 65% lower. A separate report-export check reduced peak memory from 8.95 GB to 6.74 GB, 24.7% lower, with unchanged reports for the same input. <!-- Z12p5f0 Z12p5f1 Z12p5f2a Z12p5f2b Z12p5f2c Z12p5f2d Z12p5f3 Z12p5f4 Z12p5f6 Z12p5f8 Z12p5f9 Z12p5j Z15b1 Z15b2 Z15b3 Z15b4 Z15b5 -->
- **Readable tables and helpful controls.** Table text stays readable after controls are re-enabled or the theme changes, including in dark mode. Tooltips explain actions and column headers, including why an action is unavailable and what it changes. <!-- Z16a15 Z12q3b Z12q6 Z12q7a Z12q7b Z12q7c Z12q7d Z12q8b Z12q9 -->
- **Clear next actions for older projects.** Messages explain when grouping, family locks, Quantify or Sensitivity need attention before report export. If every proposed family is locked, one undoable action can unlock the evidence families. After applying panel grouping, a reminder says to run **Quantify** again before **Export report**. <!-- Z12p5l Z12p5y2 -->

**Recomputing an older project.** On the checked project originally saved by 2.1.0, recomputing kept identified rows unchanged. De novo rows can differ because **PatternLab wins conflicting precursors**, on by default since 2.1.8, removes calls that conflict with a database identification for the same scan and precursor. Newly run Quantify credits a de novo peptide to targets tied at its best match score; earlier quantitation could credit every target above the identity threshold. On one checked project, the resulting family-share changes were at most about 0.1 percentage points. <!-- Z12p5k -->

**File compatibility.** FamilyQuant 2.1.11 opens older projects and `.fcf` files. Saving a project upgrades it to project version 3 with curation format 2; `.fcf` saves also use format 2. Opening these new saves requires 2.1.11. Version 2.1.10 refuses a version-3 project with "Update FamilyQuant to open it". The FamilyQuant 1.5 export has been removed. <!-- Z15b1 Z15b7 -->

**Feature ledger.** 2,220 checks proved for 2.1.11; 3,240 remain open to verify again after release, listed in [docs/LEDGER-REVERIFY-2.1.11.md](docs/LEDGER-REVERIFY-2.1.11.md). <!-- Z17a10 Z17a11 -->

## 2.1.10 (release candidate)

- **Group by evidence stays open.** The progress card layout has been fixed.
  Errors in the review window are shown and logged.
- **Error reports.** If an unexpected error forces FamilyQuant to close, it first
  saves a report in its logs folder and says where. Errors in background work are
  recorded in the same folder without closing the program. Use **Help > Open
  error logs folder** to open the folder.

## 2.1.9 (release candidate, not published)

- **Read database and scope.** UniProt taxonomy lookups use batched queries for
  the species in the database. HTTP 429 replies respect the server's Retry-After
  wait, and completed lineages are kept for a retry.
- **Added to the open project.** Evidence messages say what was added and remind
  you to use **File > Save** to keep it.
- **Precise Reconcile Help.** De novo Help describes Reconcile's direct
  precursor m/z match within 20 ppm.
- **Neutral figure captions.** Exported presentation figures use neutral
  caption text.
- **Shorter cache names.** Evidence resume cache files use shorter names to
  reduce path length.

## 2.1.8 (release candidate, not published)

- **Home with five steps.** Follow Build families, Curate families, Quantify,
  Results and optional De novo review in order. Curate families keeps Group by
  evidence and Group by words together. The sidebar and Help use the same names;
  extra analysis commands are under **Tools**.
- **Clearer family tables.** Both grids have aligned headers and their own
  titles. **All proteins** sits above the protein grid, family numbers are
  centred, and **USearch ID** is shown by default. A saved column choice still
  takes precedence.
- **PatternLab wins conflicting precursors.** The new Quantify option starts ON.
  The top-XCorr PatternLab claim with an available sequence wins when a de novo
  call gives a different sequence for the same scan and precursor. Comparison
  removes PTMs and treats I = L. The choice is stored with the computation and
  listed in report Methods; existing stored results change only after Compute.
- **De novo in FamilyQuant.** A dedicated Help page explains inputs, duplicate
  credit, XICs, family homology and why De novo review is optional.

## 2.1.7 (release candidate, not published)

- **Keep downloaded evidence.** Fetch evidence keeps the protein evidence when
  the reference panel cannot finish. It names any family UniProt refuses and
  marks the panel incomplete; steps that need a complete panel do not use it as
  complete. Use **Retry panel** on the Families screen to finish the panel.
- **Retry and resume.** Fetch evidence waits and retries when UniProt is busy.
  A later fetch resumes from the last finished batch for the same query and
  UniProt release.
- **Updates reopen the app.** **Help > Install update** reopens FamilyQuant after
  a successful update and shows its updated version once.
- **Setup compares versions.** An older Setup offers **Open FamilyQuant** for
  the installed version. Installing its older version needs confirmation;
  silent setup refuses a downgrade. The same version offers **Open FamilyQuant**
  and **Repair**. Setup has its own download-badge icon.
- **Close a project.** **File > Close project** offers the usual Save, Discard
  or Cancel choice and returns to Home when the project closes.

## 2.1.6 (release candidate, not published)

- **A clean Recent projects list.** Files that are unavailable are hidden from
  the list. They appear again when the files are reachable.
- **Remove an entry.** Right-click and choose **Remove from recent projects**,
  use the small **x** on an entry, or select it and press **Delete**. These actions
  remove only the list entry and never touch the project file.

## 2.1.5 (release candidate, not published)

- **A guided Families screen.** The Grouping panel shows the steps in order:
  Fetch evidence, Group by evidence, Fetch family world and Compute full XIC.
  It highlights the next step and shows each step's status.
- **Help with missing evidence.** Group by evidence offers to download evidence
  first when the project has none. Review grouping explains why it cannot
  suggest a scope.
- **Counted grouping progress.** The Read grouping task screen counts the taxa
  it asks UniProt about.

## 2.1.4 (release candidate, not published)

- **Database entries in the dot plot.** The interactive report's dot plot can
  show each family's database entries on X, Y or Size. When the project has these
  counts, it opens with database entries against mean ion current share.
- **Existing projects.** Use **File > Export report** to show the new axis in an
  existing project's interactive report, with no Compute needed. Stored and
  printed numbers are unchanged.

## 2.1.3 (release candidate, not published)

- **A Windows installer.** Install FamilyQuant for your Windows user account,
  without administrator access. The installer adds a Start menu shortcut; remove
  it through Windows Apps & features. Upgrades replace the program in place while
  keeping your projects and application data.
- **An unsigned installer.** Windows may show "Windows protected your PC".
  Choose **More info > Run anyway** to continue with the installer.
- **Updates when you start.** Each start checks for a newer version in the
  background. A non-blocking notice offers one click to install it. You can also
  use **Help > Install update**, or turn start-up checks off in settings.
- **The zip is still available.** People who prefer to extract and run the
  portable package can continue to use the zip download.

## 2.1.2 (release candidate, not published)

- **An interactive HTML report.** File > Export report now writes `report.html`
  beside the Word report and its supplement, from the same stored results. Explore
  composition and subclasses, compare runs, and open family cards for coverage,
  credited signal and the Database gap. Pop-ups show exact values.
- **Offline viewing.** Open the self-contained page offline in any modern browser.
  It includes light and dark themes, phone layouts and a print view. The Word
  report is unchanged.
- **Existing projects.** A project computed with 2.1.1 gets the page on its
  next Export report, with no Compute needed.

## 2.1.1 (release candidate, not published)

The program, report and deployment profile identify this version as 2.1.1.0.
This candidate awaits the release gate and packaged report export.

- **Faster Compute.** A new search engine reduced Compute from about 600 seconds
  to about 80 seconds on the same full-run project and machine, with lower peak
  memory use. The search change preserved the stored scientific results byte for
  byte; timings on other projects depend on their inputs and machine.
- **One headline total per panel family.** When your panel groups several families,
  the headline and composition figures now use their combined panel-family total.
  A peptide shared within that panel family is credited once. The supplement keeps
  the original family-level results as well.
- **More precise number checks.** The report's number check uses the family, run or
  option named beside a number to find its source cell. If several unrelated cells
  have the same value and the subject cannot resolve them, it reports an ambiguous
  match rather than citing the first equal cell.
- **Homology science options.** Score tier is on by default: it credits a de novo
  peptide only to proteins tied at its best score. Some family shares can therefore
  move slightly after Compute. The per-length and tag gates are available but off
  by default.
- **More release checks.** Additional automated checks now run before release,
  including family-panel behavior, analysis options and report exports.

**Projects computed with 2.1.0.** Opening a saved project keeps its stored results
and report values until you run Compute; opening alone does not apply the new
best-score rule. When you compute in 2.1.1, de novo family credit uses the best
protein-score tier and a separate cache entry, while identified-peptide rules stay
the same.

## 2.1.0 (release candidate, not published)

This candidate includes the accepted family analysis and reporting work for 2.1.0.
Publication waits for the full release gate and the final project export. The program,
report and deployment profile identify this version as 2.1.0.0.

- **Your own family panel.** Import a spreadsheet by choosing its columns and mapping each
  decision to Quantify, Report under others, Not a family or Merge into another family.
  Edit the panel, save a reusable spreadsheet template, and keep names, domain lists,
  subclass rules, literature text, notes and sources in the project. Pfam checking lists
  accession/name mismatches and reports when an online check is unavailable.
- **Families by evidence, with confirmation.** Source families and domain combinations
  are linked to your panel from reviewed evidence. Ambiguous links are shown for you to
  confirm once and save with an explanatory note. Accompanying domains distinguish shared
  domains. Proteins without qualifying evidence remain outside the panel families. Apply
  is one undoable change; the audit records each protein's evidence and reason.
- **Subclasses and unresolved signal.** Define subclasses with required and absent domains
  or source subfamily text. Eligible reviewed-reference evidence can carry a subclass to
  another protein. Peptides reach the deepest level they distinguish; unresolved signal
  stays labelled within its family.
- **Run statistics and panel-family totals.** Family shares are available for each run,
  with mean, standard deviation and coefficient of variation. Protein counts show a
  labelled greedy database-protein estimate and support from proteins' own peptides.
  Panel-family briefs and exports use stored totals for effective panel families, including
  merged groups; candidate keys are combined before shared-peptide credit. The existing
  headline and source-group studies retain their stated units. Abundance and database-protein
  diversity stay separate, with the estimate and denominator printed beside the share.
- **Composition and coverage figures.** Family and subclass charts, a family/subclass ring,
  abundance against protein diversity, signal-source comparisons and protein coverage maps
  use stored results. Captions explain the figures and include values from those results.
  Large figure exports are bounded or paged, with detail data retained when a figure is capped.
- **A Word report and its supplement.** File > Export report lets you choose sections and
  figures and saves those choices. The companion `<report>_supplement.xlsx` retains detailed
  protein, peptide, run and audit tables, plus printed inputs and settings. Long list values
  move to item sheets linked to their original row, while the original cell gives the item
  count and sheet reference. Word tables fit their headers and keep rows and their
  captions together. Native table cells and scientific values are retained.
- **A program-written Summary of findings.** Fixed templates report values, counts, ranks,
  ranges and available comparisons from stored studies. Statements appear only when their
  data exist. The supplement holds the numbers used by the summary. The program supplies
  this section without an AI service.
- **Saved report details and methods.** Title, authors, sample description, workflow,
  database kind and written interpretation are saved with the project. Input names, hashes
  and recorded search settings supply the methods. The report prints the running version.
  A saved reporting threshold, initially 0.1%, drives the same Others membership in tables
  and family briefs; the detailed list remains in the supplement.
- **Numbers that can be traced.** A command checks numeric text in the Word file against
  companion CSV/workbook cells and lists unmatched values with their context. Family-rule
  leave-one-out measurements and reasoned differences from a prior grouping can also be
  exported. File > Export > Interpretation input (Markdown) writes report details, the
  panel, stored results and methods as one plain file for an assistant of your choice.
- **Optional AI drafts under your control.** Help > AI assistant key lets you add, test,
  replace or remove your Anthropic key, protected for your Windows user. You can import a
  key file beside a project. Draft interpretation with AI shows the input before a request,
  checks returned numbers and requires your review before adding a labelled draft to Report
  details. Its preview matches the Interpretation input export, and number checks read
  the exported table cells. The key is kept outside saved projects and reports.
- **Progress and reusable search results.** Compute and project opening show counted phases,
  live elapsed clocks and cancellation, with timestamped operation logs. Report export
  names the current section, figure or sheet and its counts. Matching stored inputs and
  search settings allow attribution and source census results to be reused. Compute also
  reuses its current attribution for the family-world pass instead of repeating the search.
  Online evidence requests are batched for larger reference sets, retaining provenance.
- **Saving larger projects.** Curation JSON is streamed through saving and saved-file
  checks, reducing memory use while retaining its existing format.
- **Fixes found during real-data work.** Compute caches and spectrum exports use a per-user
  folder. The de novo picker recognizes files in the selected folder. Family-world quality
  rows explain when credited signal is too small for a rate. New report/audit protein names
  omit the header's organism tail. Export becomes available when attribution finishes;
  report-thread handling and diagnostic messages cover full-project exports. A completed
  study shows zero with "no peptide observed" when no peptide reaches a family; an unavailable
  result retains its reason. Help
  explains the panel-to-report workflow, scope phrases, progress, cached reopening and link notes.

## 2.0 development update (not published)

FamilyQuant 2.0 continues as a separate installation beside 1.5. Release acceptance remains
with the roadmap's science, preservation and deployment gates; these notes do not announce
a published final release.

- **A separated engine and desktop application.** Clustering, evidence, quantitation, homology,
  de novo readers and project formats live behind headless, cancellable operation boundaries.
  Existing file and override seams remain available.
- **Rebuilt family work.** Curation and family inspection retain editable IDs, locks, grouping,
  annotations, copy/export and undo through tested view models and operation services.
  The File-first shell, shared busy handling and saved-file checks keep one project bundle.
- **Quantitation stays explicit.** Source-native PEAKS/DeepNovo filters remain distinct; the
  primary envelope estimate, M+0 sensitivity and unadjusted diagnostics retain separate labels.
  Shared-family membership and attribution provenance survive saving and export.
- **Evidence stays reviewable.** Scope, direct source labels, reviewed-neighbour measurements,
  domain compatibility, flags and user choices remain separate. An unannotated assignment
  requires a qualifying in-scope reviewed neighbour and compatible observed domains.
- **Compatibility and dependencies.** Old projects remain readable, old-compatible FCF export
  is retained, unused JSON/theme packages were removed, and the bundled USEARCH source/hash
  is recorded with real-data parity evidence.
- **Measured clustering diagnostics.** D14 preserves existing clustering defaults and avoids
  automatic merging from shared peptides or an automatic reviewed-family veto. The diagnostic
  records the counterfactual measurements. D15 uses one exact contaminant-prefix rule, with
  one exact decoy unwrap. See [the measured candidates](docs/IMPROVEMENTS.md).

The family-world work remains subject to its own gate and result-stage acceptance. A green
build, a stored-project golden check or declaration receipts alone do not establish fresh
RAW reproduction, universal accuracy or completion of the feature ledger. The protected
presentation and its frozen producers retain their separate acceptance boundary.

## 2.0 preview 1 (pending publish)

FamilyQuant 2.0 is a new program that installs beside 1.5, with its own install address and data folder. 1.5 stays
installed and untouched, and 2.0 opens its files.

- **Group by evidence.** Each protein is placed in a family from UniProt annotation, its nearest reviewed protein and
  its domains, never from the words of its name. Each one gets a family or none, with a tier and a reason, and the
  recipe is stored so the result can be reproduced. Against the 224 reviewed venom metalloproteinases on the Viperidae
  file, the evidence route took 224 and no other reviewed protein; the words route took 213 and 12 others.
- **A review window.** Families with ticks, proteins with reasons and flags, domain-architecture splits, motifs and a
  left-out list. Nothing changes until Create, and one Undo reverses it.
- **Checks you can read.** Leave-one-out validation, a check of the file after every save, and audit and left-out CSV
  files from the program.
- **A new look.** Dark by default, light in View. File menu first, a navigation rail, one quiet status bar, and rebuilt
  Build, Quantify, Results, De novo and secondary screens. New logo.
- **One Save.** `.fqproj` is the file. `.fcf` still opens and stays as an export.
- **Retired from the De novo screen:** Extract areas and Partition ion current. 1.5 keeps them. The homology CSV moved
  to Results.

Not in this preview: the rebuilt curation screen and family view, an `.fcf` export that 1.5 can open, and the proof that
every function of 1.5 is kept. Those arrive before the final release.

## 1.5.0.0 (pending publish)

This release makes PEAKS de novo-only and DeepNovo first-class, source-aware evidence and makes the
venom-family analysis reproducible from a saved FamilyQuant project plus its generated evidence pack.

- **PEAKS and DeepNovo keep their own score semantics.** PEAKS is filtered by `ALC (%)`; DeepNovo is
  filtered by `SCORE (%)`. Each caller must also meet the configured peptide-length and consecutive
  local-confidence rules. The two score scales are stored, displayed, and plotted separately; an equal
  numeric value is not treated as equal confidence or as a calibrated de novo FDR.
- **One precursor-level evidence table.** After full XIC, FamilyQuant writes and can display a table with
  acquisition file, MS2 scan, PEAKS sequence/score, DeepNovo sequence/score, PatternLab sequence/XCorr,
  quantitation, clean sequences, charge/m/z, RAW diagnostics, candidate counts, filter status, family,
  TIC, credit state, and join diagnostics. Annotated sequences remain intact for audit while PTM-cleaned
  residue sequences drive the explicit equality fields. Many-to-many family mapping remains explicit:
  legacy `FamilyUserId` is populated only for exactly one family, `FamilyUserIds` stores every ID as a
  semicolon-delimited list, and `FamilyAssignments`/legacy `FamilyAssignment` carry every full label.
  FamilyQuant never chooses an arbitrary first family. `FamilyMappingMinimumIdentity` records the
  homology threshold used for the row, while `FamilyMappingStatus` distinguishes mapping-not-run,
  unusable-curation, mapped, and run-but-unattributed rows; an empty family list is therefore never
  interpreted without its mapping status.
- **Same scan no longer means same precursor by assumption.** Comparisons start with normalized file and
  scan, then require equal source-reported charge and a non-chaining 20-ppm precursor-m/z cluster. A scan
  can therefore carry several incompatible precursor hypotheses without creating a false sequence
  disagreement. RAW-selected charge and m/z are retained as diagnostics rather than silently replacing
  a caller's reported hypothesis.
- **Deterministic, source-aware union.** Compatible PEAKS/DeepNovo observations receive one XIC. Caller
  priority chooses the primary sequence without comparing unlike score scales, while every source claim
  remains available for Venn, family-source, and audit exports.
- **Program-native paper/talk evidence.** The evidence pack now includes exact plot CSVs and 1920x1080
  PNGs for the source-filter funnels and Venn regions, accepted-call score agreement, family source
  sequence counts, database-search concordance, identification consolidation, and assigned-signal
  diagnostics. The same studies are persisted in the `.fqproj` and can be reopened through the UI.
  The spectrum comparison table is the master table for scan-, source-, and precursor-quant plots;
  identity, reference-model, and family-sensitivity figures use their own dedicated exported tables.
  The saved project and evidence-pack exporter regenerate the complete figure set, no single CSV is
  claimed to contain every analysis.
- **Scientifically explicit assigned signal.** Observed search-engine envelope and the de novo
  identified-reference envelope estimate are reported separately. The de novo term is a mass-bin model
  with cross-validation and sensitivity diagnostics, not a directly observed full envelope, calibrated
  identification accuracy, or confidence interval. Unadjusted isotope-window totals remain diagnostic.
- **Scalable project persistence.** Project format 2 stores the large spectrum-comparison table in its
  own compressed streaming entry instead of embedding hundreds of megabytes of JSON in `manifest.json`.
  Version-1 projects remain readable.
- **Release hardening.** Missing RAW trailer charge metadata no longer prevents available precursor-m/z
  diagnostics from loading; accepted-call charts derive their axes from the configured/data range; and
  filter membership includes the local-confidence evidence that actually determines acceptance.
- **Compute refuses a RAW folder that matches no run.** Runs are paired by file name, so an acquisition
  renamed on the way (for example `..._01-003.raw` for run `..._01`) paired with nothing, and Compute
  used to report success with zero rows, replacing the project's quantitation. It now stops before
  opening any file, keeps the existing quantitation, lists the `.raw` names and the run names of the
  identifications and de novo calls, and suggests the rename. When only some runs pair, the computation
  proceeds and the status names every run and RAW it left out.
- **Divide and Conquer and the identity scan name the families that mix target and decoy.** With the
  exhaustive clustering, one short peptide can hold the floor up on its own: on the Bothrops jararaca
  database the search answers 73%, and the only family mixing at 72% is the 11-residue
  bradykinin-potentiating peptides, which are nearly palindromic and align to their own reversed decoys.
  The answer now says so, and the scan report lists the mixed families at every identity, each with its
  length.
- **Batch edit of selected rows.** "Apply to selected rows" in Layer 1 gives every selected row one User
  ID and/or one annotation at once (Ctrl+click, Shift+click or Ctrl+A to select), so joining proteins,
  splitting some out of a family, or gathering the cellular proteins into one family labelled "cellular
  proteins" is a single action. It locks the families it changes like a hand edit, and one Undo reverses
  it, annotations included.
- **Several terms in Search, phrases in Super Cluster.** The Search box takes comma-separated
  alternatives: "metalloprotease, SVMP" shows the rows carrying either (it used to look for that whole
  text and list nothing), and a scoped recluster follows every term. A Super Cluster keyword in quotes is
  a phrase matched as consecutive words of the description: "ribosomal subunit", "ribosomal protein"
  with "match any word" gathers either, and a common word such as "protein" counts inside a phrase.
  Unquoted keywords and a single search term behave exactly as before.
- **Create Super Cluster shows what will happen first, protein by protein.** A preview opens and nothing changes
  until you press Create. Keywords find the families; every protein of those families is listed with a tick, its
  Locus, its description as the database has it, its domains, its family, and how many of that family carry a
  keyword. You no longer have to guess how a protein is named: the ADAM proteins are called "Disintegrin and
  metalloproteinase domain-containing protein", so the word ADAM finds nothing, and the preview says so and they
  are there on the list. Keywords, exclude words and the match choice can be edited there, and everything follows
  as you type. If the Search box hides families that match, one tick brings them in, and families it shows without
  a keyword are counted. What you settled stays in the boxes, Undo reverses it in one step, and the message that
  used to follow the merge is gone because the preview already said it.
- **A protein can stay behind without its family.** A protein with none of your words is in red, first on the list:
  it came with another protein of its family, as a venom disintegrin comes with a metalloproteinase. Untick it and
  it stays in its family while the rest joins. "Untick the red ones", "Tick all", "Untick selected" and "Tick
  selected" act on many at once. The exclude words work the same way now: they keep out the proteins carrying the
  word, not their whole family, which on a Viperidae database raised the SVMPs kept from 644 to 655 of 657. Part of a
  family that joins moves to a new family number, and what stays keeps the old one. That new family is locked, so a
  Recluster by Words cannot put back what you left out, and a note warns when an annotation stays behind on a family
  that gave only part.
- **Pfam domains.** Fetch Domains asks UniProt once for each protein's Pfam domains and saving keeps them in the
  file with the UniProt release, so the answer does not change afterwards and needs no internet. They fill a new
  Domains column, the Search box finds them, and Keep domains in the preview unticks the proteins with none of the
  domains you name, whatever those proteins are called. On a Viperidae database of 31,777 entries the fetch took
  85 seconds. Entries UniProt no longer has are counted and left as they were. A protein with no domains stays ticked if
  it carries a keyword, because the short disintegrins and many
  fragments are too short for Pfam. Domains do not separate everything: most ADAMs have the same ones as a P-III SVMP.
- **Copy from the tables.** In the preview and the Data Browser a right-click copies the UniProt code (P31982
  from sp|P31982|VM2I_CROCC) or the description, or opens the UniProt page. Every selected row gets one line,
  an empty one where there is nothing to copy, so a paste beside another column stays aligned. Ctrl+C copies
  the column you clicked instead of the whole row, or the whole row after a click on a row number, and now says
  so when another program is holding the clipboard.
- **The Exclude Words boxes accept commas.** Both boxes split on spaces only, so "inhibitor, matrix, ATP"
  reached the matcher as "inhibitor," and "matrix," and only the last word excluded anything, with no
  warning: a Super Cluster then gathered the very families it was told to leave out. Commas and semicolons
  now separate words, as they do in the keyword box. In the Super Cluster boxes a word may also be hyphenated
  or a quoted phrase ("domain-containing"), punctuation around a word no longer hides it ("(Fragment)" counts
  as fragment), and an exclude word such as "protein" counts. Matching stays on whole words of the description
  before OS=, because "adam" as a fragment would also remove adamalysin, a venom metalloproteinase.
- **Families are named by your annotation, or by their most common protein name.** The name a family
  carries in the Full XIC composition CSV, the Analytics chart, the evidence pack, the spectrum table, the
  de novo family table and the lock list used to be the description of its first protein. It is now
  its User Annotation when you typed one (so "cellular proteins" reaches the composition), otherwise the
  protein name most of its members share ("OS=" and "(Fragment)" ignored).
- **Short tooltips that wrap.** Every tooltip is rewritten to one or two plain sentences (about a third of
  the old text), and a long one wraps at a readable width instead of running off the screen. The full
  explanations stay in Help.
- **The title bar shows the installed version.** It showed the build's assembly version (1.5.0.0) on an
  installed 1.5.0.2; it now shows the ClickOnce version that was deployed, all four parts, and so do the
  project manifest and the Compute window.
- **Compute leads with the share of the TIC explained.** The summary after Compute / update full XIC now
  starts with, per run, the share of the TIC the identified peptides explain (plus the de novo estimate
  and the total when de novo was included). The resolved isotope-series diagnostic (about 60% on the
  jararaca runs) used to be the only percentage on screen and was read as the share explained; it is now
  labelled as signal that looks like peptide isotope series, identified or not.
- **The open project stays open on every screen.** After a Compute started from the Home card, Save project
  was disabled and every way back to the curation screen reopened the file, discarding the computed
  quantitation. The open project is now kept, and saveable, on the Home, Analytics and De novo screens; the
  Home "Curate families" card returns to it. Run USearch, which starts a different database, still closes it.
- **The full-XIC numbers in the curation table.** A "Full XIC share" column shows each family's share of
  the project's own quantitation and follows every regrouping, User ID edit, batch edit and Undo at once.
  Layer 3's options now work without a PatternLab .plp: "Shared peptides" applies to this column, and a new
  "Full XIC share of" chooses the quantified signal or the TIC of the runs. With "Family-unique only", the
  peptides shared between families are their own amount (as the users asked), shown in the summary line and
  in a new "Export family composition (CSV)" whose rows add up to 1 (one row per family, the shared row and
  the unattributed row): the table a pie chart is drawn from. The evidence pack writes the same table as
  family_composition.csv, Analytics names the shared share, the table CSV gains the column, and "Show only
  XIC > 0" counts either quantitation. The value is the primary estimate (identified observed envelope plus
  the de novo identified-reference, mass-calibrated estimate) and is labelled so.
- **Family attribution reaches every qualifying protein.** A peptide is attributed to every family of every
  target protein that passes the homology identity gate, instead of the families of the mapper's top three
  hits only: with several equally good or near-equal proteins in different families, the cut could drop a
  family and call a shared peptide family-unique. This moves the per-family numbers of Analytics, the
  spectrum table and the evidence pack on redundant databases; figures made with an earlier version should
  be regenerated before they are compared.
- **An identified peptide counts only for the families whose proteins contain it.** The rule above applied
  the de novo homology search to identified peptides as well, so a peptide the database search had
  identified could become shared through a protein that merely resembles it (80% identity or more) in
  another family. An identified peptide now reaches only the proteins tied at its best homology score,
  which are exactly the proteins containing it (isoleucine and leucine treated as one), the way PatternLab
  maps a peptide to its proteins on the .plp route. A de novo sequence, which has no protein of its own, still
  reaches every protein past the identity gate. On the Bothrops jararaca curation this turns 178 of 4,720
  identified sequences from shared to unique (40 more stay shared in fewer families), shrinks the shared
  bucket of the composition from 1.39% to 0.18% of the quantified signal, and moves the most-changed
  family by 0.82 points (serine proteases 16.82% to 17.64%). A spectrum table stored by an earlier version keeps
  its family columns and says so until Compute runs again. The comparison is reproducible with the
  `--attribution-rule-study` lane of the test runner.
- **The spectrum table's families follow regroupings.** Its family columns, built at Compute, are re-joined
  onto the current family numbers before a Save, the spectrum view and Analytics, but only when the recorded
  mapping provenance (protein set, identity gate, method) still matches. A project from an earlier version,
  or mapped against another database, keeps its columns as computed and says so in each row; a refresh that
  fails marks them unavailable rather than leaving them looking current.
- **A clearer workflow.** Layer 2 is labelled optional ("OPTIONAL · no .plp loaded", grey) instead of a red
  "BLOCKED"; the Home de novo card says it is for inspecting the de novo evidence, since Compute reads the de
  novo folder itself; the homology search after Compute or on opening a project runs in the background.

The legacy `.sepr2` security boundary is unchanged: the external SEPro reader uses `BinaryFormatter`, so
only trusted local `.sepr2` packages should be opened.

## 1.4.0.0 (pending publish)

The isotope-partition interpretations below document the 1.4 implementation history. They are not the
primary scientific claims of 1.5; use the source-aware evidence and model-qualified language above for
new analyses and presentations.

This is the release of the whole Q-series: FamilyQuant now measures its own quantitation straight from the
RAW acquisitions, keeps it in a project of its own, reports the recovery, and ties the screens into one
task flow.

- **FamilyQuant computes its own full-envelope XIC.** File - Compute / update full XIC re-extracts every
  identified peptide, and any kept de novo precursor, from the RAW files with the full isotope envelope,
  one acquisition at a time and off the main window. Nothing is read from a captured PatternLab value any
  more: the numbers are measured here.
- **Two settable quantitation rules, on the Compute window.** *Isotopes to credit* is a ceiling, now six
  (M+0 to M+5): each isotope is looked for at its own m/z and an isotope that is not there is simply not
  credited, so raising the ceiling only adds signal that is really present and nothing is filled in for
  what is absent. The isotopes-credited graph reports how many were found; on run _01, of 12,539 peptides,
  1,427 were credited one isotope and 2,001 reached all six. *Minimum points per peak* is how many points
  a chromatographic peak must carry before it is quantified at all, now three, and it is applied to every
  peak separately, isotope by isotope, so a thin M+1 cannot slip a badly measured number into an envelope
  whose M+0 is sound. Set it to 1 to reproduce the legacy rule exactly, which credits a single-point peak
  its raw height. Both settings are written into the project, so a stored quantitation always says which
  rule produced it.
- **Identified but not quantified: its own number, not part of the remainder.** A peak the minimum-points
  rule refuses is no longer simply absent. Its ion current is measured in the same units as everything
  else (a peak with two or more points already has an area; a single-point peak has no width, so its area
  is estimated from the run's median MS1 scan spacing and is labelled an estimate wherever it appears) and
  it is carried through as a per-run quantity, stored in the project, drawn as its own labelled block on
  the recovery bar, and given its own columns in the analytics CSV. So the recovery decomposition still
  accounts for the whole ion current with nothing migrating silently into "unidentified". On run _01
  nothing is refused at the three-point minimum, and the figure says so rather than leaving it unsaid.
- **The recovery bar, grouped for a talk.** The top bar now reads as four blocks that total 100%:
  quantified, identified but not quantified, peptide-like but unidentified, and not peptide-like. The
  identified / de novo split of what was quantified is still in the analytics CSV, in the per-family
  chart, and in the same figure's lower panel.
- **The detected peptide-like signal is now reported by charge, and the claim is graded honestly.** At
  charge 1, "this feature has a carbon-13 isotope" is true of essentially any organic molecule, so a
  singly charged two-isotope feature is weak evidence that it is a peptide; at charge 2 or more the
  half-dalton or third-of-a-dalton isotope spacing is something a singly charged small molecule cannot
  produce, so it is strong evidence. Reported merged, the two overstate the claim. The detected level is
  therefore measured and stored as two parts, with the whole per-charge breakdown beside it: the recovery
  figure draws the detected bar as multiply charged then singly charged and names both in its legend, and
  the analytics CSV gains a column for each. The total is unchanged and is exactly the sum of the two
  parts. The singly charged part is NOT called non-peptide, and never will be: in venom the natural
  peptides, the bradykinin-potentiating peptides and the angiotensin-like fragments among them, are
  frequently singly charged, and this dataset contains identified charge-1 peptides. On run _01 the
  detected level is 60.90% of the total ion current, of which 57.70% is multiply charged and 3.20% is
  singly charged.
- **Saved figures come out on a light background, tuned for a projector.** Every figure written by Save
  figures (and by the identity sweep's own PNG button) now uses a light palette instead of the screen's
  dark one, because a slide is projected onto white. It is not the screen colours with the background
  flipped: the screen's pale blue and mint green hold barely two to one against white and disappear in a
  lit room, so each series is re-drawn in a darker, more saturated version of the same colour, with
  near-black text and a light grid. Blue stays blue, green stays green, amber stays amber. Nothing on
  screen changes.
- **The family chart states the identity it stands on.** Its heading now names the homology identity
  threshold the attribution was made at, because the de novo census can be run at a different identity and
  a figure that does not name its threshold can disagree with the census beside it without either looking
  wrong.
- **A project of its own: the .fqproj.** A FamilyQuant project (.fqproj) holds the families, your User
  IDs and annotations, the computed per-peptide quantitation, and the parameters it was computed with, in
  one file. Save project writes it; opening it restores both the curation and the quantitation. Old
  Family Cluster Files (.fcf) still open exactly as before, with the quantitation empty until you compute
  it, so nothing you already have is left behind.
- **The Analytics screen: the recovery figures for the paper and the talk.** Analytics reads the open
  project's stored quantitation and draws four figures with a CSV export: the XIC by mass, how many
  isotopes were credited per peptide, the percent of ion current by mass, and the recovery of the total
  ion current split into what was quantified, what was identified but not quantified, what else is
  peptide-like, and the rest. It reads only; it never reopens a RAW. Measured on run _01: the identified
  envelope explains 27.84% of the total ion current, the de novo envelope adds 22.82%, and together they
  recover 50.67%; the monoisotopic identified figure is 11.89%, and it does not move with the isotope
  ceiling.
- **One home, one flow.** The program now opens on a task-oriented home screen that lays out the whole
  flow as four numbered steps (build families, curate families, compute full XIC, analytics) plus an
  optional de novo side-branch, each a card that opens the same command as the menu. The menu bar is
  reordered to match and gains a Home item, and the banner under it is a persistent step indicator that
  always names the current stage and the open .fqproj project.
- **The de novo screen, folded into the flow.** Because de novo quantitation now flows through Compute
  full XIC and Analytics, the de novo screen leads with its two core steps, Import and filter and
  Reconcile and review (the manual review queue is the one thing only it produces). The extract, attribute
  and partition computations are the same ones the main screens now run, so they are collapsed into an
  optional "Standalone run (advanced)" section kept for a de-novo-only run that has no project.

## 1.3.0.0 (pending publish)

Three additions to the family-clustering workspace (Layer 1), for curating a database by hand:

- **Undo.** An Undo button now steps back through the clustering and the edits you make, one at a time,
  without reloading the file. It reverses a Recluster by Words, a Create Super Cluster, a User ID number
  you changed, or a lock you removed, restoring the family numbers and the locks exactly as they were
  just before. It remembers the last 50 steps of the current session, does not survive closing the file,
  and there is no redo. The button is greyed out until there is a step to take back.
- **Super Cluster: match all words or any word, and exclude words.** Create Super Cluster now lets you
  choose whether a family must contain ALL of your keywords or just ANY one of them before it joins the
  cluster; the default is "match all words", so a multi-word phrase such as "acidic phospholipase" pins
  one class instead of gathering everything that shares a single common word. A single keyword behaves
  the same either way. There is also a Super Cluster "Exclude Words" box: a family whose description
  contains an excluded word is kept out of the cluster even when its keywords match, so you can gather
  the "phospholipase" families while leaving "phospholipase inhibitor" out of them. It is separate from
  the Recluster by Words exclude box, which drops words from the comparison rather than dropping a whole
  family.
- **Search now scopes reclustering.** When you type in the Search box, Recluster by Words and Create
  Super Cluster act ONLY on the families the search shows, leaving every other family's numbers exactly
  as they were. Clear the Search box and both operate on the whole database again, as before. This lets
  you organise one subgroup at a time; the word vectors are computed within the shown families, which is
  the intended "organise just this subgroup" behaviour. Locks still hold within the subgroup.

## 1.2.0.0 (pending publish)

The identity clustering now closes gaps the fast first pass left. With the new "exhaustive" option (on
by default), after the initial clustering every pair of proteins is aligned in full and two families are
merged when the proteins are at least the chosen identity over most of the longer sequence. Proteins
that only share a short motif are correctly kept apart. This groups, for example, angiotensin fragments
and full-length metalloproteinases that the fast pass had split. On very large databases (over 10000
sequences) it warns first, since the full alignment takes longer, but it still runs. Turn the option off
to use the faster first-pass-only clustering.

## 1.1.2.0 (pending publish)

Clicking a column header now toggles between ascending and descending as expected. The USearch ID and
User ID columns were stuck on ascending; both now sort either way, and the USearch ID column sorts by
its own numbers.

## 1.1.1.0 (pending publish)

Automatic reclustering now keeps the USearch ID and User ID columns in step. Before, a Recluster by
Words or Create Super Cluster left the merged families showing their old USearch numbers while the
User ID column showed the merged number; now both columns move together, and the two differ only
where you renumbered a family by hand. A family you had renumbered by hand is untouched, as before.

## 1.1.0.0 (pending publish)

Everything listed under 1.0.9.0 below is in this version too: an update carries you straight to the
newest one, so read both sections if you are coming from 1.0.8.0.

### For everyone

- **New screen: De Novo (PEAKS).** A workflow of its own, on its own menu. It needs no Family Cluster
  File to start, it changes no family, no User ID and no quantitation, and it writes nothing except
  the CSV files you ask it for. It answers one question: what does a run hold that the database
  search did not find? It works in five steps.

  1. **Import and filter.** Point it at a PEAKS export folder and it reads every `*.denovoOnly.csv`
     underneath, including the per-run sub-folders, and keeps the sequences that clear four criteria
     you can set: a minimum length, a minimum ALC, and a run of consecutive residues at a confidence
     floor. That last pair is one criterion in two boxes, and it is the sharp one: it keeps a
     sequence with one clearly readable region and drops one that a good average flattered. You are
     told how many files were found, how many rows they held, how many survived, and the same
     breakdown for each run separately.
  2. **Reconcile with PatternLab.** Give it the SEPro search of the same runs and every kept row
     comes back as one of five things: new territory, a co-isolated second species, a redundant
     confirmation, an agreement PatternLab itself scored weakly, or a straight disagreement. The
     disagreements and the weak agreements are collected into a review queue, with both sequences
     side by side and the evidence for each, because those are decisions and the program does not
     pretend to make them for you. The per-run summary and the queue both export to CSV.
  3. **Extract XIC.** It finds each kept run's `.raw` by file name, says plainly which runs found one
     and which did not, and measures every kept precursor, one run at a time. The results are cached
     beside the acquisitions, so opening the same project again costs seconds instead of minutes.
  4. **Homology to families.** It searches the kept sequences against a Family Cluster File and
     reports how many reached a real protein, how many reached only reversed ones, how many reached
     nothing, and which families were found, with a per-peptide export. This step does not wait for
     step 3: homology reads peptides, not chromatograms.
  5. **Three-way partition.** See below.

  A value this screen cannot accept is refused in the line at the bottom, with the previous value
  left in force. Nothing here interrupts you with a dialog.

- **The three-way chart.** The last step of the de novo screen takes each run's whole ion current and
  cuts it into three parts: what PatternLab identified, what the de novo set adds on top of that, and
  what is still without an owner. It draws one bar per run and one for the runs together, saves every
  number behind it as CSV, and opens in a window of its own when you want to look at it rather than
  work through it. Each number says how it was obtained, in one of three words: **measured** from the
  RAW, **recorded** in a file that wrote it down, or **derived** from the other two by arithmetic.
  The remainder is always the derived one, which is why it can come out negative, and a negative
  remainder is shown rather than hidden: it means the two measured parts claim more signal than the
  run actually holds. Which source supplied the PatternLab numbers is printed word for word,
  including its refusal when it could not answer per run.

- **Locks can now be seen and removed.** Layer 1 always says how many families are locked, and
  "Manage locks..." lists each one with how many proteins carry it, its description, and whether its
  number is still in use at all. Select rows and press "Remove selected locks" to let those families
  take part in automatic reclustering again. Removal takes effect at once in the open file and
  reaches the disk when you save the `.fcf`, exactly like every other change.

- **Help for the new screen.** The de novo screen has a Help button beside its status line, and while
  that screen is open Help · How to read these numbers shows its page instead of the family one. The
  page says what the de novo only list is, what the four criteria mean, why a co-isolated spectrum is
  extra coverage rather than a duplicate, what the review queue decides and why nothing decides it
  for you, what the extracted numbers count, why the decoy-only count is a control and not an FDR,
  and what the three-way bar partitions. Help · What do I do first? now ends with the de novo flow as
  an optional block.

### Known limitation, read this if you curated in 1.0.8.0

It still applies, unchanged: see the section of the same name under 1.0.9.0 below.

### Other known behaviors

- A lock can outlive its family: a merge can take a locked number out of use while the lock remains.
  "Manage locks..." lists such a lock as "no, merged away" rather than hiding it, because the number
  becomes live again the moment a family adopts it.
- Removing a lock is not a save. Like every other change, it reaches the disk only when you save the
  Family Cluster File from the main window.
- The de novo screen closes the family workspace when it opens, because it is a separate workflow and
  not a step of the family one. Save your family edits first.
- The de novo review queue is never resolved automatically. A cross-correlation and an ALC are not on
  the same scale and are not calibrated against each other, so an automatic rule there would be an
  invented threshold wearing the clothes of a result.

## 1.0.9.0

### For everyone

- **Manual curation is now protected.** Typing a family number into the User ID column locks the
  families involved: automatic reclustering (Recluster by Words and Create Super Cluster) will never
  merge a locked family again, even when the descriptions are nearly identical. The locks are saved
  inside the `.fcf`.
- **Reclustering no longer renumbers families it did not touch.** An untouched family keeps its
  exact number, and a merge adopts the smallest member's number. After a reclustering, the User ID
  column differs from USearch ID only where something actually merged or where you edited.
- Files saved by older versions that were **never reclustered** are migrated on load: any family you
  had renumbered by hand arrives already locked.
- The identity scan now opens with a curve above the table (families against target/decoy mixing per
  identity, with the clean floor marked).
- In-program redundancy removal for FASTA files, preserving the original sequence order.

### Known limitation, read this if you curated in 1.0.8.0

A file saved by **1.0.8.0 after a reclustering** cannot be told apart from its renumbering, so
manual numbers typed into it after that reclustering do **not** arrive locked. Re-typing the number
once in this version locks the family from then on.

### Other known behaviors

- Inputs the User ID column cannot accept (letters, decimals, negative numbers) are rejected; the
  cell stays in edit mode.

### For the analyst

- The quantitation run-count now comes from the matrix rows rather than the widest peptide, fixing
  shares that could exceed 100% on projects where no peptide spans every run.
- The word-similarity weighting was corrected so families with identical descriptions always merge
  at the strictest threshold, and families sharing only one common word do not.
- The CSV export has seven columns (the share over the frozen USearch grouping was removed).
