---
name: adidas-docs-maintenance
description: Reconcile Adidas GPX Exporter engineering documentation and agent guidance with actual source, tests, dependency manifests and packaging workflows. Use after relevant repository changes or for a requested documentation accuracy review.
---

# Maintain project knowledge

Start with [AGENTS.md](../../../AGENTS.md) and the [documentation index and maintenance policy](../../../docs/README.md). This workflow does not authorize application changes, tool installation, validation runs or Git publication by itself.

1. Inspect the diff and affected implementation before changing prose. Read the necessary current methods, test assertions, project references and workflow conditions; do not assume the existing README is accurate.
2. Route by subject: [architecture](../../../docs/architecture.md) for boundaries/lifetimes, [rules](../../../docs/business-rules.md) for input/export semantics, [development](../../../docs/development.md) for versions/configuration/tests, [releasing](../../../docs/releasing.md) for package/CI behavior, and [known issues](../../../docs/known-issues.md) for findings. Keep the root guide short and avoid creating a separate page for every class.
3. Preserve the source/release distinction: `Package.ps1` copies selected user/licensing documents, not this engineering tree. Use repository URLs for source-only references added to the shipped README. Version labels, project versions, tag parsing and archive names have separate sources; verify each when relevant.
4. Classify claims as source-confirmed, inferred/potential or unverified. A workflow definition does not prove a run passed; a test name does not prove execution or complete coverage. Describe future maps/OAuth separately from current capabilities. Record original architecture rationale as unknown when unsupported.
5. Update one authoritative location per fact and link to it. Leave [FORMAT.md](../../../FORMAT.md) as the observed binary-layout reference. Use the [ADR guide](../../../docs/decisions/README.md) for real substantive decisions; do not create retrospective approvals or invented alternatives.
6. Review the resulting prose, relative links/source symbols, version/command agreement, redacted examples and scope. Record which static checks and authorized runtime checks actually ran. If docs-only work reveals a bug, document it instead of silently fixing code/tests/dependencies/workflows.

Deliver a concise file/claim summary, material corrections, remaining unknowns and validation limits. Remove or revise resolved findings rather than accumulating stale warnings. Read additional documents only when the changed subject requires them.
