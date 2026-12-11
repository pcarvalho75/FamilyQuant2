# Homology attribution guards (LX1)

D154 fixes the general rules before diagnosis of any manuscript benchmark leak. Rule A is applied at family attribution; Rule B is owned by the separate LX1-B lane at hit acceptance. Exact I/L-folded containment is exempt. A retained exact relative also protects the query from Rule A when another retained relative is matched only by homology. This branch contains A, B hit-acceptance/provenance/cache mechanisms, controlled studies and D158. The production B minimum is still explicitly pending/off until its independent calibration is frozen; an explicitly configured B is supported in all four sensitivity cases.

## Rule A and its evidence

An accepted homology-only window is compared with each stored Pfam instance on its hit target. At least 50% of the window must overlap one instance. Fragments of that instance are unioned; overlapping fragments do not count twice and separate repeated instances are not pooled. The domain must occur in at least two current full-curation User ID families. The extra family IDs express domain-based ambiguity; the protein hit list and its offsets are not fabricated or expanded. Under family-unique allocation the signal is shared rather than credited to a singleton family. The ladder freezes domain ownership on the full curation, so withholding the second carrier does not erase the shared-domain context. Identified post-withholding rescue uses the same family join.

The parsed `ProteinPositionEvidence`/`PfamDomainPosition` models and shared inclusive-coordinate operations are reused. Sequence length and SHA-256 must match the actual target before coordinates are used. Unknown, unfetched, fetched-empty, invalid or mismatched positions cannot trigger A. The audit distinguishes their reasons. Counts report distinct side/normalized-sequence/target opportunities, distinct hit proteins, missing opportunities per family and missing distinct proteins per family. Exact matches are outside the homology-only coverage denominator.

The current UniProt request stores Pfam cross-references and processing features, not Pfam coordinate instances. InterPro/Pfam coordinates already retain `Positions.DomainSource` with provider, release, UTC retrieval time and endpoint/reply hashes. Each response now also retains its reported release (when present) and retrieval time. Absent release headers use dated endpoint receipts, never an invented release. Two differing reported releases still refuse the atomic fetch. No position fetch is performed by the stored-project rule study.

Mapping provenance records the A version, fixed 0.5 threshold, coverage/source summaries and the full-curation domain-context SHA-256. Older projects omit those fields and remain off. A changed domain context cannot silently reuse old family studies. Compact protein hits remain reusable across regrouping because A is evaluated at the family join; cache keys separate enabled and legacy rule options.

## Stored-project study

```powershell
FamilyQuant.Tests.exe --homology-rule-study <project.fqproj> <new-output-directory>
FamilyQuant.Tests.exe --withholding-ladder <project.fqproj> <sample-taxon-id> <new-output-directory> --no-fetch
```

The first command reads a byte-identical project copy and writes full-database per-run family shares on the measured PSM and de novo base, representative-level credit-change counts, coverage/source CSVs, a workbook and provenance JSON. It uses stored measurements only. The ladder sensitivity names its rule sets and adds rule definitions, per-step coverage and source-receipt sheets. A separate before/after leak map uses the same family units and scales at 85 or 175 mm. Unavailable bases remain n/a. Each rule's own full-database denominator and the full-database changes are disclosed.

D158 routes the stored-world analysis first-pass fallback, project-to-world convenience API, project-to-figure export and Results without supplied attribution through `HomologyDefaults.ForStoredMapping`. World first-pass APIs accept a manifest; selected-project B4/B10 callers forward it. Null/legacy mapping retains the old behavior. Successful normal Compute supplies and reuses its current first-pass attribution; its world fallback normally does not run. Reopening Results without an in-memory attribution does use that fallback. Programmatic figures use `SaveFromProject`; the live screen's Save consumes its prepared Data/Families. The raw-rows world API is a convenience/study route.

The native full-database study exports cumulative changes against HR1 in `homology_rule_counts.csv` and incremental HR1-to-A and A-to-B changes in `homology_rule_step_changes.csv`. KO1 exports every named rule's full-database measured-signal shares against HR1 in `rule_full_database_by_rule.csv`; its original `rule_full_database.csv` explicitly labels the old and primary rules. Captions use the actual rule keys and each rule's own family-unique full-database denominator.

## Validation so far

The A fixture first ran at 5 passed, 4 failed, 0 skipped. Core A then passed 14 checks, adding fragments, separate instances, cache separation and regrouped ownership. Provenance/reopen/stale-domain guards passed, as did explicit native study and rescue fixtures. D158's four real API paths first failed (22/4/0 aggregate), then passed (26/0/0). Print-size, preserved-color and scale-value figure checks were added; native SVG/PNG/PDF render is inspected. Release builds have 0 warnings.

The allowed repository default project is `C:/Users/paulo/Desktop/FamilyQuant/BrProt_Talk/all+DeepNovo/scientific_results.fqproj`. The initial native HR1-to-A study made 0 representative moves and changed no full-database family share (largest change 0 percentage points). All 8,866 retained homology query/target opportunities, spanning 125 distinct targets, lacked usable stored domain coordinates, so A did not fire. Outputs and input/core SHA-256 receipts are under `C:/Users/paulo/AppData/Local/Temp/fq2/FQLoo/LX1-repo-A-0a061573df04417880cb865dd2382363`. This A-only check does not predict B or the collaborator benchmark. The B mechanism and combined configured-rule figures/provenance are integrated; the frozen B value/curve, combined production default and final combined repository-project check remain before READY LX1.
