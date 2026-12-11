# Homology attribution guards (LX1)

D154 fixes the general rules before diagnosis of any manuscript benchmark leak. Rule A is applied at family attribution; Rule B is owned by the separate LX1-B lane at hit acceptance. Exact I/L-folded containment is exempt. A retained exact relative also protects the query from Rule A when another retained relative is matched only by homology. This branch contains A, B hit-acceptance/provenance/cache mechanisms, controlled studies and D158. Rule B is frozen at I/L-folded aligned-window identity >= 0.89 through ten residues, selected on the approved reviewed Swiss-Prot 2026_04 genus-withholding calibration. New Compute records both rules and defaults Rule B to IdentifiedOnly. AllRoutes remains an explicitly recorded alternative. Legacy mappings with absent fields keep them off. The scope grid retains old and HR1, both A-only scopes, both B-only scopes and all four A/B scope pairs (ten KO1 cases; nine full-database cases without old).

## Rule A and its evidence

An accepted homology-only window is compared with each stored Pfam instance on its hit target. At least 50% of the window must overlap one instance. Fragments of that instance are unioned; overlapping fragments do not count twice and separate repeated instances are not pooled. The domain must occur in at least two current full-curation User ID families. The extra family IDs express domain-based ambiguity; the protein hit list and its offsets are not fabricated or expanded. Under family-unique allocation the signal is shared rather than credited to a singleton family. The ladder freezes domain ownership on the full curation, so withholding the second carrier does not erase the shared-domain context. Identified post-withholding rescue uses the same family join.

The parsed `ProteinPositionEvidence`/`PfamDomainPosition` models and shared inclusive-coordinate operations are reused. Sequence length and SHA-256 must match the actual target before coordinates are used. Unknown, unfetched, fetched-empty, invalid or mismatched positions cannot trigger A. The audit distinguishes their reasons. Counts report distinct side/normalized-sequence/target opportunities, distinct hit proteins, missing opportunities per family and missing distinct proteins per family. Exact matches are outside the homology-only coverage denominator.

The current UniProt request stores Pfam cross-references and processing features, not Pfam coordinate instances. InterPro/Pfam coordinates already retain `Positions.DomainSource` with provider, release, UTC retrieval time and endpoint/reply hashes. Each response now also retains its reported release (when present) and retrieval time. Absent release headers use dated endpoint receipts, never an invented release. Two differing reported releases still refuse the atomic fetch. No position fetch is performed by the stored-project rule study.

Mapping provenance records the A version, fixed 0.5 threshold, coverage/source summaries and the full-curation domain-context SHA-256. Older projects omit those fields and remain off. A changed domain context cannot silently reuse old family studies. Compact protein hits remain reusable across regrouping because A is evaluated at the family join; cache keys separate enabled and legacy rule options.

## Recorded Rule A scope (LXA-code, D162)

Rule A now has the same AllRoutes/IdentifiedOnly route setting as B. `SharedDomainAttributionDefaults.DefaultScope` is IdentifiedOnly, with the requested code comment that this default is pending Paulo's confirmation for Rule A (follows D160). The domain rule therefore acts on identified homology credits by default; de novo does not become shared solely because a domain type occurs in multiple families. AllRoutes remains an explicit recorded alternative. The overlap rule itself remains fixed at 50 percent.

The source side controls eligibility independently of experimental search gates. Missing-position coverage counts only eligible routes. The scope travels in `FamilyMapping.SharedDomainAttribution.Scope`, its method text and cache key. An absent A remains OFF; a historical A record without Scope retains its original AllRoutes meaning. Existing stored scopes are not replaced by the new default.

BM1 compute.json names: `SharedDomainAttributionScope` for A (`Off`, `IdentifiedOnly` or `AllRoutes`) and `ShortWindowEvidenceScope` for B (`IdentifiedOnly` or `AllRoutes`). Ladder flags: `--shared-domain-attribution-scope` and `--short-window-evidence-scope`. Both defaults remain identified-only, pending Paulo's Rule A choice. Explicit `Off` leaves the Rule A object null, exactly as an unconfigured rule, and records `FamilyMapping.SharedDomainAttributionScope: "Off"` separately. The SETTINGS line prints Off; provenance, clone/reopen and cache keys retain this receipt. Enabled A scopes retain their existing nested scope representation. Unknown values are refused. The ladder selects its A-free B case when A is Off and retains the complete ten-case sensitivity grid. Without an override, an explicitly stored Off selection stays Off; a legacy absent A keeps its historical default-selection behavior for the sensitivity study. The twelve incremental comparisons and historical rule keys retain their meanings.

## Recorded Rule B scope

`HomologyShortWindowEvidenceDefaults.DefaultScope` is the single new-Compute policy constant; it is `IdentifiedOnly` after the identified-only scope decision. `IdentifiedOnly` gates identified homology credits, including post-withholding rescue, while de novo keeps its own gates. The source credit route is independent of experimental `Science.QueryRole`: an identified rescue can use de novo experimental settings and still be an identified credit. Both applied and measured-calibration scopes are retained in the calibration receipt; the original curve is not relabelled as a new measurement. Absent B stays OFF. An older B record without scope retains its historical AllRoutes meaning even if the new-Compute default changes later.

For `--quantify-screen-run`, add `"ShortWindowEvidenceScope": "IdentifiedOnly"` or `"AllRoutes"` to compute.json. The ladder accepts `--short-window-evidence-scope IdentifiedOnly` or `AllRoutes`; it retains the complete scope grid and selects that scope as its primary result. Without an override it follows recorded B scope, else the named default. The native full-database comparison reports both scopes on the same fixed measurements.

## Stored-project study

```powershell
FamilyQuant.Tests.exe --homology-rule-study <project.fqproj> <new-output-directory>
FamilyQuant.Tests.exe --withholding-ladder <project.fqproj> <sample-taxon-id> <new-output-directory> --no-fetch
```

The first command reads a byte-identical project copy and writes full-database per-run family shares on the measured PSM and de novo base, representative-level credit-change counts, coverage/source CSVs, a workbook and provenance JSON. It uses stored measurements only. The ladder sensitivity names its rule sets and adds rule definitions, per-step coverage and source-receipt sheets. A separate before/after leak map uses the same family units and scales at 85 or 175 mm. Unavailable bases remain n/a. Each rule's own full-database denominator and the full-database changes are disclosed.

D158 routes the stored-world analysis first-pass fallback, project-to-world convenience API, project-to-figure export and Results without supplied attribution through `HomologyDefaults.ForStoredMapping`. World first-pass APIs accept a manifest; selected-project B4/B10 callers forward it. Null/legacy mapping retains the old behavior. Successful normal Compute supplies and reuses its current first-pass attribution; its world fallback normally does not run. Reopening Results without an in-memory attribution does use that fallback. Programmatic figures use `SaveFromProject`; the live screen's Save consumes its prepared Data/Families. The raw-rows world API is a convenience/study route.

The native full-database study exports cumulative changes against HR1 in `homology_rule_counts.csv` and incremental HR1-to-A, HR1-to-B, A-to-combined and B-to-combined changes under both scopes in `homology_rule_step_changes.csv`. KO1 exports every named rule's full-database measured-signal shares against HR1 in `rule_full_database_by_rule.csv`; its original `rule_full_database.csv` explicitly labels the old and primary rules. Captions use the actual rule keys and each rule's own family-unique full-database denominator.

Full calibration curves are row tables in `rule_calibration_curve.csv` and the workbook, with source receipts and scope in `rule_calibration_sources.csv` and detailed family/route counts in `rule_calibration_details.csv`. Bounded `parameters_json` references these complete outputs rather than placing the entire calibration record in one Excel cell. The original unabridged mapping options also remain in summary JSON.

## Validation

The first A fixture failed 5/4/0, D158's four recorded-option paths failed 22/4/0, and the retained-exact mixed-target regression failed 36/1/0 before their corresponding fixes. Current focused checks pass: LX1 49, B 36, KO1 57 and the real compute.json command 6. Cache/reopen, search equivalence, Compute, LO1, position provenance, world, format, rule-guard and inventory checks also pass. Release builds have zero warnings/errors. The unrelated inherited wording guard remains 169/1/0 at PeptideSharingStudy.cs:23 and PeptideSharingPublication.cs:290.

The allowed repository project is C:/Users/paulo/Desktop/FamilyQuant/BrProt_Talk/all+DeepNovo/scientific_results.fqproj, SHA-256 fa9b624c929f421a7d6619bdab9d753600a81e8d97412d10f37b4f6388b39b49. It has no recorded FamilyMapping. The native HR1 control therefore states identity 0.8, minimum 7 and experimental science OFF. It compares fixed stored measurements and the current family list on a byte-identical copy; no RAW or position lookup is performed.

| Native rule | Changed representative family sets | Became unattributed | Largest absolute per-run family-share change |
| --- | ---: | ---: | ---: |
| HR1+A | 0 | 0 | 0 pp |
| HR1+B identified-only | 0 | 0 | 0 pp |
| HR1+B all-routes | 728 | 716 | 0.864024048 pp |
| HR1+A+B identified-only | 0 | 0 | 0 pp |
| HR1+A+B all-routes | 728 | 716 | 0.864024048 pp |

Identified-only is the main result; all-routes is the sensitivity comparison (S7). The largest all-routes change is family 62 in run 20220624_Bjararaca_1ug_3step-240min_03: 25.998847342% to 25.134823294% of the identical measured envelope base, -0.864024048 percentage points. The representatives becoming unattributed carry 24813041760.900013 envelope signal. These are family-set and attribution-state counts; the table does not equate every candidate-set change with a lost singleton-family credit.

A had no effect because all 8256 retained homology query/target opportunities, spanning 118 distinct targets, lacked usable source-verified Pfam coordinates. The all-routes B hit filter leaves 7034 such opportunities and 103 targets. Missing coordinates are counted rather than invented. Earlier exploratory A-only receipts used the pre-exact-query exemption and remain historical receipts, not the final coverage count.

Final native outputs, full per-run shares, incremental comparisons, workbook and source/binary hashes are under C:/Users/paulo/AppData/Local/Temp/fq2/FQLoo/LX1-final-scope-study. The program verifies both input and working-copy bytes remain unchanged. This repository project has a different archive hash from the separate B-lane share comparison, so those two numerical readouts must not be treated as the same input. This check does not assert benchmark acceptance; the desk runs that separately.

The frozen B form is ShortWindowIdentity >=0.89 through ten residues. The complete independent calibration curve is docs/calibration/LX1-B/curve.csv (420 rows, both populations); split identity and PAM curves, source, exclusions and receipts are retained beside it. In the homology-needed population, the selected point recovers 12780/70951 with 120 wrong credits: 0.930232558% wrong/(same+wrong), 18.012431114% same-family recovery. The 0.88 floor fails the accepted-error target; the best feasible PAM/residue floor 8.5 recovers only four. No benchmark data selected the threshold.

## Identified-only default decision (LX1-scope)

The production default now gates identified homology rescue only. The frozen 0.89 minimum, measured calibration curve, AllRoutes alternative, stored scope semantics and seven-case study grid are unchanged. A new default-route fixture first failed 47/2/0 with the former default. It checks a weak 8-of-10 window through actual new-Compute options: identified credit is rejected, de novo retains its own gates, and an explicit AllRoutes alternative rejects both. Real compute.json and ladder tests now exercise the AllRoutes override, rather than repeating the new default.

LX1-scope verification: the default/route regression is now 49/0/0 after its 47/2/0 red run. B 36/0/0, real compute.json 6/0/0, migration 17/0/0, Compute 44/0/0, KO1 native 57/0/0 and inventory 16/0/0 pass (225 focused checks). Release builds with zero warnings/errors. The compute.json and ladder fixtures explicitly save/select AllRoutes against the new IdentifiedOnly default.

## LX1 and publication-contrast integration

The 1944dcf0 integration keeps categorical within-step offsets and circles for recovery series, with vertical means/SD unchanged. Family-coloured lines and marks retain their stored colours; end-label text uses FamilyColours.TextVariant, and the pooled-other text uses PublicationMuted. The last label remains clamped at bottom minus four points for axis-label clearance. This retains distinguishable tied marks while adopting SEAM1's text-contrast contract. The six-family full-database tie case and the strict gate are checked at both widths; deliberate overlap rejection remains in the reference/geometry suite.

The before/after map uses panel B's current warm/neutral scale, CellPercent and HeatNumberColour, including measured contrast checks for a bright family label and a saturated warm cell at both widths. The PU1 label column also reserves the top rule-name width so the native 85 mm command does not collide with its bar values. These are presentation changes; attribution, membership and stored quantities are unchanged.

LXA-code verification on integration base 54d0fd6f: Release zero warnings/errors; domain/scope 61, B 36, compute.json 7, migration 17, HR1 14, cache 29, Compute 44, KO1 native 63, world 54, formats 54, panel/rule guard 99 and inventory 16 all pass (494 checks). The actual-default domain fixture keeps de novo unique while identified becomes shared; the all-routes A alternative makes both shared. The position audit counts only eligible routes. Both explicit command scope overrides and unknown-scope refusals are covered.
