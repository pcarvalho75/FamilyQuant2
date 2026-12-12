# FamilyQuant 2.1.22

Draft for desk review. Approved SB7 is merged. Full-suite and test-mode package results are recorded separately with the exact source commit and asset hashes. Publication waits for Paulo's instruction (D181).

- **Large report tables stream to disk.** CSV tables and workbook worksheets use temporary files so large tables do not need one complete in-memory copy. Their full native rows, order and numeric formatting are retained. Sharing tables above 1,000 rows show a bounded summary preview in the HTML report and link to the full CSV in the report's companion data folder. The workbook keeps the complete table, and publication includes the CSV companions in its rollback operation.
- **Captions identify their rule keys.** Withholding leak captions name the rule key used by their data. The manuscript assigns its own supplement numbers.

- **Compare short-window identity cuts on retained evidence.** The public study compares error and recovery across observed and reference identity cuts, OFF and exact-only controls. A project-copy study reports native family-share changes and per-cut withholding results. Figure 5 combines the completed studies in six panels at 85 and 175 mm, with SVG, PNG, PDF and exact CSV/JSON sources. Public accepted error and project genus wrong-family signal retain their separate denominators.

Every identity cut and lowered-gate alternative is a transient study parameter. The frozen production Rule B minimum remains **0.89** and the production general identity gate remains **0.80**. The study keeps source project settings and measured envelopes unchanged.

Run the studies with `FamilyQuant.Tests.exe` and fresh output directories:

```text
FamilyQuant.Tests.exe --calibrate-short-window-evidence docs/calibration/LX1-B/public-input.json.gz fresh-public-output --sensitivity --reference-record docs/calibration/LX1-B/provenance.json
FamilyQuant.Tests.exe --short-window-project-sensitivity computed.fqproj SAMPLE_TAXON_ID fresh-public-output fresh-project-output --no-fetch --series stored_gate
FamilyQuant.Tests.exe --short-window-sensitivity-figure fresh-public-output fresh-project-output fresh-figure-output --project-label "Study sample"
```

Replace `SAMPLE_TAXON_ID` with the sample's positive taxonomy ID. `--series` also accepts `both` (the default) or `lowered_gate`. With `--no-fetch`, incomplete stored lineages are reported as unavailable; without it, missing lineage support may be fetched separately. The figure reads completed studies and performs no new attribution. The [study reference](SHORT-WINDOW-SENSITIVITY.md) explains the controls, parameter series and unavailable values.

Final build, full-suite and test-mode package evidence belongs with the RL14b staging record. Asset links are added after packaging and publishing are authorized. This draft claims no new validation of historical feature-ledger receipt freshness.
