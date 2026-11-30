---
name: adidas-trace-investigation
description: Investigate or review Adidas GPX Exporter import, missing-GPS, binary decoding and GPX-fidelity problems using its SQLite/WAL snapshot and trace pipeline. Use for those data-path issues, not general UI styling or Strava OAuth work.
---

# Investigate the import/export pipeline

Follow the root [AGENTS.md](../../../AGENTS.md) for scope and execution permissions. Read only the relevant [business rules](../../../docs/business-rules.md), [byte layout](../../../FORMAT.md) and [known issues](../../../docs/known-issues.md).

1. Identify the failing stage: source recognition, database query/metadata, UUID trace matching, binary decoding, GPX writing or destination-service interpretation. Obtain a redacted error and source-layout description; do not request or copy a real GPS/database export into the repository.
2. Trace the affected code in [ActivitySource](../../../src/AdidasGpx.Core/ActivitySource.cs), [GpsTrace](../../../src/AdidasGpx.Core/GpsTrace.cs), [GpxWriter](../../../src/AdidasGpx.Core/GpxWriter.cs) or [ActivityExporter](../../../src/AdidasGpx.Core/ActivityExporter.cs). A GPS label checks file existence; distinguish that from a successful decode. Check source lifetime if a ZIP path vanished.
3. For metadata/missing activities, check the stable DB/WAL pair, eligibility query, millisecond/meter units, sibling folder names, UUID parsing/casing and duplicate encounter order. A corrupt database and an unreadable trace directory can both prevent a snapshot from being listed. Do not migrate or rewrite source data to make it fit the query.
4. For trace/output issues, compare declared count, exact record length, big-endian fields, coordinate order, finite/range checks and nondecreasing timestamps. Equal timestamps are accepted. Preserve original points, elevation, round-trip numbers and UTC milliseconds; never invent offsets, pause behavior or missing points.
5. Locate the nearest [synthetic test](../../../tests/AdidasGpx.Tests) and, if an implementation task is approved, extend its fixture only as needed for a meaningful reproduction. Decoder, source and export tests serve different stages. For UI state, follow the [view model](../../../src/AdidasGpx.Desktop/MainWindowViewModel.cs) and existing headless tests rather than adding shared UI logic to Core.
6. Deliver the root cause with source references, static versus runtime evidence, the smallest authorized fix (or a proposed fix for analysis-only work), relevant tests/checks and their actual execution status. Include compatibility/privacy risks and update the affected documentation when behavior changes. A downstream summary difference alone is not proof of GPX corruption.

Success means the reported symptom is tied to a specific stage and supported by evidence. If a new Adidas format or business rule is needed, state the missing evidence/requirement rather than widening the decoder speculatively. No fixture, diagnostic or proposed validation should require publishing personal activity data.
