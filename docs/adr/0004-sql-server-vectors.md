# 4. SQL Server holds the vectors

Date: 2026-12-14. Status: accepted.

## Context

The corpus gives a few hundred chunks, and the service also needs ordinary
tables. A separate vector database would be a second store to run, back up and
keep in step.

## Decision

Use SQL Server 2025 and its `vector` type for both. The chunks go through
`Microsoft.Extensions.VectorData`, with the SQL Server provider of the .NET
Community Toolkit, and the other tables through EF Core. Both are in one
database.

Search compares the question with every vector and uses no vector index. The
distance is cosine: 0 is the same direction, and a smaller number is nearer.

Each embedding model has a collection of its own, named after it, because
vectors of two models cannot be compared.

An ingest records when it starts and when it completes. A collection counts as
ready only if its newest run completed, and then it names the corpus version it
was filled from.

## Consequences

- An exact search costs more as the corpus grows. At tens of thousands of
  chunks an index would be worth measuring.
- While an ingest runs the collection is not ready, even if the one before it
  had completed.
- SQL Server takes seconds to start, so the tests share one container and each
  has its own database.
