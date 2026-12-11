# Domain positions on a project copy

`FamilyQuant.Tests.exe --fetch-domain-positions <project.fqproj> <fresh-outdir> [--scope hit-targets|neighbourhood|all|list <file>]`

This command obtains InterPro Pfam positions for selected target proteins. It writes `positions.fqproj`, `positions_fetch.csv` and `summary.json` in an empty output directory. It never writes the input project, and checks its hash after the run. The project copy retains the existing quantitation, family choices and recorded mapping options.

The default `hit-targets` scope selects the proteins reached by the current production search on both peptide sides. `neighbourhood` keeps every target reached at the recorded identity gate, without best-hit narrowing or decoy competition, to cover withholding steps. If the stored mapping enables K/Q equivalence or experimental tag-error/decoy gates, this scope conservatively includes all targets; the summary records that expansion. `all` selects every non-decoy target. `list` reads one database identifier per line or the `protein` column of a CSV, including quoted and multiline cells. Identifiers must match the project's database identifiers.

Each request checks the provider's full protein sequence against the database sequence using length and SHA-256 before accepting coordinates. The resulting source record stores the provider, any reported release, UTC retrieval date, endpoints and response hashes. Missing release headers remain unknown and use the dated receipts. The batch summary names a release only when every fetched protein reports the same release. Two different reported releases refuse the whole batch before application.

Requests use two concurrent workers and up to five attempts per request, with the shared retry schedule and provider Retry-After delays. An empty metadata HTTP 204 or HTTP 404 is reported as not held. A different source sequence is reported separately. These cases do not refresh that protein's positions; existing positions remain subject to sequence/provenance validation by consumers. Missing evidence or a non-UniProt identifier is reported and skipped. Other failures apply no fetched positions.

Fetched positions feed Rule A and its position-coverage audit under the recorded identified-only or all-routes scope. A position refresh can make stored domain-derived study results stale; consumers must recompute those results and retain the existing stale-study refusal. The fetch does not silently recompute quantitation or change rule scope.

The network producer is excluded from DefaultSuite with an inventory reason. `--test-domain-position-fetch` exercises it through an injected HTTP stub, including unchanged input, atomic failure, retries, provenance, list parsing, scopes and the Rule A/coverage bridge. No live provider is needed for these checks.
