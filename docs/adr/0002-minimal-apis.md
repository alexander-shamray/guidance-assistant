# 2. Minimal APIs over a dispatcher

Date: 2026-12-14. Status: accepted.

## Context

The service has a handful of endpoints. Each one checks the caller, validates
a request, calls one use case and maps its result to HTTP.

## Decision

Map the endpoints with minimal APIs, and put each use case in a handler that
the Blueprint dispatcher calls. An endpoint holds only HTTP.

## Consequences

- A use case is tested without a host, and the MCP server can call the same
  handler later.
- Controllers would bring filters, model binding and conventions that nothing
  here needs.
