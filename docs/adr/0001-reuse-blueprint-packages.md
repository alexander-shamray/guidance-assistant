# 1. Reuse the Blueprint packages

Date: 2026-12-14. Status: accepted.

## Context

A production host needs the same parts whatever it serves: one error shape,
request timeouts, security headers, a correlation id, telemetry with log
redaction, and a pipeline that validates a request before its handler runs.
The Blueprint platform already has them, tested and published as packages.

## Decision

Use `Blueprint.Common.Web`, `.Application` and `.Domain`, pinned to one exact
version, and write nothing here that they already do.

Two parts are left out on purpose:

- `AddCommonWebDefaults` is not called, because it requires an identity
  provider. The host composes the parts it needs itself and adds an API-key
  scheme under a policy that denies by default. It leaves out `ICurrentUser`,
  which Blueprint's idempotency behaviour would need.
- `Blueprint.Common.Infrastructure` is not referenced, because it brings a
  message broker's client and this service has no broker.

## Consequences

- Restoring needs a GitHub token, even though the packages are public.
- The packages bring some that this service does not call, the JWT bearer
  handler among them.
- A transitive package with a known vulnerability fails the build. Its fixed
  version is pinned in `Directory.Packages.props` until the parent moves.
