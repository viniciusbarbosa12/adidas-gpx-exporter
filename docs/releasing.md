# Build automation and release packaging

Source of truth: [CI](../.github/workflows/ci.yml), [release workflow](../.github/workflows/release.yml), [Package.ps1](../scripts/Package.ps1) and [macOS manifest](../packaging/macos/Info.plist). Descriptions below were inspected statically; this documentation change did not trigger a workflow manually, package software or verify current remote run status.

## Continuous integration

Every push and pull request triggers the existing `CI` workflow. Its matrix uses `ubuntu-latest`, `windows-latest` and `macos-latest`, installs SDK `10.0.x`, builds the solution in Release and runs it with `--no-build`, TRX logging and a `TestResults` directory. Test reports are uploaded even on failure when present. Permissions are `contents: read`. A configured matrix is not proof that every current job passes.

## Local package procedure

When packaging is explicitly authorized, use PowerShell 7 on the target OS, from the checkout root:

```sh
pwsh -File scripts/Package.ps1 -Runtime win-x64 -Version 1.0.0
# Target-OS alternatives: linux-x64, osx-x64, osx-arm64
```

`-Version` defaults to `1.0.0` and accepts only numeric `major.minor.patch`; `-OutputDirectory` defaults to `artifacts/packages`. The script rejects an OS-family mismatch. Both macOS architectures are accepted on macOS, but executing a foreign-architecture result is a separate compatibility question.

The script publishes Desktop and CLI separately as self-contained Release apps, with trimming disabled and debug files disabled. It stages under a unique `artifacts/staging/<runtime>-<id>` directory, copies README/project licence/third-party notices, gathers available dependency/runtime notices, and writes a checksum. Its `finally` block checks the staging path's containment before recursive cleanup. Packaging restores dependencies as needed and may use the network; it does not read activity source data.

| Runtime | Archive | Desktop executable inside the extracted package |
| --- | --- | --- |
| `win-x64` | `adidas-gpx-exporter-<version>-win-x64.zip` | `desktop/AdidasGpx.Desktop.exe` |
| `linux-x64` | `adidas-gpx-exporter-<version>-linux-x64.tar.gz` | `desktop/AdidasGpx.Desktop` |
| `osx-x64`, `osx-arm64` | `adidas-gpx-exporter-<version>-<runtime>.tar.gz` | `Adidas GPX Exporter.app/Contents/MacOS/AdidasGpx.Desktop` |

Each archive also contains `cli/AdidasGpx` (`.exe` on Windows), its runtime/native files, README, LICENSE, THIRD_PARTY_NOTICES and a `licenses` directory. SHA256 files sit next to the archives. Extract everything; an executable copied away from its supporting files is not the package. `docs`, skills, `AGENTS.md`, `FORMAT.md` and tests are not bundled by the current script. Source-only references in the shipped README should use repository URLs.

The macOS bundle substitutes the package version into `Info.plist`, declares `AdidasGpx.Desktop` as its executable and a minimum macOS version of `15.0`. Non-Windows packaging sets executable permission bits before archiving. No installer, updater, signing or notarization step exists. Runtime self-containment does not remove native OS prerequisites; see the [user README](../README.md).

## Release workflow and authorization boundary

`Release packages` is triggered manually or by tags matching the broad glob `v[0-9]*`. Four jobs test and package on Windows x64, Linux x64, Intel macOS (`macos-15-intel`) and ARM64 macOS (`macos-latest`). Each job extracts its archive, runs CLI help and runs `CliTests` against the packaged executable via `ADIDAS_GPX_PACKAGED_CLI`, then uploads archive/checksum artifacts. This smoke test does not launch the packaged desktop UI.

Only a run whose `github.ref` is a tag proceeds to `draft-release`, after all package jobs succeed. This includes a manual dispatch targeting a tag: the condition checks the ref, not the event type. That job has `contents: write` and invokes `gh release create --draft --verify-tag --generate-notes`. Manual branch runs produce workflow artifacts, not a GitHub Release. Publishing a draft is not automated.

Version extraction accepts exactly `v<major>.<minor>.<patch>`; any other ref falls back to `1.0.0`, including a tag admitted by the broader trigger glob. See the [versioning risk](known-issues.md#potential-risks-and-follow-up-work). Application project versions, the desktop literal label, and the package version are not maintained from one central value.

Before a separately authorized release, verify intended version/tag agreement, successful native tests and archive contents/checksums, private-data exclusion, licence notices and native launch behavior on each supported OS. Keep credentials in the CI token mechanism. Creating a tag, running a release workflow and publishing a draft are distinct external actions; none is authorized merely by reading this guide or obtaining permission for a local build.
