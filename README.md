# Adidas GPX Exporter

An unofficial, local-first desktop app and CLI for exporting your own adidas Running activities to GPX 1.1. Built with C#, .NET 10 and Avalonia for Windows, Linux and macOS. MIT licensed, with no paid dependencies.

Browse activities, search by sport/date/ID, filter dates, and export one activity or a selection. Import the resulting GPX into [Strava](https://www.strava.com/upload/select) or another compatible service.

> The supported source is a copy of the **iOS app's shared Documents folder**, or a ZIP containing that layout. This is not a general importer for Adidas account-download archives, Android data, or full phone backups. The binary format is undocumented and may change. Only complete, locally cached GPS traces can be exported.

## Installation

Download the matching archive from [GitHub Releases](https://github.com/viniciusbarbosa12/adidas-gpx-exporter/releases) when a release is available. v1.0.0 packaging is configured; building this source does not publish a release.

| Platform | Archive suffix | Desktop application |
| --- | --- | --- |
| Windows, Intel/AMD 64-bit | `win-x64.zip` | `desktop/AdidasGpx.Desktop.exe` |
| Linux, Intel/AMD 64-bit | `linux-x64.tar.gz` | `desktop/AdidasGpx.Desktop` |
| macOS, Intel | `osx-x64.tar.gz` | `Adidas GPX Exporter.app` |
| macOS, Apple Silicon | `osx-arm64.tar.gz` | `Adidas GPX Exporter.app` |

Extract the **entire archive** before launching. Each package includes the desktop app, a separate `cli` directory, the .NET runtime, licence notices and this guide. No SDK or separately installed .NET runtime is needed. Optional `.sha256` files let you verify the archive checksum.

Use a [currently supported .NET 10 operating system](https://github.com/dotnet/core/blob/main/release-notes/10.0/supported-os.md). The macOS application bundle requires macOS 15 or later. Linux desktop support uses X11 or XWayland and requires native libraries; on Ubuntu/Debian:

```sh
sudo apt install libx11-6 libice6 libsm6 libfontconfig1
./desktop/AdidasGpx.Desktop
```

Other distributions may use different package names. A desktop file picker service (portal or GTK) must also be available. These archives are portable applications, not installers. They are unsigned; Windows or macOS may show publisher warnings. Signing/notarization is not configured in v1.0.0.

## Prepare your activity data

1. Stop recording in adidas Running before copying files. Copy a consistent snapshot; do not edit or delete files on your phone.
2. On Windows, connect and unlock your iPhone, install/open [Apple Devices](https://support.apple.com/en-us/120402), and trust your computer if prompted. Under your phone's **Files → Running**, save `RTSportActivities` and `RTSportActivitiesTraceData` into the same local parent directory. Include the database's `-wal` file when present. On macOS, use Finder's device file sharing where available. On Linux, obtain the copied folder using a supported phone transfer method on another machine if necessary.
3. Keep this data outside the repository. Open the copied parent folder directly, or ZIP it without changing its internal layout:

```text
Documents/
  RTSportActivities/
    sport-activities-<account>.sqlite
    sport-activities-<account>.sqlite-wal  (if present)
  RTSportActivitiesTraceData/
    <activity-uuid>/traces/gps.bin
```

The application does not retrieve files from your phone or log into Adidas. A ZIP may contain an additional enclosing folder. Missing local traces cannot be recovered from simplified maps or reconstructed with invented coordinates.

## Desktop usage

1. Launch the desktop app and choose **Open ZIP…** or **Open folder…**.
2. Review the activity date, sport, distance, duration, average pace and GPS availability. Dates and date filters use your computer's local time zone; both ends of a date range are inclusive. Pace uses recorded duration and distance, not inferred moving time.
3. Search by sport, displayed date or activity ID. Use **Reset filters** to restore the full list.
4. Click a row and choose **Export activity…**, or check rows and choose **Export selected…**. **Select visible GPS** selects the visible rows with a GPS file. Changing filters deselects hidden rows, so bulk export always applies to visible selections.
5. Choose a new `.gpx` filename for an individual export, or an existing output folder for bulk export. Existing files are never overwritten. Bulk export skips existing files, continues past individual failures, and reports each outcome under **Details and export results**.

“Available (unvalidated)” means `gps.bin` exists. Its structure, coordinates and timestamps are validated during export; successful exports show “Validated”. An activity without a GPS file remains visible but cannot be selected for export. Use **Cancel** to stop importing/exporting. Completed exports remain; incomplete temporary GPX files are removed when filesystem permissions and locks allow cleanup. Closing during work cancels it and waits for the operation to finish.

The app displays import warnings for unreadable databases, invalid rows and duplicate IDs. Duplicate selection is deterministic: prefer a record with a local trace, then the first database in path order. Correct the source snapshot if conflicting metadata matters.

## Run from source

Install the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0), clone the repository, and run from its root:

```sh
dotnet run --project src/AdidasGpx.Desktop -c Release
```

Close any running copy before rebuilding it on Windows, where the executable and loaded libraries can be locked.

The desktop app contains no network client, telemetry, online maps or automatic uploads. A map preview is planned for v1.1.0; new Strava OAuth and credential management are planned for v1.2.0.

## CLI compatibility

The original CLI project and commands remain available. Substitute your own paths and an ID returned by `list`:

```sh
# Interactive selection
dotnet run --project src/AdidasGpx -- "/private/adidas"
# List activities, including those without GPS
dotnet run --project src/AdidasGpx -- list "/private/adidas.zip"
# Export one activity
dotnet run --project src/AdidasGpx -- export "/private/adidas.zip" "aaaaaaaa-aaaa-4aaa-aaaa-aaaaaaaaaaaa" "workout.gpx"
# Help
dotnet run --project src/AdidasGpx -- --help
```

For a release package, replace `dotnet run --project src/AdidasGpx --` with `./cli/AdidasGpx` (Windows: `.\cli\AdidasGpx.exe`). CLI dates remain UTC and exit codes remain 0 for normal completion and 1 for errors. Recoverable import warnings go to stderr.

### Existing optional Strava CLI upload

Manual upload through the [Strava website](https://www.strava.com/upload/select) needs no API credentials. The existing CLI upload command is preserved and sends a GPX only when you explicitly run it. There is no Strava integration in the v1.0.0 desktop app.

For CLI API upload, register your own app at [Strava API settings](https://www.strava.com/settings/api) and supply an unexpired OAuth token authorized for `activity:write`. Follow [Strava's official OAuth documentation](https://developers.strava.com/docs/authentication/). Login, token acquisition and refresh remain outside this version.

PowerShell 7:

```powershell
$env:STRAVA_ACCESS_TOKEN = Read-Host 'Strava access token' -MaskInput
try {
    dotnet run --project src/AdidasGpx -- upload "workout.gpx"
} finally {
    Remove-Item Env:STRAVA_ACCESS_TOKEN -ErrorAction SilentlyContinue
}
```

This uses the [official uploads API](https://developers.strava.com/docs/uploads/) and checks processing status up to ten times. Pending processing returns normally after displaying a warning; inspect Strava before retrying to avoid duplicates. Live account uploads have not been verified for v1.0.0. Never put tokens or client secrets in source files, screenshots, logs or issues.

## Privacy, reliability and limitations

- Activity processing is local. The CLI's explicit Strava upload is the only application network operation. NuGet package restore requires internet access when building from source.
- Originals are not modified. SQLite and its WAL are copied before reading; selected ZIP contents are extracted into an application-owned temporary directory. A live/changing database is not a consistent snapshot: copy from a stopped activity recording first.
- Temporary copies are removed on normal completion/source replacement. A crash, forced termination or filesystem lock may leave `adidas-gpx-*` folders in your OS temporary directory. These contain private data; remove only this app's abandoned folders after closing the app. Cleanup is ordinary deletion, not secure erasure.
- ZIP imports are restricted to recognised databases/WALs and GPS files, with a 512 MiB selected-data limit and 100,000-entry limit. Database/WAL pairs are limited to 512 MiB, and individual GPS reads to 64 MiB. These bounds protect memory/disk usage and can reject unusually large datasets.
- GPX preserves all decoded points, elevation and UTC millisecond timestamps. No smoothing, interpolation or pause inference is applied. Other platforms may recalculate distance, moving time, elevation and calories.
- The observed binary layout requires at least two points. Unsupported layouts, incomplete traces, invalid coordinates and decreasing timestamps are rejected. See [FORMAT.md in the source repository](https://github.com/viniciusbarbosa12/adidas-gpx-exporter/blob/main/FORMAT.md); it is not bundled in release archives.
- Only running (sport ID 1) and walking (19) have friendly mappings. Other sports remain numeric. Heart rate, cadence, additional formats, maps and automatic synchronization are outside v1.0.0.
- Keep ZIPs, GPS files, databases, exported GPX and credentials outside Git. `.gitignore` helps but is not a guarantee. All automated fixtures are generated synthetic data.

## Development and validation

```sh
dotnet build AdidasGpx.slnx -c Release
dotnet test AdidasGpx.slnx -c Release
```

The solution contains a shared `AdidasGpx.Core` library, the original `AdidasGpx` CLI, the Avalonia `AdidasGpx.Desktop` application, and two xUnit test projects. Tests cover synthetic SQLite/WAL and ZIP inputs, decoder boundaries, GPX precision and failure cleanup, batch results/cancellation, CLI compatibility, desktop filtering/selection/errors, and a headless window with real bindings.

CI builds and tests on Windows, Linux and macOS. Native file pickers, display scaling, OS packaging and platform launch behavior also need manual smoke checks on each target OS; headless tests do not establish those work. No real personal data or Strava account is required by the tests.

### Build a release archive locally

Use PowerShell 7 (`pwsh`) on the matching target OS:

```sh
pwsh -File scripts/Package.ps1 -Runtime win-x64
# Other targets: linux-x64, osx-x64, osx-arm64
```

Archives and checksums are written to `artifacts/packages/`. Native libraries remain alongside each executable; keep them together. Trimming and Native AOT are not enabled.

The release workflow tests and packages all four targets. Manual runs against branches upload CI artifacts only. Runs against tag refs, including a manual run targeting a tag, also prepare a **draft** GitHub Release for maintainer review. The workflow does not automatically publish the draft. Creating tags, triggering release automation or publishing releases requires separate maintainer authorization.

## Contributing and licence

Start with the [engineering guide](https://github.com/viniciusbarbosa12/adidas-gpx-exporter/blob/main/docs/README.md) for architecture, business rules, configuration, tests, release behavior, known issues and ADRs. Coding agents should read [AGENTS.md](https://github.com/viniciusbarbosa12/adidas-gpx-exporter/blob/main/AGENTS.md). These source-checkout documents are not bundled with portable releases.

Use small, focused changes and synthetic fixtures. Run the relevant solution tests when authorized before submitting a pull request, and report unexecuted checks. For bug reports, include the application version, OS, source layout and a redacted error message; do not attach real activity archives, GPS coordinates, account databases or tokens.

MIT: see [LICENSE](LICENSE). Bundled dependencies have their own licences: see [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md). This project is not affiliated with adidas, Runtastic, Apple or Strava.
