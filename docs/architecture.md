# Current architecture

The system is a local file-conversion application with two independently launched frontends and a shared library. It has no server, dependency-injection container, application database, ORM or plugin architecture. The desktop app uses a small MVVM-style presentation layer with explicit property notifications and code-behind picker/click handlers.

```mermaid
flowchart LR
    User[User] --> CLI[AdidasGpx CLI]
    User --> GUI[Avalonia Desktop]
    CLI --> Core[AdidasGpx.Core]
    GUI --> Core
    Snapshot[Copied iOS folder or ZIP] --> Core
    Core --> Temp[Private temporary copies]
    Core --> GPX[Local GPX files]
    CLI -->|explicit upload command only| Strava[Strava HTTPS API]
```

Arrows show use/data flow, not a persistent service topology. Only the CLI project contains the Strava uploader; Desktop references Core directly.

## Project and source map

| Location | Responsibility and entry points |
| --- | --- |
| [Core/ActivitySource.cs](../src/AdidasGpx.Core/ActivitySource.cs) | `Activity` and `OperationProgress` records; `ActivitySource.Open`, `List`, `Warnings`, `Dispose`; selective extraction, copied database queries and trace discovery |
| [Core/GpsTrace.cs](../src/AdidasGpx.Core/GpsTrace.cs) | `GpsPoint`, bounded `Read`, and strict `Decode` of the observed binary layout |
| [Core/GpxWriter.cs](../src/AdidasGpx.Core/GpxWriter.cs) | Write unchanged decoded points to GPX via a temporary file and final no-overwrite move |
| [Core/ActivityExporter.cs](../src/AdidasGpx.Core/ActivityExporter.cs) | Single-export orchestration and sequential batch results (`ExportOutcome`, `ExportResult`) |
| [CLI/Program.cs](../src/AdidasGpx/Program.cs) | Top-level executable: help, interactive selection, `list`, `export`, `upload`; console output and exit handling |
| [CLI/StravaUpload.cs](../src/AdidasGpx/StravaUpload.cs) | Multipart upload and bounded processing-status polling using a caller-supplied token |
| [Desktop/Program.cs](../src/AdidasGpx.Desktop/Program.cs), [App.axaml.cs](../src/AdidasGpx.Desktop/App.axaml.cs) | STA entry point, platform detection, Inter font and classic desktop lifetime; constructs `MainWindow` |
| [MainWindow.axaml](../src/AdidasGpx.Desktop/MainWindow.axaml), [code-behind](../src/AdidasGpx.Desktop/MainWindow.axaml.cs) | Layout/bindings, native storage pickers, local-path resolution, serialized UI operations and closing behavior |
| [MainWindowViewModel.cs](../src/AdidasGpx.Desktop/MainWindowViewModel.cs) | Owns source lifetime, loaded/filtered rows, selections, busy/cancellation/progress state and error/result text |
| [ActivityRow.cs](../src/AdidasGpx.Desktop/ActivityRow.cs) | Local-date and metric formatting, export selection and displayed GPS state |
| [tests](../tests) | Generated SQLite/GPS fixtures, core/CLI integration checks, and Avalonia headless checks; see [test map](development.md#testing) |
| [scripts](../scripts), [packaging](../packaging), [workflows](../.github/workflows) | Build artifacts, native bundle metadata, licensing and CI/release automation |

All five projects target `net10.0`. Core's public namespace is `AdidasGpx`, despite its project name; moving types to a new namespace is not required to change this code. The test project references the CLI with `ReferenceOutputAssembly="false"` to build it for process-based tests. Desktop tests link the existing `SyntheticSource.cs` fixture rather than introduce another production dependency.

## Data flow and lifetime

1. `ActivitySource.Open` returns a disposable source. A directory remains the input root; a ZIP is selectively extracted under an `adidas-gpx-*` OS temporary directory. Each source owns a scratch directory even for directory inputs.
2. `List` discovers databases in ordinal path order and copies each database plus optional WAL into a unique scratch subdirectory. It queries `SportActivity` on that copy using Microsoft.Data.Sqlite with pooling disabled. Original database contents are not edited. There is no migration or durable application catalog.
3. Metadata rows become immutable `Activity` records; GPS paths are matched by parsed UUID under each snapshot's sibling trace directory. Import does not decode the trace. Warnings capture recoverable source/row problems; see [rules](business-rules.md).
4. Desktop's `LoadAsync` executes synchronous Core operations through `Task.Run`, then updates presentation state on its captured context. A successful load swaps and disposes the old source; failed/cancelled loads dispose the attempted source and retain the previous one. A ZIP source must stay alive because its activities refer to extracted files.
5. Export reads/decodes the selected GPS file, writes a GPX temporary file in the destination directory, then moves it to the requested final filename without overwrite. Batch export is sequential and returns one outcome per activity. No application export history is persisted.
6. Desktop serializes UI operations through `MainWindow.pending`, disables conflicting controls during work, and uses cooperative cancellation. Closing waits for a pending operation after cancellation and then disposes the source. CLI holds its source in a `using` scope. Cleanup is best effort, not secure erasure; [remaining gaps](known-issues.md#confirmed-behavior-and-limitations) matter for privacy.

## Boundaries and errors

Core reports domain/I/O failures through exceptions and `Warnings`; batch export converts expected per-file failures into results. The frontends display messages rather than use a logging framework: CLI writes warnings/errors to stderr and returns 1 for caught errors; Desktop updates `Status`/`Details`. Both avoid catching `OutOfMemoryException` in their broad frontend handlers. Exception text may include private filenames or IDs: redact it before sharing.

The only application HTTP path is explicit CLI `upload`. It does not use `ActivitySource`, authenticate to Adidas or obtain OAuth credentials. [Development](development.md#configuration-and-integrations) describes token handling; [releasing](releasing.md) separates build-time network use and GitHub release permissions from runtime behavior.

## Observed choices and trade-offs

Direct library calls and explicit notifications keep this implementation small; they also couple `Activity` to local trace paths and some presentation formatting (`DurationText`). Synchronous Core operations make CLI usage straightforward; Desktop schedules them in background tasks rather than making every Core API asynchronous. Trace existence is cheap to list, while decoding is deferred until export. These are observed properties, not reconstructed historical ADRs; the repository does not record the original rationale for every choice.

Maps (planned v1.1.0) and new OAuth/credential management (planned v1.2.0) are outside the current architecture. Use the [ADR template](decisions/template.md) for future changes to data formats, external-data boundaries or project responsibilities.
