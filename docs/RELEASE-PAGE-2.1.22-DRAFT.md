# FamilyQuant 2.1.22

Draft for desk review. This preparation has no packaged assets or published release. The SB7 study merge, full suite and test-mode package checks remain before staging is complete. Publication waits for Paulo's instruction (D181).

- **Large report tables stream to disk.** CSV tables and workbook worksheets use temporary files so large tables do not need one complete in-memory copy. Their full native rows, order and numeric formatting are retained. Sharing tables above 1,000 rows show a bounded summary preview in the HTML report and link to the full CSV in the report's companion data folder. The workbook keeps the complete table, and publication includes the CSV companions in its rollback operation.
- **Captions identify their rule keys.** Withholding leak captions name the rule key used by their data. The manuscript assigns its own supplement numbers.

## Pending desk text after SB7 merges

Replace this section with the reviewed Rule B identity-cut study and Figure 5 description, exact invocation syntax, outputs and limits. These names are placeholders and are not advertised as available in this preparation checkout:

- `--short-window-sensitivity`
- `--short-window-project-sensitivity` with `--series`
- `--short-window-sensitivity-figure`

Add the final build, full-suite and test-mode package results after RL14b. Add asset links only after packaging and publishing are authorized. This draft claims no new validation of historical feature-ledger receipts.
