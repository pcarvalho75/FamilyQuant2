# PU1 validation

Base: `ea4913f1` (published 2.1.20). Worker branch: `fq/v2121-unique`. No RAW extraction or new peptide identification search was used.

The known-answer synthetic test was run against an empty study implementation before the engine was added: **1 passed, 19 failed**. The completed focused fixture has **63 passed, 0 failed, 0 skipped**, including the original seven representative cases, exact containment with I/L folded, de novo best-score ties, native grain and suppression, panel collapse and names, sample SD, project-copy preservation, stored hit reuse, OpenXML, exact native HTML traces and printed closure. `--test-peptide-sharing` is enrolled in DefaultSuite and the suite command inventory.

Release command: `dotnet build FamilyQuant2.sln -c Release -v q -nologo -nodeReuse:false`. Result: **0 warnings, 0 errors**.

Existing focused commands, all green (576 assertions across 18 commands):

| Command suffix after `--test-` | Passed |
| --- | ---: |
| family-composition-study | 31 |
| family-protein-counts | 14 |
| family-run-shares | 20 |
| effective-panel-families | 30 |
| contaminant-family-shares | 55 |
| html-report-data | 35 |
| html-report-export | 44 |
| html-number-trace | 47 |
| report-draft | 11 |
| report-stored | 14 |
| report-supplement | 31 |
| report-table-sheets | 20 |
| suite-command-coverage | 16 |
| quantitation-stages | 103 |
| fullxic-storage | 15 |
| family-study-membership | 24 |
| report-family-names | 24 |
| compute-progress | 42 |

The Compute progress test exposed a new homology-progress stage without an initial zero event. PU1 now supplies its own named, counted stage. A fresh output directory is needed for this existing fixture's first-open cache-miss assertion; rerunning its same directory warms its cache and fails that assumption. The clean run passed 42 checks, including stored quantitation, spectrum and study byte preservation. No expectation was weakened.

The synthetic HTML table traced **641 fields, 0 NOT FOUND** after adding its three provenance notes. Four native browser screenshots passed (desktop/mobile and light/dark). Word and workbook packages passed OpenXML schema checks. The synthetic Word table was rendered to PDF and visually checked. Browser controls filter stored rows only. No browser quantitation is performed.

A quick stored-data run used `C:/Users/paulo/Desktop/FamilyQuant/BrProt_Talk/only+DeepNovo/scientific_results.fqproj`. The command wrote a copy under `C:/Users/paulo/AppData/Local/Temp/fq2/FQUniq`, checked the input SHA-256 was unchanged, and retained 38,455 representatives over three runs, reaching 60 families. Its complete prior attribution and mapping options were absent, so the output explicitly records recomputation of peptide-to-family homology with legacy attribution defaults; best-score de novo protein hits are then stored and reused. These are fixture results under that mapping, not fresh RAW validation.

| Base | Protein-unique mean % | Family-unique mean % | Shared mean % | Unattributed mean % | Contaminants mean % |
| --- | ---: | ---: | ---: | ---: | ---: |
| PSM only | 42.207147 | 97.033940 | 1.592360 | 0.844052 | 0.529648 |
| PSM and de novo | 30.583495 | 68.782185 | 1.538981 | 29.388741 | 0.290093 |

PSM-only sample SD: protein-unique 0.367606 pp, family-unique 0.105135 pp. Supplementary sample SD: 0.137541 pp and 0.922709 pp respectively. All eight printed mean/per-run partitions close to **100.000000%**. Stored exact fractions remain unchanged. Protein-unique <= family-unique holds overall and per family.

For identified representatives, the mean fraction matching multiple proteins is 40.1553% by count and 56.5524% by ion current; multiple families is 1.45725% by count and 1.59236% by ion current. Across runs, 1,816 of 4,734 distinct normalized identified sequences match multiple proteins; 77 match multiple families.

The older top-level `BrProt_Talk/scientific_results.fqproj` was refused by the existing precursor-qualified concordance gate. That gate was retained. In the newer fixture, 56 legacy de novo representatives have one best-score protein but wider shared family candidates. Their raw protein and family counts are stored; their retained signal stays shared, explicitly defining protein-unique credit as the one-protein subset of noncontaminant family-unique credit. A dedicated synthetic case pins this interpretation.

Review evidence and output bundles are under `C:/Users/paulo/AppData/Local/Temp/fq2/FQUniq`: `red-test.log`, `progress-fix-test-peptide-sharing.log`, `final-fresh-test-compute-progress.log`, `final-banking-build.log`, `peptide-sharing-fixture`, and `repository-final`. The latter contains the project copy, native CSV, Word table, workbook and HTML table. The required manuscript figure uses the separate shared RC1a colours/writer; its integration is tracked in the worker mailbox.
