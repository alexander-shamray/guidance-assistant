# 5. Models behind one API shape

Date: 2026-12-14. Status: accepted.

## Context

The service has to run on a local model at no cost and on a hosted one in
production, with the same code.

## Decision

Call every model through OpenAI's API shape and the `IChatClient` and
`IEmbeddingGenerator` abstractions. An endpoint, a key and a model name are
settings. llama.cpp, Ollama, OpenAI and Azure OpenAI all serve that shape.

The chat model and the embedding model are configured apart, since they are
often served apart.

The size of a vector is a setting too, and is sent with the request, because
some models can give several. A vector of any other size is refused with both
sizes in the message.

## Consequences

- What only one vendor offers is out of reach without leaving the abstraction.
- Servers differ inside the same shape. llama.cpp refuses tools together with a
  response schema, for one, so a request that works against one server has to be
  tried against the others.
- The size check catches a server that ignores the requested size. It does not
  catch another model that gives the same one.
- Changing the embedding model means a new ingest into a new collection. The
  old collection stays until someone removes it.
