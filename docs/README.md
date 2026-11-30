# Engineering guide

This is the source-checkout guide for contributors and coding agents. Start with the [user README](../README.md) for installation and operation, or [AGENTS.md](../AGENTS.md) for execution policy. The application implementation is authoritative when prose disagrees with code.

| Task | Read | Start in source |
| --- | --- | --- |
| Understand projects, dependencies and lifecycle | [Architecture](architecture.md) | [Solution](../AdidasGpx.slnx) |
| Investigate input, GPS or export behavior | [Business rules](business-rules.md), [binary format](../FORMAT.md) | [ActivitySource](../src/AdidasGpx.Core/ActivitySource.cs), [GpsTrace](../src/AdidasGpx.Core/GpsTrace.cs) |
| Set up, debug or select tests | [Development](development.md) | [Core tests](../tests/AdidasGpx.Tests), [desktop tests](../tests/AdidasGpx.Desktop.Tests) |
| Package or investigate automation | [Releasing](releasing.md) | [Package.ps1](../scripts/Package.ps1), [workflows](../.github/workflows) |
| Diagnose a failure or assess a limitation | [Known issues and troubleshooting](known-issues.md) | Follow the referenced method/test |
| Record a new architecture choice | [ADRs](decisions/README.md) | [Template](decisions/template.md) |

## Evidence conventions

The guide describes the v1.0.0 implementation inspected for this documentation change. **Confirmed** means supported by the referenced source or test definition; it does not imply a test was executed. **Potential risk** describes a code-supported concern without a reproduced failure. **Unverified** means evidence was not obtained in this review. Runtime and external-platform claims need their own dated execution evidence.

No builds, tests, lint, package installation or live integration calls were executed for this documentation change. Command blocks are derived from the project files, scripts and workflows. Do not infer current CI success or release availability from their presence.

## Maintenance policy

Update knowledge in the same change as the behavior it describes:

| Change | Update |
| --- | --- |
| Project boundaries, entry points, source lifecycle | `architecture.md`; `AGENTS.md` only if routing/constraints change |
| Input schema, units, decoder, export or filtering rules | `business-rules.md`; `FORMAT.md` only for supported byte-layout changes |
| Dependencies, configuration or test organization | `development.md` |
| Packaging, versions, runners, release permissions | `releasing.md` and user-facing README instructions |
| Reproduced defect, resolved limitation or new evidence | `known-issues.md`; remove or revise outdated findings |

Keep details in one place and link to them. Preserve the distinction between observed implementation and future proposals. Re-check relative links and cited symbols, keep examples synthetic, and state which checks actually ran. Skills should point to maintained documents rather than copy their rule tables. Engineering documents and skills live in the source checkout; the current release script does not bundle them.
