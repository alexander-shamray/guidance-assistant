# 2. Minimal APIs over a dispatcher

Date: 2026-12-14. Status: accepted.

## Context

The service will have a handful of endpoints. Each one will validate a request,
call one use case and map its result to HTTP. The caller is checked before any
of them, by the host's fallback policy.

## Decision

Map the endpoints with minimal APIs, and put each use case in a handler that
the Blueprint dispatcher calls. An endpoint holds only HTTP.

## Consequences

- A use case is tested without a host, and the MCP server can call the same
  handler later.
- Controllers would bring filters, model binding and conventions that nothing
  here needs.
