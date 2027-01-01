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

Each embedding model has a collection of its own for each vector size, named
after both, because vectors of two models cannot be compared.

An ingest takes a lock on its collection, and a second one at the same time is
refused. SQL Server gives the lock away when the connection that holds it is
lost, so the ingest asks for it before each write and stops when it is gone. It records when it starts and when it completes. A collection counts as
ready only if the last run started on it completed. The run carries a version
made from the ids of all its chunks and their sentences, so a changed text,
title or chunk size shows as another version.

## Consequences

- An exact search costs more as the corpus grows. At tens of thousands of
  chunks an index would be worth measuring.
- While an ingest runs the collection is not ready, even if the one before it
  had completed.
- SQL Server takes seconds to start, so the tests share one container and each
  has its own database.
