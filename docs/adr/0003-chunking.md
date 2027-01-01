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
sentences, list items or table rows. Every piece of a cut table repeats its
header row. Every piece of a list repeats what gives its items their meaning:
the sentence that introduces the list, and the items the first one is nested in.
An item under "You cannot claim for:" says the opposite without those words.
Only an introduction that would fill more than half a chunk is left out.

After a paragraph the next chunk repeats its last whole sentences, up to 240
characters. Nothing is repeated across a heading.

Sizes are in characters, at about four to a token, so that the same corpus
gives the same chunks whichever embedding model reads them.

A chunk's id is a hash of the text that is embedded, its heading path included.
A chunk that did not change keeps its id when the document changes around it, so
the evaluation set can name the chunks it expects.

The model gets the five nearest chunks, and none that is further than 0.55 from
the question. Over the evaluation's questions the nearest chunk of an answer was
at 0.335 or nearer, and that of three questions the corpus does not cover at
0.45 or further. Five others it does not cover had one at 0.22 to 0.33, among
those of the answers. So the distance only saves a call for a question on
another subject, and the model has to refuse the rest. Eight chunks in place of
five put right none of the three answers that were wrong, and took 30% more
tokens and 2.5 seconds more at the median.

## Consequences

- Most chunks are far below the limit, because most sections are.
- A section that only makes sense beside its neighbour is found alone. The
  evaluation showed that, and [record 10](0010-neighbouring-sections.md) brings
  short neighbours along.
- A sentence on another subject than its passage is not found by it.
  [Record 11](0011-sentences-and-dates.md) searches the sentences too.
- An edit to a passage or to a heading above it changes the id, and an
  evaluation question that names it has to be looked at again.
