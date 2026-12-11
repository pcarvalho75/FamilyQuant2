# Curation leave-one-out (LO1)

Run the native command from the built console host:

```powershell
$env:TEMP = 'C:/Users/paulo/AppData/Local/Temp/fq2/FQLoo'
$env:TMP = $env:TEMP
$env:DOTNET_PROCESSOR_COUNT = '4'
& FamilyQuant.Tests/bin/Release/net10.0-windows7.0/FamilyQuant.Tests.exe --curation-leave-one-out <project.fqproj> <new-output-directory>
```

The command reads a byte-identical project copy in the new output directory. It uses the stored family panel, evidence and `EvidenceRecipe.Options`; absent grouping options are refused rather than replaced by the validation default. Neighbour alignments are recomputed offline from stored sequences and reviewed evidence at the recorded identity and query-residue coverage gates. Each reviewed non-contaminant target protein, including each isoform, has a row. Its source label is masked during prediction and its whole entry is removed from training. The existing classifier's domain, scope, exact-source-family and tie refusals remain in force. A known class outside the scope words is still reported. An unresolved expectation is unscorable.

Outputs are `leave_one_out.csv`, `leave_one_out_summary.csv`, `leave_one_out_confusion.csv`, `leave_one_out_method.csv`, `leave_one_out.xlsx`, `summary.json`, `provenance.json` and the unchanged `*-loo-copy.fqproj`. The workbook uses the same literal table cells as the CSVs. Summary counts distinguish no neighbour from a refused neighbour within abstentions. Confusion cells count wrong answers only. Shared-domain wrong answers remain wrong; their overlap is the intersection of Pfam accessions observed on reviewed evidence for the two expected classes, including stored external reviewed references. No name or organism list participates.

Signal weighting retains native measured-envelope representatives, cross-side suppression and the recorded quantitation mapping gate and science options. A family-unique peptide reaches one current User ID family. It earns protein credit only when the complete production hit set reaches one protein; signal ambiguous between proteins remains uncredited. Each protein's share divides its credited signal by all family-unique signal in its family. Weighted right, wrong and abstained fractions pool ion current across runs and divide by attributable signal on scorable reviewed proteins only. Unscorable signal, all-family signal and all-protein-attributable signal are reported separately so the denominator is visible. Missing quantitation, missing or incompatible mapping provenance, and zero denominators produce unavailable weights. A zero-signal protein is explicitly labelled. Quantitation stays fixed across folds: this tests curation labels, not peptide identification under a reduced database.

The expectations are source annotations interpreted through the stored panel. This is a curation-agreement test, not independent biological truth. The command does not fetch evidence or change the source project.

## Validation receipt

The native synthetic regression first failed with `0 passed, 1 failed, 0 skipped` while the command was unimplemented. It then passed with `22 passed, 0 failed, 0 skipped`. Its 12 reviewed proteins produce **8 right, 2 wrong, 1 abstained, 1 unscorable**. Right, wrong and abstained attributable signals are 100, 600 and 300, giving fractions **0.1, 0.6 and 0.3**. Unscorable signal is 500 and is excluded from that denominator. A further 50 of within-family ambiguous signal remains uncredited to proteins.

The regression also exercises a stricter recorded identity threshold, separate isoform rows and entry exclusion, a reviewed known class outside the scope words, missing grouping options, missing quantitation mapping, no quantitation, zero signal, shared Pfam versus identical class display names, unchanged input/copy hashes, unchanged in-memory curation and byte-repeatable CSV/workbook output across cultures. It is enrolled in DefaultSuite and the explicit command inventory.

Adjacent checks: `--test-panel-evidence-validation` **7/0/0**; `--test-suite-command-coverage` **16/0/0**. Release build: **0 warnings, 0 errors**. The allowed repository test project, `C:/Users/paulo/Desktop/FamilyQuant/BrProt_Talk/scientific_results.fqproj`, has neither a family panel nor an evidence-grouping recipe, so it cannot provide a real-panel LO1 measurement. The desk owns the canonical manuscript-project run and independent review; those gates are pending.
