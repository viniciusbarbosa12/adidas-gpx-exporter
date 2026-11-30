# Known issues and troubleshooting

Findings are classified by evidence. Source-confirmed behavior is not necessarily a reproduced defect, and a proposed mitigation is not an implemented feature. This documentation task makes no application changes or runtime checks.

## Confirmed behavior and limitations

| Finding | Evidence and practical impact | Current handling / test evidence |
| --- | --- | --- |
| Supported input is narrow | [ActivitySource](../src/AdidasGpx.Core/ActivitySource.cs) requires the observed iOS folders/schema; [GpsTrace](../src/AdidasGpx.Core/GpsTrace.cs) requires one exact binary layout. A generic Adidas account archive, Android data, missing columns or partial trace is not supported automatically. | Follow [README preparation](../README.md#prepare-your-activity-data) and [FORMAT.md](../FORMAT.md). Unsupported input/layout tests exist; broader app-version compatibility is unverified. |
| GPS availability is not validation | `FindTraces` checks existence; decoding is deferred until export. UUID casing is handled, but matching sibling directory names still matters. Status is not refreshed by watching the filesystem. | Inspect the export error, not just the GPS label. Core/desktop tests distinguish missing files and invalid binary data. |
| Cleanup is best effort and some warnings are not surfaced | `ActivitySource.Dispose` records a failed deletion in `Warnings` after setting the source disposed. CLI prints warnings before its `using` scope ends; Desktop final `Dispose` does not display new warnings. `GpxWriter.Write` suppresses deletion I/O/access failures for its temporary GPX. | A lock, crash or access problem may leave private data. Inspect only this app's abandoned OS `adidas-gpx-*` folders and destination `.adidas-gpx-*.tmp` files after closing it. Do not delete unrelated temp data. Tests cover successful cleanup, not every denied-deletion path. |
| Copying live DB/WAL is not a consistent snapshot | `CopyFile` reads DB and WAL separately with `FileShare.ReadWrite`. It preserves an existing stable WAL but does not coordinate writes on the phone or source database. | Stop recording and obtain a consistent copy first. `PreservesCommittedWalRowsAndSourceWal` verifies a stable committed WAL, not concurrent mutation. |
| Duplicate resolution does not establish newest/best data | `List` prefers file existence, then encounter order; it does not compare metadata freshness or decode competing traces. | Read duplicate warnings and correct the source snapshots when needed. Deterministic duplicate tests exist. |
| Pending Strava processing can exit 0 | [StravaUpload](../src/AdidasGpx/StravaUpload.cs) returns after ten pending checks; CLI treats that return as normal completion. There is no refresh, saved upload state or persisted duplicate tracking. | Inspect Strava before a retry. CLI tests check missing-token behavior; there are no mocked HTTP-response or real-account tests in the repository. |
| Packages are unsigned | [Package.ps1](../scripts/Package.ps1) has no signing/notarization step and publishes portable layouts, not installers. | Publisher/security prompts and platform launch behavior require native validation. Do not claim self-contained publishing proves an application launches on that OS. |
| Release status and platform results are not inferred from workflow files | The [workflows](../.github/workflows) configure tests and draft packaging but contain no persistent evidence of a particular remote run's outcome. | Inspect a run for the relevant commit when authorized. This review did not confirm a published release, current CI success, native pickers/DPI or Linux/macOS launch behavior. |

## Potential risks and follow-up work

These are source-supported concerns, not failures reproduced in this task. Suggested priority reflects reliability and privacy impact, not an approved implementation scope.

1. **Cleanup diagnostics and synthetic failure coverage:** investigate surfacing final source/GPX cleanup failures without masking original errors. Add permission/lock tests only in an authorized implementation task.
2. **Resource use on large or damaged sources:** import warnings and activity lists are unbounded; ZIP selected-byte and per-file limits do not cap all allocations, and directory input has no whole-tree limit. Cancellation checks occur between synchronous operations, so enumeration, sorting or a SQLite call can delay acknowledgement. Measure with synthetic data before changing APIs or limits.
3. **Release version agreement:** `.github/workflows/release.yml` accepts a broader tag glob than its version regex and otherwise packages `1.0.0`. A malformed/prerelease tag can therefore disagree with the archive version. The desktop label is also literal. Review a unified policy before future version increments.
4. **Upload recovery:** expired tokens, HTTP failures, malformed responses, rate limits and uncertain server acceptance have no dedicated test coverage. Improve that boundary before expanding OAuth scope. A timeout after server acceptance is not evidence that resubmission is safe.

## Troubleshooting routes

| Symptom | Inspect / next step |
| --- | --- |
| “No Adidas SportActivity database found” | Choose the copied parent folder, not `RTSportActivities`' contents alone. Check the exact layout and whether a ZIP actually contains SQLite activity data. An unrelated export type is not repaired by renaming its extension. |
| “No readable Adidas activity database” | Read the listed database/schema warnings. Verify a stable copy and WAL together. Do not modify the original schema to satisfy the query. |
| Activity date or filename differs from the GUI day | GUI/filtering uses local time. CLI and imported default filenames use UTC, and GPX point timestamps are UTC. Around midnight those can be different calendar days. |
| Output already exists / bulk skips an activity | Individual export refuses overwrite; bulk export skips existing default filenames. Choose a new filename/folder. A file created concurrently can produce a failure outcome. |
| Build cannot copy the desktop executable/DLL on Windows | Close the running instance before rebuilding. This was observed during v1.0.0 development. An authorized alternative is an isolated build output; custom CLI test output needs the [path override](development.md#testing). Do not terminate unrelated processes. |
| CLI integration tests cannot locate their DLL | Check the configuration/output-layout assumption in `CliTests.Run` and any inherited `ADIDAS_GPX_PACKAGED_CLI`. Do not diagnose this as a GPS failure. |
| UI appears empty | Distinguish no eligible rows from filters that match none, reversed date bounds, and failed import. Review `Status`/`Details` and `RefreshFilter`. Failed/cancelled replacement preserves the earlier source. |
| Linux picker or GUI launch fails | Check native libraries and the desktop picker service from the README. Headless test success cannot validate these services. |
| GPX metrics differ after an external import | Export keeps recorded points; the destination service may compute different summaries. Exact downstream calculations and sport classification require external verification. |

## Open questions

Which additional Adidas app/schema versions and platforms should be supported? What evidence should decide between conflicting duplicate snapshots? Should pending uploads receive a distinct machine-readable CLI outcome? What signing/distribution process will be used? These require requirements or external evidence; the current guide does not choose new business rules. Maps and new OAuth remain roadmap items, not fixes implemented here.
