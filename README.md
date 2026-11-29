# Adidas GPX Exporter

An unofficial, local-first .NET tool that exports your own adidas Running workouts from the iOS app's shared Documents folder into GPX 1.1. No adidas credentials, partner API, full iPhone backup, subscription, or jailbreak required. Import the GPX into Strava or another compatible service.

> Experimental: the local binary format is undocumented and may change. Only workouts with a complete locally available GPS trace can be exported. This project is not affiliated with adidas, Runtastic, Apple or Strava.

## Quick start (Windows)

1. Install the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) and [Apple Devices](https://support.apple.com/en-us/120402).
2. Connect and unlock your iPhone; trust your computer if prompted.
3. In Apple Devices, choose your phone → **Files → Running**. Save the `RTSportActivities` and `RTSportActivitiesTraceData` directories to the same local parent folder. Include the SQLite WAL file if present. Stop recording first; copy the files as a consistent snapshot. Do not delete or modify files on the phone.
4. Clone this repository and open a terminal in its root. Run:

```powershell
dotnet run --project src/AdidasGpx -- "C:\private\adidas"
```

Select a workout by number and choose a GPX output path. The input can also be a ZIP archive containing the directories. Dates are displayed in UTC.

5. Open [Strava file upload](https://www.strava.com/upload/select) and select the GPX. Check the resulting activity before uploading again to avoid duplicates.

## Commands

```powershell
# List all valid workouts, including those without locally cached GPS.
dotnet run --project src/AdidasGpx -- list "C:\private\adidas.zip"
# Export by UUID shown in list. Substitute your own ID.
dotnet run --project src/AdidasGpx -- export "C:\private\adidas.zip" "aaaaaaaa-aaaa-4aaa-aaaa-aaaaaaaaaaaa" "workout.gpx"
# Help
dotnet run --project src/AdidasGpx -- --help
```

Output files are not overwritten. A local GPS marker means the binary exists; the decoder validates its size, coordinates and timestamps on export. Missing or unsupported traces are rejected, never reconstructed with invented data.

## Optional Strava API upload

The manual upload works without API credentials. For a programmatic upload, register your own application at [Strava API settings](https://www.strava.com/settings/api) and obtain an authorized, unexpired OAuth access token with `activity:write` using the [official OAuth flow](https://developers.strava.com/docs/authentication/). This CLI does **not** implement OAuth registration, login, consent or token refresh; bring your own token. Never post tokens or client secrets in issues or commits. Do not use someone else's credentials.

PowerShell 7:

```powershell
$env:STRAVA_ACCESS_TOKEN = Read-Host 'Strava access token' -MaskInput
try {
    dotnet run --project src/AdidasGpx -- upload "workout.gpx"
} finally {
    Remove-Item Env:STRAVA_ACCESS_TOKEN -ErrorAction SilentlyContinue
}
```

This sends the chosen GPX only when you explicitly run `upload`, via the [official uploads API](https://developers.strava.com/docs/uploads/), and polls processing status for up to ten checks. If the status remains pending or fails, inspect Strava before retrying. No upload has been tested against a real account for this release.

## Local format

See [FORMAT.md](FORMAT.md) for the observed byte layout. The input SQLite is copied to a temporary directory with its WAL before opening, so the original files are not edited. ZIP extraction is restricted to the activity database and GPS files. Temporary copies are removed when normal processing completes. A crash may leave a temporary copy; treat that as private data.

## Build and tests

```sh
dotnet build src/AdidasGpx -c Release
dotnet run --project tests/AdidasGpx.Tests -c Release
```

The tests are a console test harness with synthetic SQLite and GPS fixtures, no real personal data. GitHub Actions builds and runs them on Windows, macOS and Linux. The .NET CLI requires a compatible .NET 10 SDK and NuGet access. The decoder was independently checked against an actual iOS export using Python; the C# build and tests must still be run on a machine with the SDK.

## Privacy and limitations

- Keep source folders, ZIPs, GPS files and tokens outside the repository. `.gitignore` provides defense in depth, not a guarantee.
- Only full cached `gps.bin` traces in the observed layout are supported. Older activities might have only a simplified map or no local trace at all. CSV and heart rate files are not decoded in this version.
- GPX preserves stored GPS points, elevation and UTC timestamps. Strava may recalculate moving time, elevation, distance and calories. No guarantee of identical summaries or platform-specific awards.
- Only sport IDs 1 (running) and 19 (walking) are mapped; other types are shown as numeric IDs. Verify the sport type in Strava after import.
- No background sync, phone file retrieval automation, or batch export in this MVP.

## Roadmap

- A desktop UI with date filtering and bulk export.
- Optional Strava OAuth with secure local token handling and duplicate detection.
- Additional trace formats, heart rate and automated tests against more app versions.

## License

MIT. See [LICENSE](LICENSE). Only source code and synthetic fixtures are intended for publication.
