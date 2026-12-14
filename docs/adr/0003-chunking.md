# 3. Chunks follow the headings

Date: 2026-12-14. Status: accepted.

## Context

An answer cites the passage it rests on, so a passage has to make sense alone
and to be short enough that a reader can check it. The guidance is written in
short sections under descriptive headings.

## Decision

Cut every document at its headings. A chunk keeps the document's title and the
headings above it as its heading path, which is indexed with the text.

A section longer than 1,600 characters is cut between its blocks, then between
sentences, list items or table rows. The next chunk repeats up to 240
characters from the end of the one before, or the header row if a table was
cut. Nothing is repeated across a heading.

Sizes are in characters, at about four to a token, so that the same corpus
gives the same chunks whichever embedding model reads them.

A chunk's id is a hash of its heading path and text. A chunk that did not
change keeps its id when the document changes around it, so the evaluation set
can name the chunks it expects.

## Consequences

- Most chunks are far below the limit, because most sections are.
- A section that only makes sense beside its neighbour is found alone. The
  retrieval evaluation is what would show that.
- An edit to a passage or to a heading above it changes the id, and an
  evaluation question that names it has to be looked at again.
