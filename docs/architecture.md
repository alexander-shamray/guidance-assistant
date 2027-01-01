# Architecture

One service, one program that fills its database, and two models that run
elsewhere.

```mermaid
flowchart LR
  gov["GOV.UK pages"] -- fetch --> corpus["data/corpus<br/>committed Markdown"]
  corpus -- "ingest: cut, embed" --> sql[("SQL Server 2025<br/>passages and vectors")]
  caller(["caller"]) -- "POST /api/ask" --> api["API"]
  api -- "question as a vector" --> embed["embedding model"]
  api -- "nearest passages" --> sql
  api -- "passages and question" --> chat["chat model"]
  api -- "answer with checked quotations" --> caller
  api -. "traces, metrics, logs" .-> dashboard["Aspire Dashboard"]
```

## A question

1. The key in `X-Api-Key` names the caller. One who asks too often gets a 429
   with `Retry-After` (`caller.overLimit`), and so does anyone while too many
   questions are being answered (`service.busy`); `Limits:RequestsPerMinute` and
   `Limits:MaxConcurrent` set both. A body over 8 KB is a 413, and a question
   that is too long a 400.
2. The question becomes a vector, and the database returns the five nearest
   passages that are near enough. With none, the answer is "not covered" and no
   chat model is asked. Short sections beside a found one come along, and so do
   the passages that hold a sentence near to the question or a date it names.
   The service does not start unless `Models:Chat:ContextTokens`, which says what
   the chat model holds, covers an estimate of the longest prompt this can make,
   with its replies.
3. The model gets the passages and the question, and replies with an answer and
   quotations in JSON.
4. Code checks the reply: each quotation must stand in the passage it names,
   letter for letter. A reply that fails is sent back once with its faults, and
   a second failure is an error. No unchecked reply reaches the caller.

The check proves that the quotations are real. It does not prove that the
answer follows from them: that is for an evaluation to measure.

## A corpus

`fetch` is run by hand, and its result is reviewed and committed like code.
`ingest` cuts each page along its headings, embeds the passages and sentences
that are new and deletes those that are gone. The database remembers which
corpus it holds, and the service is not ready while that is not its own.

## The projects

| Project | Holds | Depends on |
| --- | --- | --- |
| `GuidanceAssistant.Core` | Cutting, retrieval, the prompt, the check, the handler | Abstractions for models and vector stores |
| `GuidanceAssistant.Infrastructure` | SQL Server, the model clients, the GOV.UK client | `Core` |
| `GuidanceAssistant.Api` | The HTTP host | `Infrastructure` |
| `GuidanceAssistant.Ingestion` | `fetch` and `ingest` | `Infrastructure` |

`Blueprint.Common.*` packages bring the dispatcher, the result type, problem
details, health checks and telemetry. What was taken and what was left is in
[record 1](adr/0001-reuse-blueprint-packages.md).

Both programs are in one image, so the corpus the service answers from and the
one that fills the database cannot differ.

## Why it is so

The decisions are in [`adr`](adr): how passages are cut
([3](adr/0003-chunking.md)) and found
([11](adr/0011-sentences-and-dates.md)), why the vectors are in SQL Server
([4](adr/0004-sql-server-vectors.md)), how models are reached
([5](adr/0005-model-endpoints.md)) and how much of a context they need
([12](adr/0012-context-window.md)), how prompts change
([6](adr/0006-prompt-versions.md)), and what is checked in a reply
([7](adr/0007-structured-output.md)).
