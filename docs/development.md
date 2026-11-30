# Development, configuration and testing

## Stack and setup

| Component | Declared version / source |
| --- | --- |
| C# / .NET | All five projects target `net10.0`, with implicit usings and nullable reference types enabled. No explicit `LangVersion`, `global.json`, lock file or central package-version file is present. |
| Application version | `1.0.0` in the three application/library project files; the desktop header also contains a literal version string. |
| SQLite access | Microsoft.Data.Sqlite `10.0.15` in [Core](../src/AdidasGpx.Core/AdidasGpx.Core.csproj); no EF or migrations. |
| Desktop | Avalonia, Desktop, Fluent and Inter `11.3.23`; DataGrid `11.3.13` in [Desktop](../src/AdidasGpx.Desktop/AdidasGpx.Desktop.csproj). The declared patch versions differ; do not silently align or upgrade them. |
| Tests | xUnit `2.9.3`, Microsoft.NET.Test.Sdk `17.14.1`, Visual Studio runner `3.1.4`; desktop tests also use Avalonia.Headless.XUnit `11.3.23`. See [core/CLI](../tests/AdidasGpx.Tests/AdidasGpx.Tests.csproj) and [desktop](../tests/AdidasGpx.Desktop.Tests/AdidasGpx.Desktop.Tests.csproj) manifests. |
| Packaging | PowerShell 7, .NET SDK and native archive tools; detailed in [releasing](releasing.md). |

Use a .NET 10 SDK, a supported desktop OS, and NuGet access to build from source. CI selects `10.0.x`; a local SDK is not pinned by the repository. Native Linux prerequisites and source-data preparation are in the [user README](../README.md). Release executables include their runtime; development/building still requires an SDK. No Node, Python or database server is required by the application.

Clone and enter the repository root. Dependency restore occurs implicitly on the normal `dotnet run`, `build`, `test` and `publish` paths. An explicit `dotnet restore AdidasGpx.slnx` is an alternative when dependency diagnosis is authorized; it is not a mandatory extra step. The repository declares no global .NET tool manifest or extra dependency-install script.

Commands below describe the repository configuration. This documentation change did not execute them. Obtain authorization before running commands that restore packages, launch the app, build, test or package; no real source archive is needed to run the synthetic tests.

```sh
# Desktop
dotnet run --project src/AdidasGpx.Desktop -c Release
# CLI help (preserves the original project entry point)
dotnet run --project src/AdidasGpx -- --help
# Solution build and full test suite
dotnet build AdidasGpx.slnx -c Release
dotnet test AdidasGpx.slnx -c Release
```

Keep personal input/output outside the checkout. There is no first-run database initialization, migration, application account, generated configuration file or required environment variable for browsing/exporting.

## Configuration and integrations

| Name / option | Consumer and purpose | Handling |
| --- | --- | --- |
| `STRAVA_ACCESS_TOKEN` | CLI `upload` only, in [Program.cs](../src/AdidasGpx/Program.cs). An externally acquired, unexpired OAuth bearer token with `activity:write` is expected. | Supply only for an authorized upload; do not print, persist or commit it. Acquisition, refresh, login and credential storage are absent. See the README's masked PowerShell example. |
| `ADIDAS_GPX_PACKAGED_CLI` | [CliTests.Run](../tests/AdidasGpx.Tests/CliTests.cs), set by the release workflow to a packaged executable. | Test-only executable-path override, not an app setting. Use only a trusted local build. Clear it to return to normal DLL-based CLI tests. Child processes have `STRAVA_ACCESS_TOKEN` removed. |
| `-Runtime`, `-Version`, `-OutputDirectory` | [Package.ps1](../scripts/Package.ps1) parameters, not runtime settings. | Defaults and supported values are in [releasing](releasing.md). |
| `RELEASE_REF`, `GH_TOKEN`, `GH_REPO`, `RELEASE_TAG` | [Release workflow](../.github/workflows/release.yml) environment: version selection and draft-release creation. | CI-only. `GH_TOKEN` comes from `github.token`; there is no required personal access token in repository files. Do not expose its value. |

The desktop app has no HTTP client or Strava settings. No code reads `appsettings.Local.json` or `.env`; their ignore entries do not create a configuration mechanism. UI filters, selections, validation labels and source choice are in memory and are not saved between launches.

[StravaUpload.UploadAsync](../src/AdidasGpx/StravaUpload.cs) creates an `HttpClient` for `https://www.strava.com/api/v3/`, disables automatic redirects, and sends the chosen GPX as multipart form data (`file`, `data_type=gpx`). It polls `uploads/{id}` at three-second intervals up to ten times. A positive `activity_id` means processing completed; HTTP failures, upload errors and unexpected responses throw. Pending processing after ten polls prints a warning and returns normally, so CLI exit 0 does not always mean an activity is ready. Do not automatically retry an ambiguous upload: inspect Strava first. These statements describe code, not a fresh verification of Strava service policy or a tested account interaction.

## Testing

| Test source | Existing responsibilities |
| --- | --- |
| [SyntheticSource.cs](../tests/AdidasGpx.Tests/SyntheticSource.cs) | Creates an OS temporary SQLite database and synthetic GPS bytes; owns cleanup. Shared with desktop tests via a linked compile item. Never replace it with a personal export. |
| [ActivitySourceTests.cs](../tests/AdidasGpx.Tests/ActivitySourceTests.cs) | Directory/nested ZIP inputs, source immutability, committed WAL, UUID case, malformed metadata, distances/durations, duplicates, unsafe/oversized archive entries, cancellation/disposal |
| [GpsTraceTests.cs](../tests/AdidasGpx.Tests/GpsTraceTests.cs) | Byte order, point values, layout/count validation, coordinate/time boundaries, equal timestamps, cancellation and file-size cap |
| [ExportTests.cs](../tests/AdidasGpx.Tests/ExportTests.cs) | GPX precision/UTC/culture, overwrite prevention, interrupted/cancelled writes, batch errors/skips/cancellation and summary formatting |
| [CliTests.cs](../tests/AdidasGpx.Tests/CliTests.cs) | Starts a CLI process, tests help/argument/token requirements and interactive/list/export behavior; uses a 30-second process timeout |
| [DesktopTests.cs](../tests/AdidasGpx.Desktop.Tests/DesktopTests.cs) | Avalonia headless window/bindings and view-model filtering, selection, progress notifications, export/error recovery, source replacement and formatting |

Use meaningful behavior assertions and the existing fixture when the approved change requires tests. For a focused authorized run:

```sh
dotnet test tests/AdidasGpx.Tests -c Release
dotnet test tests/AdidasGpx.Desktop.Tests -c Release
```

Presence of an assertion is not execution evidence. The suite does not test native pickers, real desktop rendering/DPI, every filesystem-permission failure, a live Strava account, or HTTP response/token-refresh scenarios. There is no coverage-percentage gate in the workflows. Headless tests do not launch a native desktop session.

CLI tests normally locate `src/AdidasGpx/bin/<configuration>/net10.0/AdidasGpx.dll` relative to the checkout. A custom artifacts/output layout can require the packaged-CLI override; the runner does not discover every possible build layout. Do not infer an application regression solely from that test-harness path assumption.

## Debugging and change workflow

Open [AdidasGpx.slnx](../AdidasGpx.slnx) in an IDE with .NET/Avalonia support, choose the CLI or desktop executable project, and use generated synthetic inputs for reproduction. Useful breakpoints are `ActivitySource.List`, `GpsTrace.Decode`, `GpxWriter.Write`, `MainWindowViewModel.LoadAsync` and the two export methods. Debugger launches can restore/build or access private input, so keep them within the task authorization.

For a feature or bug: inspect the relevant method and test, state the required behavior/root cause, make a focused change when authorized, then run only the authorized relevant checks. Preserve CLI contracts, Core/frontend boundaries and local-data handling. Update [affected documentation](README.md#maintenance-policy), inspect the diff, and report evidence and unexecuted checks. Use [known issues](known-issues.md) for recurring Windows file locks, GPS availability, dates and upload ambiguity. Architecture changes can warrant an [ADR](decisions/README.md); ordinary small fixes do not need one.
