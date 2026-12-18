# Repository and test-command catalog

This is the navigation index for the current checkout. The roadmap owns unfinished work. Recorded check counts in milestone notes describe those runs, not a live suite total. The [mission briefs](missions/) and [idea consultations](ideas/consults/) are historical records; the roadmap owns current assignments.

## Documents

| Document | Purpose |
|---|---|
| [CLAUDE.md](../CLAUDE.md) | Current projects, build/test setup, scientific invariants and implementation guidance |
| [Working history](HISTORY.md) | Complete archived working notes, measurements, publishing details and retained limitations |
| [X13 document/test audit](X13-DOCUMENTS.md) | Fact retention, protected-path rulings, exact method splits and receipt validity |
| [Architecture](ARCHITECTURE.md) | Current boundaries, planned Reports/operation host, budgets and historical destination inventory |
| [Core operations](CORE-OPERATIONS.md) | Progress, cancellation, outcomes and atomic publication |
| [Verified Save memory](STREAMING-SAVE.md) | Streaming JSON and fingerprints, exact-entry byte proof and measured memory |
| [Import and Apply memory](CURATION-WORKING-MEMORY.md) | Panel-only Undo, detached session copies and oversized native import measurement |
| [Compute and open progress](COMPUTE-PROGRESS.md) | Counted phases, live clocks, timestamped logs and native parity check |
| [App operations](APP-OPERATIONS.md) | Busy host, overlay and publication adapters |
| [Shell dialogs](SHELL-DIALOGS.md) | Headless messages, browse preferences and protected C1 adoption |
| [Tooltips](TOOLTIPS.md) | Design rule 7: the shared tooltip style and defaults, how to write one, a worked example per control kind, census and check |
| [Workflow names](WORKFLOW-NAMES.md) | One name per step (Home, the five numbered steps, Tools), retired names and the old-name check |
| [Checking and installing updates](UPDATE-INSTALL.md) | Optional startup notice, explicit installer action, trusted download hosts and fake-network checks |
| [Quantitation stages](QUANTITATION-PIPELINE.md) | Full-XIC stage contracts, second-pass residual seam and focused parity checker |
| [Compute homology performance](COMPUTE-HOMOLOGY-PERFORMANCE.md) | Matched full-data timing and stored-byte proof for attribution reuse |
| [Experimental homology options](HOMOLOGY-SCIENCE-OPTIONS.md) | Default-OFF science options, certified five-search parity, selected-input cached replay/comparison and J43 headline basis |
| [Panel subclasses](PANEL-SUBCLASSES.md) | User-defined subclass rules, currentness, reviewed transfer and leave-one-out measurement |
| [De novo engine](DENOVO-ENGINE.md) | Reader/result boundaries, Core selections and review tables, focused real-data parity |
| [Project formats](PROJECT-FORMATS.md) | Versioned schema/codecs, legacy input rules and curation format 2 |
| [Clustering refactor](CLUSTERING-REFACTOR.md) | Result contracts and bounded frozen/current comparison |
| [Dependencies](DEPENDENCIES.md) | Package decisions, cache compatibility and real-file opening checks |
| [USEARCH provenance](USEARCH-PROVENANCE.md) | Pinned author artifact, license and full assignment parity |
| [Test commands](TEST-COMMANDS.md) | Feature-owned command tables and adding a flag without editing Main |
| [Identity study](IDENTITY-SEARCH-STUDY.md) | Why Scan and Divide remain separate, exact measured scope |
| [Identity/deployment](N1-IDENTITY.md) | Separate application identity and the installed-profile check still owned by Paulo |
| [Science gate](SCIENCE-GATE.md) | Recorded evidence-rule comparison, verdicts and limitations |
| [Task discovery](EVIDENCE-TASK.md) | Header-derived taxonomy, functional keyword proposal and confirmed recipe contract |
| [Quantitation panel](QUANTITATION-PANEL.md) | Source visibility, retained options and native checks |
| [Study ownership](X9-STUDIES.md) | Small X9 move and retained screen dependencies |
| [Native evidence delivery](EVIDENCE-DELIVERY.md) | Program-driven fetch, default review, explicit split, save, export and replay |
| [A2 coverage audit](A2-COVERAGE.md) | Native counterfactual measurement and the counts-only alignment audit label |
| [Query residue coverage](QUERY-COVERAGE.md) | Recorded query letters, bounded coverage, current cache provenance and historical replay |
| [Family-world storage](FAMILY-WORLD-STORAGE.md) | Atomic reviewed/clade fetch, taxonomy, persisted evidence and offline integrity |
| [Reviewed panel bulk retrieval](REFERENCE-PANEL-STREAM.md) | Streamed family queries, completeness checks, retained paged comparison and native parity timing |
| [H1 findings](housekeeping/H1-NOTES.md) | Behavior decisions, protected work, ledger migration and remaining reuse scope |
| [Vision](vision/VISION.md) | Fable's study: the family world proposal behind workstream W8, with the desk's corrections |
| [Code map](vision/CODE-MAP.md) | How a FASTA and a RAW file become a family number, and what that read did not cover |
| [B1 gate](vision/B1-GATE.md) | The family-world gate's verdict, the length study on two blind halves, and D11 |
| [B6 errors](vision/B6-ERRORS.md) | The decoy and right rate beside every family-world number, and the conserved families read by hand |
| [Feature ledger](FEATURE-LEDGER.md) | Frozen preservation contract, dispositions and acceptance state |
| [Feature evidence](FEATURE-EVIDENCE.md) | Per-observation receipts, native proof runner, audit and review sample |
| [AS ledger receipt](ASSAY-LEDGER.md) | Exact M22 cohort, executed C# declaration comparisons and remaining proof requirements |
| [Measured improvement candidates](IMPROVEMENTS.md) | X12 clustering coverage, peptide ambiguity, evidence veto and contaminant measurements |
| [Ledger scan](feature-ledger-scan.json) | Exact frozen observations and source hashes |
| [Roadmap](ROADMAP.md) | Current work and acceptance gates; orchestrator owned |
| [Roadmap archive](ROADMAP-archive.md) | Historical step records; orchestrator owned |
| [Release notes](../RELEASE_NOTES.md) | Historical release descriptions, not current publication status |
| [Security](../SECURITY.md) | Trusted SEPro-input boundary and existing native-process policy |
| [Scientific method](../SCIENTIFIC_METHOD.md) | Protected scientific reference; not edited by housekeeping |
| [Scientific revision report](history/SCIENTIFIC_REVISION_REPORT.md) | Historical validation account and limitations, moved by X13 |
| [Talk script](../SCIENTIFIC_TALK_SCRIPT.md) | Protected presentation input |
| [Screen harness](../FamilyQuant.Tests/SCREENS.md) | Capture matrix, isolation and what screenshots do not prove |
| [Appearance](../FamilyQuant/Themes/README.md) | Theme/token behavior and historical migration context |
| [Screen rules](../FamilyQuant/Themes/STYLE-GUIDE.md) | Shared typography, tables and action roles |
| [Brand assets](../FamilyQuant/Assets/Brand/README.md) | Geometry, generated assets and regeneration command |
| [License](../LICENSE.txt) | All rights reserved, Fiocruz |

Worker mission instructions and consult history are intentionally outside this maintained index.

## Build and ordinary checks

Run from the worktree root in PowerShell. Tests are a console program, not a `dotnet test` suite. This setup follows the gate's per-lane SSD TEMP convention:

```powershell
$env:DOTNET_PROCESSOR_COUNT = '4'
$lane = Split-Path (Get-Location) -Leaf
$env:TEMP = Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) ('Temp/fq2/' + $lane + '-quick')
$env:TMP = $env:TEMP
New-Item -ItemType Directory -Force -Path $env:TEMP | Out-Null
dotnet build FamilyQuant2.sln -c Release -v q
$testExe = Join-Path (Get-Location) 'FamilyQuant.Tests/bin/Release/net10.0-windows7.0/FamilyQuant.Tests.exe'
& $testExe
```

On the team machine, the equivalent launcher is `powershell -NoProfile -ExecutionPolicy Bypass -File
D:/FamilyQuant-wt/desk/quick-suite.ps1`. It sets the same processor limit and isolated TEMP, runs at normal priority and
reports the exit status. Its `-Full` mode belongs to the gate and supplies the real-data arguments.

The ordinary data slots are `[plp] [database] [deNovoRoot] [acquisitionRoot]`. Use `.` for an absent slot; do not pass empty strings from PowerShell. No-data sections use fixtures; data-dependent sections report skips. A quick green result is not a fresh RAW or installed-product validation.

The syntax tables below use `<name>` for a required supplied path/value and `[name]` for an optional argument. Replace
those markers before execution. Paths containing spaces must be quoted. Use explicit output paths outside the repository
and outside read-only inputs; many native checkers have shared-machine defaults. The tables are source-audited syntax,
not a claim that every expensive or data-specific command was run during housekeeping.

## Fixture and contract commands

Invoke each flag with `& $testExe <flag>` after building. Dispatch and arity are defined by [Program.cs](../FamilyQuant.Tests/Program.cs).

| Flag | Coverage |
|---|---|
| `--test-publication-source-data` | FIGD known answers for RC1, PU1, KO1 recovery/routes/maps and a workflow; exact CSV-only vector replay, SD/IQR/n, map cells, label keys and inert replay validation |
| `--replot-publication-figure <source_data.csv> <fresh-basename> [dpi]` | Recreate SVG, PNG, PDF, caption and source sidecars from a publication CSV alone; no project or study recomputation; see [source-data format](PUBLICATION-SOURCE-DATA.md) |
| `--test-core-boundary` | Core/App ownership, references and resource contract |
| `--test-dependencies` | Cache compatibility, package removal and shared numeric control contracts |
| `--test-usearch-binary [published-Core-assembly]` | Pinned USEARCH bytes in the checkout, running Core and optional publish payload |
| `--test-dispatch` | Flag inventory, routing, precedence, argument forwarding and merge guards |
| `--list-test-commands` | Deterministic command table; executes no test or scientific handler |
| `--test-document` | Document round trip, scoring and denominator attribution fixtures |
| `--test-evidence-task` | File-derived taxonomy, keyword counts, confirmation and recipe replay fixtures |
| `--test-evidence-unlock-identity [output]` | Z12p5l2 Unlock evidence families: unchanged numbers and members, one Undo for locks and identities, stored/legacy identities, Save/reopen, recipe replay and publication eligibility guards |
| `--source-caption-check <fresh-output>` | Compiled source picker: all five frozen filename/Union facts, selected-source screenshots and native whole-control checks in both themes |
| `--shared-peptide-effect <copied-project> <copied-T-R> <copied-sepr2> <copied-RAW-folder> <new-output> <cache> <dataset-label> <date> [--prepare-only]` | One-run native Compute full XIC and all three shared-peptide policies; exact database/curation check, scoped CSV/JSON outputs and no de novo input |
| `--test-evidence-delivery` | Native default review, save, exports, exact app-session replay and app Open fixture |
| `--test-evidence-fetch-atomic` | Combined evidence/panel staging, cancellation boundaries, failures and one final commit |
| `--test-uniprot-retry` | Injected patient waits, HTTP refusal, timeout recovery and cancellation |
| `--test-evidence-resume` | Completed batches, release invalidation, corrupt cache refusal and byte parity |
| `--test-panel-recovery` | Split refused batches, incomplete-panel readers, Retry panel UI and inherited retry progress |
| `--test-same-scan-conflicts` | Native precursor-cluster conflict measurement, hidden de novo quantities, collapse and suppression |
| `--test-patternlab-priority` | D65 scan rule, ON/OFF known answers, persisted choice, report rule and Compute request forwarding |
| `--test-reference-quantitation <PEAKS-root> <RAW-root> <owned-scratch>` | Four historical real-data reference checks on their explicit pre-D65 OFF basis; supplied caches may be copied into owned scratch |
| `--patternlab-priority-replay <project> <sepr2> <PEAKS-root> <output> <date-timestamp>` | Native before/after replay of stored anchors with current family mapping; aggregate counts/shares only |
| `--same-scan-conflicts <project> <sepr2> <PEAKS-root> <output> <date-timestamp> <run-label>` | Read-only PEAKS ALC80 measurement, aggregate counts/shares and exact command only; no source rows |
| `--test-reference-panel-stream` | Bulk query batching, exact paged-route entry parity, release/count failures, Cancel and panel operation checks |
| `--reference-panel-parity-live <input.fcf> <new-output>` | Full-source live evidence fetch and both reviewed-panel routes, timings, per-entry hashes and offline project reopening |
| `--test-evidence-coverage` | Native alignment-row interpretation, counterfactual chooser and honest audit labels |
| `--test-query-residue-coverage` | Actual query-letter gate, native facts, legacy serialization and evidence-session contracts |
| `--test-family-world-fetch` | Staged fetch, paging, release/taxonomy validation, offline persistence and recipe compatibility |
| `--test-desktop-world` | Actual curation fetch button, scope confirmation, shared busy host, Cancel/failure byte preservation, stored state and offline project reopen |
| `--test-task-order <fresh-output> [<copied-legacy-project> <copied-plp>]` | Native project open, PLP load, User ID edit, Undo, batch annotation and Results; legacy task migration, unchanged world/result provenance and section-local refusal |
| `--test-feedback-facts <output>` | Y9 normal curation/load/export/alignment failure and success routes, stale-share warnings, visible refusal/setup text and deterministic 39-row factcheck TSV on a private desktop |
| `--test-feedback-facts <output>` | Y9 normal curation/load/export/alignment routes and 39-row factcheck TSV; R4c Quantify completion, Build running guidance and redundancy tooltip with a separate five-row TSV, on a private desktop |
| `--desktop-world-walk <copied-project> <copied-raw-folder> <copied-sepr2> <copied-denovo-root> <output> <confirmed-scope>` | Private desktop real-data fetch/scope dialog, production Compute, Database gap and native CSV/FASTA exports; uses only copies |
| `--test-quantitation-stages` | Prepared-peptide assignments, cross-side suppression, residual calibration, rollup and deterministic CSV |
| `--test-family-panel` | Panel and subclass fixtures, safe publication, native runner and report sections |
| `--test-panel-subclass-import [output]` | Z16a5 sourced subclass proposals before family confirmation, canonical Pfam rules, explicit atomic acceptance, unknown-text retention and the native subclass engine |
| `--test-panel-import-graceful` | Z12p1 graceful spreadsheet import: preview, header proposal, colours, proposals, plain-sentence problems, row choices, replay and old-panel JSON |
| `--test-panel-import-several` | Z12p3 rows listing several families: list splitting, proposed keys, one family per name, one group under others, replay |
| `--test-panel-import-template` | Z12p2d family-list template: sheets, marker, instructions, drop-down, schema validation, import with no mapping, replay |
| `--test-panel-import-example` | The shipped example family list through the graceful importer: header below titles, proposals, merge label, repeated abbreviation, four-family row, replay |
| `--test-tooltip-style` | Z12q1 tooltip defaults (500 ms, 20 s, on disabled controls), the 380 px style on theme tokens in both themes, and the one-attribute column header tooltip |
| `--test-tooltips` | Z12q6 rule 7 over every window the census opens: fails on a required control with NONE or REPEATS-LABEL and on a dash, colour word or D21 word, naming window and control; in DefaultSuite since it first passed on fq/v2111-release |
| `--tooltip-census <new-output>` | Z12q1 census: opens every window, reveals tabs and expanders, and writes one table per window (kind, label, name, host, tooltip or NONE, REPEATS-LABEL, wording flags) plus census.md |
| `--test-report-findings` | J44 Summary of findings: each fixed sentence present only with its data, headline and study values, Others named only in the supplement, numbers table, culture and wording guards |
| `--test-report-recovery [fresh-output]` | Z12p5l synthetic missing assignment evidence, locked review, one-press family unlock and exact Undo, stale per-run shares, production stored-row share refresh and native report export |
| `--test-interpretation-input` | J45 Interpretation input: deterministic Markdown of details, panel, findings, stored tables and Methods; escaping, absent parts, refusal and the File > Export command |
| `--j45-walk <project.fqproj> <new-output>` | Private desktop File > Export > Interpretation input (Markdown) twice on a saved project; timings and byte equality |
| `--subclass-leave-one-out <project.fqproj> <new-output-directory>` | Current-assignment reviewed-subfamily measurement, per-target CSV and summary JSON; input project unchanged |
| `--curation-leave-one-out <project.fqproj> <new-output-directory>` | LO1 offline curation leave-one-out on a byte-identical project copy: stored evidence, family panel and grouping identity/coverage options; protein CSV, counts and per-class summary, wrong-only confusion matrix, workbook, summary JSON and provenance. Unique protein-attributable family-unique measured signal weights scorable outcomes when mapping provenance is available; no quantitation gives counts only. Input unchanged |
| `--test-curation-leave-one-out` | LO1 synthetic known right, wrong, abstained, unscorable and shared-Pfam cases; signal weights, ambiguous protein support, counts-only project, input hash and repeated CSV/workbook bytes; in DefaultSuite |
| `--peptide-sharing <computed-project.fqproj> <outdir>` | Compute the native protein-unique/family-unique study on a saved project copy; CSV and provenance sidecar, Word, workbook, HTML and publication figures; input unchanged. PSM only is the headline; de novo protein-unique credit requires every best-score hit to fall in one protein |
| `--peptide-sharing-figure <project-with-stored-study.fqproj> <new-outdir>` | Read-only publication export of the stored peptide-sharing study using project colours and native statistics; SVG/PNG/PDF with FIGD source data, study, caption and label key |
| `--reference-comparison <project.fqproj> <reference.csv-or-tsv\|--stored> <fresh-outdir> [--all-variants]` | Add a cited table to a project copy and export comparisons, or use --stored for figure-only redraw of saved references. Primary mappings are the main plot; --all-variants also writes the supplement in all_variants/. Both widths, exact tables, geometry and source hashes retained; input unchanged |
| `--fetch-domain-positions <project.fqproj> <fresh-outdir> [--scope hit-targets\|neighbourhood\|all\|list <file>] [--reuse <earlier.fqproj>]` | Fetch sequence-checked InterPro Pfam positions on a copy. Reuse only matching accession/sequence records with original receipts, fetch the remainder, reject conflicting known releases and empty/no-matching scopes; inputs unchanged. [Reference](DOMAIN-POSITION-FETCH.md) |
| `--prepare-short-window-calibration <approved-request.json> <fresh-outdir>` | Fetch and prepare the approved reviewed public calibration source, recording the request, release, taxonomy and known-answer input; uses the approved request rather than choosing a new scope. [Reference](SHORT-WINDOW-EVIDENCE.md) |
| `--rebuild-short-window-source <retained-input.json> <fresh-outdir>` | Replay retained public-source digestion and ambiguity filtering offline, writing rebuilt known answers; no source fetch. [Reference](SHORT-WINDOW-EVIDENCE.md) |
| `--calibrate-short-window-evidence <known-answers.json[.gz]> <fresh-outdir> [--sensitivity [--reference-record provenance.json]]` | Run the existing calibration or the offline [identity sensitivity](SHORT-WINDOW-SENSITIVITY.md): observed cuts from 0.50 to 0.95 plus reference floors, 1, OFF and exact-only; both populations and stored/lowered general-gate series, with optional exact frozen-record parity. Production defaults remain unchanged. |
| `--test-short-window-sensitivity` | Observed residue-ratio boundaries, expanded floors, separate gate parameters, gzip/source preservation, strict reference parity and overwrite refusal; in DefaultSuite. |
| `--short-window-project-sensitivity <computed.fqproj> <sample-taxon-id> <public-sensitivity-directory> <fresh-outdir> [--no-fetch] [--series both or stored_gate or lowered_gate]` | Reattribute a byte-identical copy at the public study's cuts. Both series remain default; stored_gate skips every lowered-gate computation. Write native composition keys/run means, changes from stored, and per-cut native ladder tables/pooled genus rates. [Method](SHORT-WINDOW-SENSITIVITY.md). |
| `--short-window-sensitivity-figure <public-sensitivity-directory> <project-sensitivity-directory> <fresh-outdir> [--project-label <label>]` | Six equal native panels at 85/175 mm, log project error, padded decision detail, measured/fit/what-if styles, optional project subtitle (default Project), full CSV/JSON sources and geometry; no visible figure title. |
| `--test-short-window-project-sensitivity` | Stored 0.89 parity, native keys and merged panel candidates, pooled ladder parity, both gate parameters, missing-input/lineage handling and unchanged input/copy bytes; in DefaultSuite. |
| `--test-short-window-sensitivity-figure` | Six-panel reading order and equal cells, exact titles/subtitle option, source replay, fitted-coordinate CSV, what-if squares, padded detail, log policy, geometry and unavailable genus handling; in DefaultSuite. |
| `--test-logistic-guides` | Four-parameter least-squares recovery, minimum-point/constant refusal, original-rate SSE comparison for log guides, analytical fitted crossing and every-sample source replay; in DefaultSuite. |
| `--short-window-share-change <computed.fqproj> <fresh-outdir>` | Compare HR1 with frozen Rule B using stored quantitation and write native family-share changes; source project unchanged. [Reference](SHORT-WINDOW-EVIDENCE.md) |
| `--study-summary <computed.fqproj> <fresh-outdir> [--top-n N]` | [Stored study summary](STUDY-SUMMARY.md): arithmetic over stored family/run, representative, sensitivity and FamilyWorld studies; seven-column CSV with explicit bases and NA reasons; reference-panel and clustered-group counts; no study recomputation |
| `--test-study-summary` | Synthetic known answers for each summary statistic, outside-list run mean/sample SD, NA/staleness, stored ownership fallback, native input preservation, culture/CSV handling and FamilyWorld known-answer export; in DefaultSuite |
| `--composition-figure <computed.fqproj> <fresh-outdir> [--pu1 <folder>] [--cf1-moves <moves.csv>] [--decoys <summary.txt>] [--top <N>]` | COMP1 stored composition at 85/175 mm with native run means, SD, CV and ID/de novo parts; optional native PU1 closure, exact CF1 ownership subset and global decoy counts. Shared source data, closure/CV workbook and CSV, file hashes and explicit NA reasons; input unchanged. [Reference](COMPOSITION-FIGURE.md) |
| `--composition-figure <computed.fqproj> <fresh-outdir> [--pu1 <folder>] [--cf1-moves <moves.csv>] [--decoys <summary.txt>] [--top <N>] [--title <panel A title>]` | COMP1 stored composition at 85/175 mm with native run means, SD, CV and ID/de novo parts; optional native PU1 closure, exact CF1 ownership subset and global decoy counts. Shared source data, closure/CV workbook and CSV, file hashes and explicit NA reasons; input unchanged. [Reference](COMPOSITION-FIGURE.md) |
| `--test-composition-figure` | COMP1 synthetic native known answers, exact versus ambiguous ownership, source hashes/replay, both widths and strict geometry/contrast, workbook parity, missing inputs, conflicts and guard refusals; in DefaultSuite |
| `--homology-rule-study <project.fqproj> <new-output-directory>` | LX1 stored-measurement rule comparison on a project copy: per-run full-database family shares, credit changes, missing-position coverage/source receipts, workbook and input/core provenance; no RAW read or source mutation |
| `--calibration-figure <calibration-directory-or-provenance.json> <new-output-directory>` | Native Rule B calibration curves in compact 2x2 grids at 85/175 mm; shared error range, accepted-weight display floor, named axes/round ticks, complete per-width captions and unchanged full records; see CALIBRATION-FIGURE.md |
| `--workflow-figure <project.fqproj> <fresh-outdir>` | FIG1 (D157, PF0) Figure 1 from the project's own screens, rendered off screen in the light theme (no window may reach the desktop): A nine rows of the family table, B the selected family's accession and Pfam domain columns beside the Group by evidence steps, C the Quantify card's recorded settings as crops stacked in reading order (its input paths left out; the caption names the input files; a confidence cutoff the recorded de novo source does not use, disabled on the card, is left out with its label and kept apart in the source data), D the Results chart with ten families by their display names (no internal family ID unless two shown names coincide), the closing rows without their descriptions, a small margin under the last row, full bar tracks and the value column; Quantify and Results at the smallest window width that shows the panel whole (D: and cuts no name); key-phrase titles, numbered callouts, 2 x 2 at 175 mm, each panel scaled so a row's panels share a height unless a 5 pt floor binds, refused if any panel's smallest screen text prints below 5 pt; SVG/PNG/PDF, FIGD source_data.csv (recorded settings, selected family, D's shown readings, callouts), source_study.json and label key, a caption.txt that names D's base in its first clause and stays under about 1,200 characters with its label key (settings, family mapping and input files in the source data; the detail it leaves out is in workflow-figure.json's MethodsNotes), the crops and whole windows, workflow-figure.json; refused if any shown text in A to D is cut with an ellipsis (A's pane and B's domain column are widened to the shown text); B's steps without the part heading; D titled by its order; project read only |
| `--test-homology-shared-domain` | LX1 fixed half-window domain overlap, domain instances/fragments, exact bypass, missing/stale position counts, cache/legacy/provenance, native rule studies/rescue, D158 fallbacks and before/after figures; in DefaultSuite |
| `--withholding-ladder <project.fqproj> <taxon-id> <new-output-directory> [--no-fetch]` | KO1 withholding ladder on a copy of a saved project: stored/fetched lineages or fallback, leak/recovery/composition/coherence tables, ladder_summary.csv, workbook and figures; input unchanged |
| `--test-withholding-ladder` | KO1 synthetic known answers: recovered, leak, unattributed and shared families, row sums, identity at a step that withholds nothing, fallback, stored lineages, byte repeats |
| `--ladder-summary <ladder-output-folder or computed.fqproj> <fresh-outdir>` | [Ladder summary](LADDER-SUMMARY.md): read-only native-table maxima, genus route recovery, pooled wrong shares and rule deltas with explicit bases and NA reasons; no ladder rerun |
| `--test-ladder-summary` | Numeric known answers, existing-folder/native parity, signed CSV, NA/zero handling, metadata conflicts, culture and input preservation; in DefaultSuite |
| `--world-rules <project.fqproj> <fresh-outdir> [--world <world.fcf>] [--short-window-evidence-scope AllRoutes\|IdentifiedOnly] [--shared-domain-attribution-scope Off\|AllRoutes\|IdentifiedOnly]` | WORLD-RULES: the family-world analysis (database gap) under every named rule set of the KO1 rule sensitivity (old, HR1, Rule A and Rule B scopes and pairs; Rule A Off is the absent rule), the scope options choosing the primary; world_rules.csv (known pairs, landed, right, right rate, residual, credited and decoy envelope, decoy rate), each rule set's family_world_errors table and world_rules.txt; the known-answer right rate does not depend on the first-pass rule by construction; project read only |
| `--test-world-rules` | WORLD-RULES synthetic known answers: the ladder's ten rule sets and primary, one right and one wrong known answer under every rule, HR1 and Rule B all-routes moving credits into the residual, Rule A without positions inert, pt-BR CSV parity; in DefaultSuite |
| `--nterm-measure <project.fqproj> <new-output-directory>` | NT1 read-only measurement: identified representatives and ion current carrying PatternLab "n[...]"/"c[...]" terminal markers, family transitions, family share changes (pp), exact-containment protein counts and spectrum-row equivalence under marker-free normalization |
| `--test-homology-minimum-length` | HR1/D150 known answers: below the de novo minimum length only exact containment credits (identified and de novo), at the length a homolog still does; ladder route, hits cache key, stored provenance |
| `--test-terminal-markers` | NT1 sequence normalizer drops terminal-modification markers; real N/C residues, other annotations, flanks and the family attribution key |
| `--resolve-panel-conflicts <project.fqproj> <fresh-outdir>` | CF1 on a copy: families mapped to a list row and outside members (or two rows) resolved by the current proposal; resolved.fqproj (the input's bytes when nothing moves), moves.csv, undecided.csv and summary.txt with conflicts before and after the reopened copy; input unchanged |
| `--test-resolve-panel-conflicts` | CF1 synthetic walk (Apply, Unlock, new list, Apply): the conflict reproduced, then resolved; placed-elsewhere and left-out members moved, tied and hand-moved members listed and kept, a stored colour carried from user:X to panel:X (or the row's own kept), D151 row stands when every member's domains support it (and not when one member lacks domain evidence), Undo exact, a project with no conflict copied byte for byte |
| `--curation-sister-audit <project.fqproj> <fresh-outdir> [--shares <quantified.fqproj>]` | CA1 report only: families outside every list row that share a row's Pfam domain or a row member's UniProt family, same protein type or different by the evidence, why the walk left them out, stored shares (only where membership equals the quantified project's) and per-row totals; sister_audit.csv, sister_rows.csv, sister_method.csv, workbook, summary.txt; inputs unchanged |
| `--resolve-sister-families <project.fqproj> <fresh-outdir> [--shares <quantified.fqproj>]` | CA1 applied (Paulo, 12-10) on a copy: same-protein-type sister families join their row's family (a row no family holds takes its largest sister in place), no cascade (a joined sister never adds to the row's UniProt evidence), one Undo step; resolved.fqproj (the input's bytes when nothing moves), the audit before, sister_moves.csv, sister_families_moved.csv with shares, sister_row_changes.csv, sister_undecided.csv, summary.txt |
| `--test-curation-sister-audit` | CA1 known answers: same UniProt family and shared-domain-only sisters are the same type, a family-carrying sister is never joined to a row without that UniProt evidence while a family-less one still joins by domains (CA1-fix), apply moves into held and empty rows with a second run unchanged, Undo exact and hand moves kept, another UniProt family with another row's domain is different, placed and unrelated families never appear, row totals, membership mismatch without a share, command outputs |
| `--sister-moves-summary <sister_families_moved.csv> <fresh-outdir>` | Read-only domain-only joined-family count from native stored move records; seven-column CSV, text and input-hash receipt; includes in-place holders, counts families rather than proteins, gives NA reasons for invalid/unknown records; input unchanged. [Reference](STUDY-SUMMARY.md) |
| `--set-display-labels <project.fqproj> <labels.csv> <fresh-outdir>` | ENL on a copy: each row_code's english_label becomes the list row's other-language text (its Names entry under the header mapped as other-name; the verbatim TextFields stay) and Family names in reports becomes Other-language name (D125); unknown, empty or repeated rows and labels, or no mapped column, are refused; rules, facts, membership and stored quantitation unchanged; labelled.fqproj (the input's bytes when nothing changes), display_labels.csv, summary.txt; inputs unchanged |
| `--test-display-labels` | ENL known answers: replaced and added other-language text, the report choice and report labels, verbatim TextFields, unchanged rules, facts, membership and stored quantitation, refusals with the project untouched, a byte-for-byte second run |
| `--test-denovo-engine` | Core retained selection/review-table contracts and existing reader/reconciliation/source-aware fixtures |
| `--test-project-formats` | Schema contract and existing versioned project round-trip/refusal fixtures |
| `--test-inputs` | Real-data argument-selection contract, without choosing Desktop fallbacks |
| `--test-operations` | Core outcomes, progress, cancellation and the owned native-child fixture |
| `--test-busy` | App operation host, running-command cancellation, prior file bytes and guarded publication |
| `--test-crash-handler` | [Crash reporting](ERROR-LOGS.md): isolated dispatcher/task/domain faults, report privacy/failure handling, native notice buttons and Help folder action |
| `--test-shell-dialogs [--after-busy]` | Browse callers, folder preference, accept/cancel, owned windows and headless messages; optional busy-group setup first |
| `--test-clustering-diagnostic-shell [fresh-output-dir]` | Analysis action, progress/Cancel guards, actual native reports on read-only saved FCF/FQPROJ fixtures and repeat packet parity |
| `--test-clustering-results` | Typed clustering/redundancy results and native synthetic fixtures |
| `--test-identity-study` | Probe parser and grid-versus-probe interpretation |
| `--test-results` | Results view-model readiness and export choices |
| `--test-family-world` | The family world's crediting rule, species removal, the B1 verdict bars, D11 and the B5 pass with its export, on a hand-made world |
| `--test-ui-icons` | No emoji in product source, escaped/entity regressions and Fluent glyphs in both themes |
| `--test-ui-colors` | Literal/fixed-factory color guard with Tokens/ChartPalette sources and the explicit protected export-only PresentationFigures exception |
| `--test-import-walk-layout [output]` | Z12p2f1 native workbook-map, preview, columns, decisions and subclass layout checks in both themes at standard/minimum size; captures, full-cell tips, merged headings and unchanged source/project data |
| `--test-keyword-command` | Single keyword command, empty review, Cancel and accepted-setting retention |
| `--test-review-wait` | Dispatcher completion beyond the former load timeout, original fault/cancellation and synchronization context retention |
| `--test-ui-wording` | Current curation/shell Help paths, family overview and lock instructions, retired-screen names, tooltip length and retained report/Help facts |
| `--test-look-copy-preservation` | Scoped published-Help comparison negative controls, exact case and numeric boundaries |
| `--prove-look-style-roles <frozen-source> <role-map> <new-output> <date-timestamp>` | Twenty-four explicit De novo role mappings, old/current values, native resolved properties and actual consumers in both themes |
| `--probe-look-home-styles <new-output> [--negative-control]` | Native Home action/state checks, resolved style values and off-screen captures in both themes; optional planted lost-enablement regression; no focus or ledger closure by screenshot |
| `--look-finish-focus <new-output> <date-timestamp>` | Native focus-state/template paint checks for four input types, both themes, three DPIs, without taking focus; creates a synthetic keyboard-check project |
| `--look-finish-gallery <existing-native-capture-dir>` | Native review sheets assembled from unchanged C14 source PNGs; originals stay intact |
| `--prove-look-app-tokens <frozen-source> <new-output> <date-timestamp>` | Explicit frozen/current application palette roles and named native Home consumers in both themes; unsupported roles stay OPEN |
| `--prove-look-copy <frozen-source> <native-audit> <new-output> <date-timestamp> [LK-prefix]` | Exact OPEN help/tooltip cohort, native published Help and named-tooltip comparisons, 200-row LK register batches |
| `--refresh-look-registers <frozen-source> <new-output> <date-timestamp>` | Regenerates all five existing LK copy/style registers from their fixed ordered IDs, with no audit or hand preparation; leaves unsupported rows unproved |
| `--test-look-refresh-cohort` | Fixed-cohort selection and refusal of duplicate, unknown, empty or differently identified inputs |
| `--test-chart-themes [output-dir]` | Seven hosted chart types, live token refresh, contrast, subscription lifetime and frozen Light palette pins; labelled synthetic chart captures |
| `--test-evidence-task-scope [output-dir]` | Supplied task facts, editable scope, cancellation, native confirmation and both-theme synthetic captures |
| `--test-report-study-boundary` | Report-only operation ownership, retained Core models and screen dependencies |
| `--report-study-snapshot <new-output-dir>` | Six native synthetic text/PNG fixtures for source-move parity |
| `--test-architecture-group-split [output-dir]` | Native per-key split choices, retained bulk choice, unsplit members staying together, exact recipe replay and optional synthetic captures |
| `--test-curation-view` | Persistent table, accession/full identifier, hidden defaults and native annotation edit/Undo |
| `--test-curation-layout` | Retained chrome, tooltips and ancestor-clipping regression |
| `--test-evidence-coverage-ui [output-dir]` | Recorded query-residue coverage, missing legacy facts, bounded display and native rule line |
| `--test-database-gap [output-dir]` | Stored Core family parts/global buckets, sparse evidence, exact CSV/FASTA, offline reopen and native Results export routes |
| `--test-results-tooltips [fresh-output date-timestamp]` | Two-sentence shared/normalization/chart tips retain every fact and dynamic default; optional semantic preservation receipts |
| `--database-gap-screens <project.fqproj> <fresh-output> [--negative-fingerprint]` | Capture/export the stored table; a stored-world project must enable FASTA, and refusal fails the command |
| `--test-database-gap-refusal <project.fqproj> <fresh-output>` | Native child plants the old fingerprint and must fail the availability gate without writing FASTA or changing input bytes |
| `--test-database-gap-lengths <fresh-output>` | Whole native length chooser, result/CSV/FASTA consistency, repeated bytes, project roundtrip and shell Save/Cancel |
| `--database-gap-lengths-screens <project.fqproj> <fresh-output> [--require-default]` | Real stored length table in both themes, native CSV/FASTA choices and byte repeats; input unchanged. Default proof requires an unselected Core default8 and stored table8, exact FASTA sequences and a native values snapshot |
| `--prove-results-interactions <fresh-output> <date-timestamp>` | Native Results controls, displaced handlers, deterministic exports and observation receipts |
| `--prove-results-members <frozen-root> <fresh-output> <date-timestamp>` | Shared scoped member comparison for assigned Results and quantitation declarations; changed members stay open |
| `--prove-results-runtime <frozen-root> <own-frozen-host> <fresh-output> <date-timestamp> [--negative-control]` | Native frozen/current summary, CSV, User-header and chart-byte comparisons with repeated outputs and per-row receipts |
| `--prove-results-export-facts <frozen-root> <fresh-output> <date-timestamp>` | Native execution receipts for 57 empty/export facts, cancelled choosers, CSV/PNG IO failures and complete/incomplete evidence packs |
| `--results-runtime-snapshot <fresh-json-path>` | Shared native frozen/current synthetic presentation values; not scientific result generation |
| `--test-quantitation-panel [output-dir]` | Full XIC first, conditional source options, retained selectors and both-theme native captures |
| `--test-curation-quantitation` | Full-XIC column, denominator changes, shared policy and unavailable-TIC fallback |
| `--test-curation-operations` | Shared host queue/cancel paths, staged PatternLab publication, stale membership, browse preferences and headless refusal |
| `--test-curation-streaming-contract [output-dir]` | Canonical old-string/stream byte and hash parity, detached-copy cleanup, legacy encodings and counted import-fingerprint reuse |
| `--test-compact-curation [output-dir]` | Old indented FCF read, compact rewrite with identical objects, exact string/stream/project-entry bytes and verified SHA-256 |
| `--test-recipe-copies [output-dir]` | Format-2 recipe references only for byte-identical copies, detached history, unequal/null/empty preservation, malformed references and native replay |
| `--test-curation-format2-composition [output-dir]` | Every shipped format-2 part active on one synthetic curation: lossless round trip, each part shortens the wire, verified project save and reopen, and a second save writes the same stored bytes |
| `--test-family-view` | Native family selection, name editing, accessible locks, Undo, production-share projection and 39,996-family virtualization |
| `--test-architecture-group-split [output-dir]` | Native per-key split choices, retained bulk choice, unsplit members staying together, exact recipe replay and optional synthetic captures |
| `--test-report-study-boundary` | Report-only operation ownership, retained Core models and screen dependencies |
| `--report-study-snapshot <new-output-dir>` | Six native synthetic text/PNG fixtures for source-move parity |
| `--shell-checks` | Shell navigation, saving, preferences, Build/Quantify integration, secondary views and the workflow names check |
| `--test-shell-workflow` | Current workflow Help routes and retained quantitation facts through the shell status checks |
| `--test-shell-evidence-cancel` | Shared Cancel reaches active protein/panel HTTP requests; staged publication, failure and late Cancel |
| `--feature-ledger-check` | Inventory, row coverage, dispositions and guard regressions |
| `--test-clustering-improvements` | X12 paired-letter, component-veto, native parse and contaminant diagnostic guards |
| `--clustering-improvements <document> <FASTA> <output> <identity> [--small-exhaustive]` | Real-data diagnostic candidates; no product numerical change; bounded all-pairs only |
| `--clustering-improvements-replay <document> <FASTA> <packet> <output> <identity> [--small-exhaustive]` | Recompute a report from recorded native alignments after exact input/executable fingerprint checks |
| `--feature-ledger-release-check` | Same inventory with all retained rows required VERIFIED; OPEN rows intentionally fail |
| `--test-ledger-evidence` | Adversarial receipt, source/artifact hash, assertion and render checks |
| `--test-ledger-declarations` | Exact named-XAML and C# member comparison checks |
| `--test-shell-metadata` | Compiled shell-metadata and isolated Home-event comparison guards; included in the ordinary ledger guard |
| `--test-shell-message-frames [--negative-control]` | Exact frozen handler/message/dialog frames, contributing literals and complete file-filter groups; optional planted wrong-path binding |
| `--test-shell-sepro-fixture <fresh-output.sepr2>` | Owned synthetic package round trip through the actual vendor serializer; no collaborator data or spectra |
| `--test-shell-proof-windows` | Before-Show geometry plus actual off-screen HWND, nonactivation and no-taskbar proof |
| `--test-grid-copy` | Existing native GridCopy context-menu and row/column Copy routines with fake clipboard/browser seams |

## Screens and UI metadata

These commands create native WPF client captures or labelled synthetic fixtures, not scientific deliverables. The broad harness accepts read-only real inputs; focused producers state their fixture scope in their logs.

| Syntax after `$testExe` | Source |
|---|---|
| `--screens <output-dir>` | [ScreenHarness.cs](../FamilyQuant.Tests/ScreenHarness.cs) |
| `--curation-screens <new-output-dir> <input.fcf>` | [Program.CurationScreens.cs](../FamilyQuant.Tests/Program.CurationScreens.cs); four native client captures with input hash |
| `--family-view-screens <new-output-dir> <input.fcf>` | Same producer with a family selected; selection and visible member count recorded |
| `--busy-screens <output-dir>` | [Program.BusyOperations.cs](../FamilyQuant.Tests/Program.BusyOperations.cs); six synthetic overlay states in both themes |
| `--test-busy-logo <fresh-output>` | [Y7 shared wait screen](Y7-BUSY-SCREEN.md); native storyboard start/stop/Cancel, reduced motion, three DPIs, secondary-window routes, bounded cost probe and captured animation preview |
| `--shell-menu-screens <output-dir>` | [Program.StandardMenu.cs](../FamilyQuant.Tests/Program.StandardMenu.cs) |
| `--start-page-screens <output-dir>` | [Program.HomeStart.cs](../FamilyQuant.Tests/Program.HomeStart.cs) |
| `--shell-save-screens <output-dir>` | [Program.ShellSaving.cs](../FamilyQuant.Tests/Program.ShellSaving.cs) |
| `--shell-window-screens <output-dir>` | [Program.ShellWindowPreferences.cs](../FamilyQuant.Tests/Program.ShellWindowPreferences.cs) |
| `--build-family-screens <output-dir>` | [Program.BuildFamiliesScreen.cs](../FamilyQuant.Tests/Program.BuildFamiliesScreen.cs) |
| `--quantify-screens <output-dir>` | [Program.QuantifyViewModel.cs](../FamilyQuant.Tests/Program.QuantifyViewModel.cs) |
| `--quantify-shell-screens <output-dir>` | [Program.QuantifyShell.cs](../FamilyQuant.Tests/Program.QuantifyShell.cs) |
| `--results-screens <output-dir> [project.fqproj]` | [Program.ResultsViewModel.cs](../FamilyQuant.Tests/Program.ResultsViewModel.cs) |
| `--denovo-screens <output-dir>` | [Program.DeNovoScreens.cs](../FamilyQuant.Tests/Program.DeNovoScreens.cs) |
| `--homology-results-screens <output-dir>` | [Program.HomologyResultScreens.cs](../FamilyQuant.Tests/Program.HomologyResultScreens.cs) |
| `--secondary-screens <output-dir>` | [Program.SecondaryWindows.cs](../FamilyQuant.Tests/Program.SecondaryWindows.cs) |
| `--grouping-review-screens <output-dir> [evidence.fcf]` | [GroupingReviewScreens.cs](../FamilyQuant.Tests/GroupingReviewScreens.cs); merged keyword/evidence/architecture review captures |
| `--import-guide-screens <output-dir> [--dark]` | [Program.ImportGuideScreens.cs](../FamilyQuant.Tests/Program.ImportGuideScreens.cs); the fourteen Import family list wizard pictures at 1366 x 768 for the Help chapter and the website, on the neutral six-sheet example workbook read the way File > Import family list reads it (Review your workbook first, each part opened from it, subclass review, Accept and import) with an invented project that stores Pfam domains; the workbook it imports is written under the output folder |
| `--logo-assets <output-dir> [--preview=<preview.png>]` | [LogoAssets.cs](../FamilyQuant.Tests/LogoAssets.cs); target scratch before replacing tracked assets |
| `--shell-save-smoke <input.fcf> <output.fqproj>` | [Program.ShellSaving.cs](../FamilyQuant.Tests/Program.ShellSaving.cs); verified curation-only persistence, no RAW reproduction |
| `--evidence-recipe-replay-check <recipe-bearing.fcf>` | [Program.ProteinDomains.cs](../FamilyQuant.Tests/Program.ProteinDomains.cs) |

Companion options for `--screens` are `--screen-fcf <input.fcf>`, `--screen-project <input.fqproj>`, `--screen-system` and `--screen-shell-status`. They are not independent commands. See the [capture guide](../FamilyQuant.Tests/SCREENS.md) for the matrix and provenance.

## Frozen parity and generated inventory

| Syntax after the selected executable | Scope/source |
|---|---|
| `--golden <stored.fqproj> <frozen-snapshot-dir> <output-dir>` | Four production export byte comparisons; [GoldenNumbers.cs](../FamilyQuant.Tests/GoldenNumbers.cs) |
| `--golden-verify <stored.fqproj> <frozen-snapshot-dir> <existing-output-dir>` | Verify source and compare existing exports without generating a new pack |
| `--golden-record <stored.fqproj> <empty-snapshot-dir> <output-dir>` | Snapshot-owner maintenance only, through [ReferenceGoldenHost](../FamilyQuant.Tests/ReferenceGoldenHost/ReferenceGoldenHost.csproj) with frozen assemblies; current App is rejected and existing snapshots are never replaced |
| `--feature-ledger-generate <frozen-source-root> <scratch-root>` | [FeatureLedger.cs](../FamilyQuant.Tests/FeatureLedger.cs); writes `scratch-root/docs`, never scan moving product source |
| `--feature-ledger-prove <fresh-output> <date-timestamp>` | Native observation-specific storage/source proofs and register, no ledger edit |
| `--feature-ledger-evidence-import <register> <output> [--replace-existing]` | Validate receipts, preserve an explicitly replaced register and apply evidenced states |
| `--feature-ledger-evidence-import-batch <output> <register1> [<register2> ...] [--replace-existing]` | Import in order with the same guards, atomic refusal and one final report |
| `--test-ledger-import-batch` | Check ordered replacement and atomic batch refusal with synthetic validator inputs |
| `--ledger-apply-rulings <fresh-output> <date>` | Apply the five pinned Paulo rules (wording rules, the rule-4 group ruling and rule-5 message rows) to listed TSV rows; compiled App/Core/Help text witnesses, visual Style/Setter anchors, adversarial guards and remaining review list; [scope](LEDGER-RULINGS.md) |
| `--feature-ledger-evidence <output>` | Read-only counts by kind, source mappings and reproducible 50-row sample |
| `--feature-ledger-kind-review <kind> REOPENED/ACCEPTED <reviewer> <reason> <date> <output>` | Independent D13 kind-review decision and whole-kind reopening |
| `--ledger-declaration-compare <frozen-root> <current-root> <fresh-output> <step> <source-prefix> <date>` | Frozen/current explicit XAML property comparisons and kind receipts |
| `--ledger-assay-compare <frozen-root> <owner-map> <output> <step> <date>` | Shared C# member comparisons for the exact M22 OPEN cohorts; all nonmatches retained |
| `--ledger-assay-cohort <frozen-root> <selection.json> <output> <step> <date>` | Scoped shared declaration comparisons; [receipt scope](ASSAY-LEDGER.md) |
| `--ledger-assay-cache <frozen-root> <output> <date> [--negative-control]` | Frozen/current native cache wire and staging checks; frozen host build required |
| `--assay-cache-snapshot <output>` | Shared synthetic native cache fixture; fresh output required |
| `--test-assay-spectrum-properties`, `--test-assay-build-workflow`, `--test-assay-figure-gaps` | Frozen property, handler and native producer receipt guards |
| `--assay-view-snapshot spectrum/build <output>`, `--assay-build-output-snapshot <output>`, `--assay-figure-gap-snapshot <output>` | Native view, clustering/redundancy and synthetic figure fixtures; fresh output |
| `--ledger-assay-spectrum-properties <frozen-root> <output> <date> [--negative-control]`, `--ledger-assay-build-workflow`, `--ledger-assay-figure-gaps` (same arguments) | Native columns, [Build workflow](N6H-USEARCH.md) and [producer gaps](N6J-PRODUCERS.md) against frozen reference |
| `--ledger-core-relocation <frozen-root> <fresh-output> X5/X7 <date> [member-mappings.json]` | Scoped complete Core member comparisons, exact frozen hashes, retained source/checker snapshots and per-row gaps; [guide](CORE-RELOCATION-LEDGER.md) |
| `--ledger-shell-compare <frozen-root> <fresh-output> <date>` | SH and C1 exact declarations/member tokens; separate candidate registers, unproven rows kept OPEN |
| `--ledger-storage-runtime <frozen-root> <fresh-output> <date> [--negative-control]` | Public project reader/writer schema, codec and refusal observations; [runtime guide](CORE-RUNTIME-LEDGER.md) |
| `--ledger-xic-runtime <frozen-root> <fresh-output> <date> <stored-project> <validated-cache> [--negative-control]` | Native XIC refusal/source/completion facts plus bounded validated cache replay; [runtime guide](CORE-RUNTIME-LEDGER.md) |
| `--ledger-xic-messages-runtime <frozen-root> <fresh-output> <date> <stored-project> [--negative-control]` | J15 detector refusal/cache/live progress, native CSV outcomes and empty-run filename receipts; [guide](XIC-MESSAGES-LEDGER.md) |
| `--ledger-secondary-compare <frozen-root> <native-master-audit> <fresh-output> <date> [--negative-control]` | Shared exact secondary declarations from native OPEN master IDs; [guide](SECONDARY-LEDGER.md) |
| `--ledger-secondary-runtime <frozen-root> <native-master-audit> <frozen-app> <fresh-output> <date> [--negative-control]` | Native frozen/current secondary values and interactions; [guide](SECONDARY-LEDGER.md) |
| `--ledger-secondary-interactions <frozen-root> <native-master-audit> <frozen-app> <fresh-output> <date> [--negative-control]` | Native Quantify/close, identity chooser and injected GridCopy IO/modifier contracts; [guide](SECONDARY-LEDGER.md) |
| `--ledger-file-contracts <native-audit> <frozen-app> <fresh-output> <date> [--negative-control]` | Actual frozen/current FCF and CSV writes, partition/homology export routes, and explicit unproved format rows; [guide](FILE-CONTRACT-LEDGER.md) |
| `--test-wording-tsv <fresh-output>` | Leading quotes, embedded quotes and escaped multiline fields roundtrip through both shared-list readers |
| `--ledger-curation-file-contracts <native-audit> <frozen-app> <fresh-output> <date> [--negative-control]` | Native curation CSV choosers/files and real no-decoy engine refusal; [guide](CURATION-FILE-CONTRACTS.md) |
| `--ledger-input-file-contracts <frozen-app> <trusted-SEPro> <fresh-output> <date>` | Paired PLP, SEPro and FCF input choosers/readers on a private native desktop; [guide](INPUT-FILE-CONTRACTS.md) |
| `--ledger-floater-behaviour <frozen-source> <frozen-app> <scope-json> <fresh-output> <date> [--negative-control]` | Paired native prerequisite, build, lock, PLP and project behavior for the fixed 22-row cohort; [guide](FLOATER-BEHAVIOUR.md) |
| `--test-quantify-close` | Native styled Close button, modal result, retained result and no-focus checks in both themes; included in shell/quick checks |
| `--secondary-wording-append <native-proof-output> <wording.tsv>` | Append native changed-wording candidates for Paulo; no semantic proof or ledger-state change |
| `--secondary-box-audit <native-ledger-audit> <wording.tsv> N6k/N6l <output>` | Verify each retained box row has native proof or a lane wording entry; never changes ledger state |
| `--prove-denovo-ledger <frozen-source-root> <fresh-output> <date>` | Scoped exact De novo declarations, retained snapshots and ledger receipts in batches of 250; [guide](DENOVO-PRESERVATION.md) |
| `--prove-denovo-runtime <frozen-source-root> <frozen-app-folder> <fresh-output> <date>` | Native frozen/current controls and resolved values across both themes and three legacy sources |
| `--prove-denovo-workflows <frozen-source-root> <frozen-app-folder> <fresh-output> <date>` | Native frozen/current projection, reconciliation, binding and legacy export fixtures; C13 style handoff |
| `--prove-denovo-refusals <frozen-source-root> <frozen-app-folder> <fresh-output> <date>` | Native parser/refusal callback feedback, homology setting restoration, formatting and file-name lookup comparisons |
| `--prove-denovo-commands <frozen-source> <frozen-app> <trusted-sepr2> <fresh-output> <date>` | Actual old/current command/data/status and native chooser/export success/cancel/failure receipts; 41-row semantic fact inventory |
| `--prove-denovo-results-export <frozen-source> <frozen-app> <fresh-output> <date> [--negative-control]` | Whole-screen native source/Help and Results assignment export interactions; private desktop, selected CSV bytes, state retention and cancellation |
| `--isolated-native-proof <native-proof-command> <arguments...>` | Private, never-selected Windows desktop for native-dialog proof commands; the dialog proof entry points isolate automatically |
| `--prove-threeway <frozen-source> <frozen-app> <fresh-output> <date>` | Frozen/current three-way numeric/CSV and actual Save/cancel, empty/positive window states in two cultures on the private desktop |
| `--denovo-command-probe <frozen-app> <trusted-sepr2> <fresh-output>` | Actual command trace without ledger import |
| `--native-dialog-probe <fresh-output>` | Owned-process native Open/Folder/Save selection driver check |
| `--ledger-shell-compare <frozen-root> <fresh-output> <date>` | SH and C1 exact declarations/member tokens; separate candidate registers, unproven rows kept OPEN |
| `--ledger-core-relocation <frozen-root> <fresh-output> X5/X7 <date> [member-mappings.json]` | Scoped complete Core member comparisons, exact frozen hashes, retained source/checker snapshots and per-row gaps; [guide](CORE-RELOCATION-LEDGER.md) |
| `--ledger-text-preserved <frozen-root> <fresh-output> <date>` | N6a: closes OPEN rows whose frozen literal is compiled into 2.0 (IL and BAML), in the same feature (PDB file, relocation, reviewed mappings, class), reachable from the entry point; never export/storage or format kinds; dead-code control; one kind receipt per kind; [guide](TEXT-PRESERVED-LEDGER.md) |
| `--ledger-xic-runtime <frozen-root> <fresh-output> <date> <stored-project> <validated-cache> [--negative-control]` | Native XIC refusal/source/completion facts plus bounded validated cache replay; [runtime guide](CORE-RUNTIME-LEDGER.md) |
| `--shell-metadata-snapshot <frozen-root> <inventory> <fresh-output.json>` | Same native metadata helper in current and frozen hosts; assigned views remain unshown |
| `--ledger-shell-native <frozen-root> <frozen-host.exe> <fresh-output> <date> [C1-cohort-register]` | Execute compiled SH/C1 metadata and isolated Home clicks; own candidate registers and complete comparison gaps |
| `--prove-shell-main <frozen-root> <fresh-output> <date>` | Native MainWindow routes, synthetic file writes/refusals and captured dialog/report frames; own SH-main-routes candidate register |
| `--prove-curation-actions <frozen-root> <own-frozen-host> <fixed-audit.json> <fresh-output> <date> [--negative-control]` | Native curation handlers, annotation FCF/CSV roundtrip with unchanged shares, executed chooser filters/defaults and CSV writes/refusals; complete frozen/current CSV comparison in two cultures; own SH-curation-actions candidate, fixed OPEN cohort only |
| `--prove-shell-execution3 <frozen-root> <frozen-app> <trusted-sepr2> <fixed-execution.json> <fresh-output> <date> [--negative-control]` | Own SH-execution3 twenty-row packet: real frozen/current De novo button actions and native choosers/CSV exports, contaminant/decoy accession handling, and actual no-decoy identity-search refusal; private desktop never selected |
| `--prove-shell-behaviour <frozen-root> <frozen-app> <behaviour.json> <fresh-output> <date>` | Own SH-behaviour scoped native UI/contract comparisons with per-row supported or explicit OPEN outcomes; private desktop never selected |
| `--prove-shell-behaviour2 <frozen-root> <frozen-app> <behaviour2.json> <fresh-output> <date>` | Same native route restricted to the final sixteen-row scope, with actual menu command activation, Apply gating, export guards, cache artifacts and redundancy completion |
| `--prove-shell-behaviour3 <frozen-root> <frozen-app> <scope.json> <fresh-output> <date>` | Own SH-behaviour3 packet for the empty-import reconciliation guard; fresh native controls, exact complete refusal and unchanged empty state, isolated from earlier import cases |
| `--curation-export-snapshot <fresh-json>` | Shared current/frozen synthetic CSV and retained User sorting/counter values; no RAW computation |
| `--shell-review-wording <review-gaps.tsv> <shared-wording.tsv> <matching-native-main-packet> <fresh-output> <date>` | Generate every requested/previous own list row from compiled/native feature text or the exact `no current equivalent` decision with a reason; never changes dispositions |
| `--check-shell-review-list <review-gaps.tsv> <wording.tsv>` | Reject missing rows, empty values/reasons and unresolved angle-bracket placeholders in the reviewed cohort |
| `--word-grouping-snapshot <input.fcf-or-fqproj> <output.txt>` | [WordGroupingSnapshot.cs](../FamilyQuant.Tests/WordGroupingSnapshot.cs), also linked into frozen host |
| `--chart-export-snapshot <output-dir>` | [ChartExportSnapshot.cs](../FamilyQuant.Tests/ChartExportSnapshot.cs), synthetic chart parity fixtures |
| `--clustering-snapshot <input.fasta> <output.tsv> <integer-identity> <fast-or-exhaustive>` | [ClusteringSnapshot.cs](../FamilyQuant.Tests/ClusteringSnapshot.cs) |
| `--dependency-file-check <real.raw> <real.xic2> <new-report.json>` | [Program.Dependencies.cs](../FamilyQuant.Tests/Program.Dependencies.cs); read-only input-opening check |
| `--clustering-export-fcf <input.fcf> <new-output.fasta>` | Same helper, ordered stored-sequence export; never replaces an existing output |
| `--clustering-verify-fcf <input.fcf> <existing-export.fasta>` | Same helper, verifies every identifier/sequence and EOF |
| `--identity-search-study <input.fasta> <empty-output-dir> <fast-or-exhaustive>` | [IdentitySearchStudy.cs](../FamilyQuant.Tests/IdentitySearchStudy.cs); use the bounded study scope, not a new Viperidae exhaustive run |

The frozen golden comparison used by this lane is:

```powershell
& $testExe --golden D:/manuscritanalysis/familyquant/devdata/Desktop_FamilyQuant/BrProt_Talk/all+DeepNovo/scientific_results.fqproj D:/FamilyQuant-data/golden D:/FamilyQuant-data/out-shell/HK1/golden
```

Choose a fresh lane-owned output for a new validation. This reads a stored project and writes scratch exports. A `4/0/0` result proves those four files match the frozen snapshot; it does not prove fresh extraction or update a reference hash.

## Evidence checkers

Optional positional values following each flag override its native defaults. These are dataset-specific checks; use the
same baseline/provenance packet as the owning scientific step. Some fetch live data or run long native searches. Input
and output must be separate. None is executed merely to maintain this catalog.

| Syntax after `$testExe` | Source and prerequisites |
|---|---|
| `--evidence-storage-check [input.fcf] [reference.tsv] [report.json]` | [EvidenceStorageCheck.cs](../FamilyQuant.Tests/EvidenceStorageCheck.cs) |
| `--evidence-task-check <evidence.fcf> <new-report.json>` | [Program.EvidenceTask.cs](../FamilyQuant.Tests/Program.EvidenceTask.cs); read-only live taxonomy discovery, native JSON report |
| `--evidence-task-header-audit <input.fcf-or-fqproj> <new-report.json>` | Production header-parser audit, joined-taxon counts, input byte hash and refusal boundary; no fetch or save |
| `--evidence-delivery prepare/split/create ...` | [Program.EvidenceDelivery.cs](../FamilyQuant.Tests/Program.EvidenceDelivery.cs); [native delivery syntax](EVIDENCE-DELIVERY.md) |
| `--evidence-coverage-check <prepared.fcf> <applied.fcf> <new-output-directory> [existing-capture-directory]` | [Program.EvidenceCoverage.cs](../FamilyQuant.Tests/Program.EvidenceCoverage.cs); native capture or deterministic offline replay, without applying a counterfactual |
| `--family-world-fetch <input.fcf> <new-output.fcf> <confirmed-scope>` | [Program.FamilyWorldNative.cs](../FamilyQuant.Tests/Program.FamilyWorldNative.cs); live fetch, size report and offline byte proof |
| `--evidence-fetch-check [input.fcf] [reference.tsv] [output.fcf]` | [EvidenceFetchCheck.cs](../FamilyQuant.Tests/EvidenceFetchCheck.cs); live fetch |
| `--evidence-fetch-verify [input.fcf] [reference.tsv] [existing-output.fcf]` | Same helper, verifies the existing native evidence copy |
| `--reference-panel-check [evidence.fcf] [output-dir]` | [ReferencePanelCheck.cs](../FamilyQuant.Tests/ReferencePanelCheck.cs); live panel and validation |
| `--refresh-panel [searched.fcf] [new-output.fcf]` | Same helper, refetches panel and checks stored-search currency |
| `--nearest-reviewed-check [evidence.fcf] [reference.tsv] [output-dir]` | [NearestReviewedCheck.cs](../FamilyQuant.Tests/NearestReviewedCheck.cs) |
| `--nearest-reviewed-full [panel.fcf] [new-output.fcf]` | Same helper, full scoped search and stored copy |
| `--evidence-classifier-check [searched.fcf] [report.json] [scope-terms]` | [EvidenceClassifierCheck.cs](../FamilyQuant.Tests/EvidenceClassifierCheck.cs); current stored search required |
| `--evidence-architecture-check [searched.fcf] [report.json] [scope-terms]` | Same helper, architecture suggestions |
| `--evidence-apply-check [searched.fcf] [report.json] [scope-terms]` | Same helper, explicit apply/undo/reopen checks in separate outputs |
| `--evidence-session-apply-check [searched.fcf] [report.json] [scope-terms]` | Same helper, session preparation and recipe replay |
| `--family-world-lengths [project.fqproj] [output-dir] [world.fcf] [reference.fqproj]` | [FamilyWorldLengthsCheck.cs](../FamilyQuant.Tests/FamilyWorldLengthsCheck.cs), B10: every minimum tag length from one search against an analysis at each length alone, timed, with CSVs of the per-length estimate, what each step down in length adds, and the known-answer halves at 7, 8 and 9. A world file (B4's `.fcf`) replaces the world the project stores, for a project that stores none. A reference project's stored table must come back by choosing its length in this project's stored result (B10b: choosing 9 gives B6's table) |
| `--family-world-report [project.fqproj] [output-dir]` | [FamilyWorldReport.cs](../FamilyQuant.Tests/FamilyWorldReport.cs), the stored family-world table, printed and exported with known-answer right/landed/total CSV per stored tag length |
| `--family-sensitivity <computed.fqproj> <fresh-outdir> [--compare <computed.fqproj>]` | S6 (desk M25): the Results screen's shared-peptide sensitivity table, calculated in the real window off screen by its own Calculate (or Compare saved project with the given file), so the app's attribution is used, never a default-options fallback (D158); Save As writes sensitivity.fqproj with the stored study; family_sensitivity.csv is FamilySensitivityTable.BuildCsv of the study read back from that copy; summary.txt; inputs hashed before and after; no window may reach the desktop |
| `--test-family-sensitivity-command` | S6 known answers on synthetic computed projects: the stored study in the saved copy with every policy, the CSV equal to the table's own CSV, a byte-for-byte second run, --compare as the second variant, unchanged inputs, and the refusals (output not fresh, no quantitation, wrong arguments) |
| `--family-world-check [project.fqproj] [world.fcf] [output-dir]` | [FamilyWorldCheck.cs](../FamilyQuant.Tests/FamilyWorldCheck.cs); B1 gate, gate study, B5 product pass under D11 and B6 per-family errors; live taxonomy lists in output |
| `--coherence-check [panel.fcf] [classes.tsv] [output-dir]` | [CoherenceCheckRun.cs](../FamilyQuant.Tests/CoherenceCheckRun.cs) |
| `--motif-check [evidence.fcf] [classes.tsv] [expected.tsv] [output-dir]` | [MotifCheckRun.cs](../FamilyQuant.Tests/MotifCheckRun.cs) |
| `--left-out-check [searched.fcf] [baseline.csv] [classes.tsv] [output-dir] [scope-terms]` | [LeftOutCheckRun.cs](../FamilyQuant.Tests/LeftOutCheckRun.cs) |
| `--validation-check [searched.fcf] [baseline.tsv] [frozen-evidence.tsv] [output-dir]` | [ValidationCheckRun.cs](../FamilyQuant.Tests/ValidationCheckRun.cs) |
| `--science-gate-list [searched.fcf] [classes_all.tsv] [output-dir] [scope-terms]` | [ScienceGateListRun.cs](../FamilyQuant.Tests/ScienceGateListRun.cs); sibling `classes.tsv` also required |
| `--evidence-operations-check [panel.fcf]` | [EvidenceOperationsCheck.cs](../FamilyQuant.Tests/EvidenceOperationsCheck.cs); live fetch/search and cancellation, not an ordinary fixture pass |

The B1 family-world gate checks known answers without the sample's species (and, ungated, its genus)
and coverage of the unattributed de novo envelope.
B5 writes `family_world_pass.csv`. B6 writes per-family errors to `family_world_errors.csv`,
stores them in a project copy and reads them back.

Quote semicolon-separated scope text, for example `'Toxin;venom gland'`.

## Scientific and presentation lanes retained for their owners

These entries remain discoverable because they are real dispatch paths, not because housekeeping authorizes running
them. They can write data, caches, figures and study packets at their existing configured destinations. Presentation
inputs and canonical slide PNGs remain protected. Read the linked producer and select the exact source/cutoff packet
before an authorized run.

| Flag and invocation convention | Source/scope |
|---|---|
| `. . <deNovoRoot> <acquisitionRoot> --talk-figures` | [TalkFigures.cs](../FamilyQuant.Tests/TalkFigures.cs); complete RAW-backed pack |
| `. . <deNovoRoot> <acquisitionRoot> --talk-only-plus-deepnovo` | Same producer, one exact source variant |
| `. . <deNovoRoot> <acquisitionRoot> --talk-variants` | Same producer, configured source variants and comparison |
| `. . <deNovoRoot> <acquisitionRoot> --talk-source-venn` | Same producer, source-union Venn lane |
| `. . <deNovoRoot> <output-dir> --sweep-figure` | Same producer, CSV-based score sweep |
| `. . <deNovoRoot> <output-dir> --agreement-figure` | Same producer, precursor agreement |
| `. . <deNovoRoot> <output-dir> --score-scatter-figure` | Same producer, caller-score scatter |
| `. . <project.fqproj> <output-dir> --accepted-score-scatter` | Same producer, persisted accepted-call scatter |
| `. . <deNovoRoot> <output-dir> --score-distribution-figure` | Same producer, source-specific score histogram |
| `. . <deNovoRoot> <output-dir> --set-novelty-figure` | Same producer, set novelty |
| `. . <deNovoRoot> <acquisitionRoot> --overlap-study` | [Program.cs](../FamilyQuant.Tests/Program.cs), real reconciliation study |
| `. . <deNovoRoot> <acquisitionRoot> --short-psm-peaks-table` | [ShortPsmPeaksTable.cs](../FamilyQuant.Tests/ShortPsmPeaksTable.cs), writes its table beside the acquisition data |
| `. . <deNovoRoot> <acquisitionRoot> --charge-audit` | [ChargeAudit.cs](../FamilyQuant.Tests/ChargeAudit.cs), RAW-recorded metadata audit |
| `. . <deNovoRoot> <acquisitionRoot> --three-way-audit` | [ThreeWayAudit.cs](../FamilyQuant.Tests/ThreeWayAudit.cs), identification audit |
| `. . <project.fqproj> <curation.fcf-or-dot> <output-dir> --attribution-rule-study` | [AttributionRuleStudy.cs](../FamilyQuant.Tests/AttributionRuleStudy.cs), homology sensitivity study without RAW |

`--operation-native-wait <marker-path>` is an internal child-process fixture, not an operator check. The operation suite launches and cancels its exact owned child. It deliberately waits when invoked alone.

The guarded `build_scientific_deck.mjs` is a historical, deprecated producer with obsolete external/source paths. It is not a current build command and is not repaired or run by housekeeping.

## Generated-ledger status

The committed scan is a frozen-source inventory, not a scan of current view names.
It contains 5,756 observations from 104 source files: 2,009 KEEP, 3,451 IMPROVE
and 296 Paulo-approved DROP. N5's first native proof pass proposes 72 VERIFIED retained
rows and leaves 5,388 OPEN; the retirements remain APPROVED_DROP. The proposal still
requires the independent review sample and merge gate. The evidence audit reports the
current counts and rejects stale receipts. A missing old handler name is not proof of loss.

Regenerate into scratch with the published command and compare both ledger files against the checkout and the Git blobs
separately. On the audited Windows checkout both regenerated files are byte-identical to the working files; the scan
JSON differs from its LF Git blob only by CRLF newlines, and normalized content is identical. The Markdown is also
byte-identical to its Git blob. Never overwrite acceptance evidence or scan moving source to make the counts pass. The
release check intentionally fails while retained rows remain OPEN.

Housekeeping source-path audit: of the retained observations, 3,446 still have their original source path and 2,014 come
from sources relocated to Core. Of the 104 frozen source files, 37 remain at their original path, 66 map to Core, and
the removed `GroupingType.cs` has no observation rows. These are source-location categories, not VERIFIED feature
mappings. Twenty-one old handler-name observations are absent literally after the view rewrites; eight are within
approved DROP, while the others need command/view-model mapping. The source audit distinguishes those cases; no retained
row is dropped on a name search.
