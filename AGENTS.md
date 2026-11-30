# Adidas GPX Exporter: agent guide

## Project and boundaries

An unofficial, local-first exporter for the observed iOS adidas Running Documents layout. C# projects target .NET 10; the desktop app uses Avalonia. See [architecture](docs/architecture.md) and [dependency versions](docs/development.md#stack-and-setup).

- `src/AdidasGpx.Core`: SQLite/WAL import, activity model, binary GPS decoding, GPX and batch export. Its namespace remains `AdidasGpx`.
- `src/AdidasGpx`: original CLI and optional token-based Strava upload. Preserve its project path, commands, UTC output and exit codes.
- `src/AdidasGpx.Desktop`: Avalonia views, view model and presentation rows. Uses Core, not the CLI.
- `tests`: synthetic core/CLI tests and Avalonia headless tests. Start with the [coverage map](docs/development.md#testing).
- `scripts/Package.ps1`, `packaging`, `.github/workflows`: portable packages and automation; see [releasing](docs/releasing.md).

## Work and permissions

- Read the affected implementation and relevant tests before proposing changes. Establish a bug's root cause before fixing it; distinguish static findings, assumptions and runtime evidence.
- Follow the user's requested scope. Analysis/review requests do not authorize code edits. Preserve unrelated uncommitted changes.
- Make the smallest sufficient change. Reuse existing components and naming, formatting and patterns; avoid incidental refactoring, abstractions or dependency changes. Justify any necessary new dependency and obtain authorization before adding or upgrading it.
- Do not invent business requirements or treat planned features as implemented. Preserve compatibility unless explicitly instructed otherwise.
- Do not run builds, tests, lint, package installations or migrations without explicit authorization. Commands in documentation and skills are references, not permission. Read-only inspection and diff review are allowed.
- Do not commit, push, merge, tag, deploy or publish without explicit authorization. Keep each authorization within its stated scope.
- Review the final diff. Report changed behavior, validation actually performed, unexecuted checks, assumptions and remaining risks. Never claim tests passed without execution evidence.
- Use English for documentation and communication unless the user explicitly requests another language.

## Implementation constraints

- Keep shared data operations in Core; keep pickers, UI state and notifications in Desktop. Match the existing explicit `INotifyPropertyChanged` and click-handler pattern.
- Preserve .NET 10 and Windows, Linux and macOS support. Do not introduce paid dependencies.
- Preserve the observed decoder algorithm and GPX coordinate/time accuracy. [FORMAT.md](FORMAT.md) is the byte-layout reference; [business rules](docs/business-rules.md) explain validation and export semantics. Never fabricate missing GPS points.
- Keep activity processing local. The CLI's explicit Strava upload is the existing external-data boundary. Maps and new OAuth functionality are future scope, not v1.0.0 behavior.
- Treat input databases as private snapshots. Read copied SQLite/WAL files; never update or migrate original inputs. There is no EF model or migration workflow.
- Keep `ActivitySource` alive while its ZIP trace paths are in use. Preserve cancellation, cleanup, overwrite protection and per-activity batch results.
- Never commit personal ZIPs, coordinates, extracted databases, GPX, tokens or credentials. Use generated synthetic fixtures only. Redact paths/IDs from shared diagnostics; `.gitignore` is not a security boundary.
- Add meaningful tests when the approved change requires them; do not add tests for wording, incidental structure or unrelated behavior.

## Read only what the task needs

[Documentation index](docs/README.md) routes by task. [Known issues](docs/known-issues.md) separates confirmed behavior, potential risks and unverified capabilities. Update the relevant document when its behavior or workflow changes; follow the [maintenance policy](docs/README.md#maintenance-policy). Record substantive new architecture decisions using the [ADR guide](docs/decisions/README.md).

Repository-local skills, to read when relevant or explicitly invoked:

| Skill | Use when |
| --- | --- |
| [adidas-trace-investigation](.agents/skills/adidas-trace-investigation/SKILL.md) | Investigating/reviewing import, missing GPS, binary validation or GPX fidelity problems. |
| [adidas-docs-maintenance](.agents/skills/adidas-docs-maintenance/SKILL.md) | Updating project knowledge after implementation, configuration or workflow changes. |

Ordinary feature work and small reviews need only this guide and the affected source; do not load every document or skill by default.
