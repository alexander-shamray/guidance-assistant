# 7. A reply is data, and code checks it

Date: 2026-12-14. Status: accepted.

## Context

A language model can state a wrong figure with confidence and cite a source
that does not hold it. A reader of tax guidance has to be able to trust that a
quotation is one.

## Decision

Ask the model for JSON to a schema: whether the passages cover the question, an
answer, a confidence, and citations that each hold a passage's id and a quote.

Then check the reply in code. Every cited id has to be among the passages that
were retrieved, and every quote has to stand in one of them. The only
differences forgiven are of layout: the kind and number of spaces, the bars of a
table, the bullets of a list, and whether quotation marks are curly. Case,
figures and words are not forgiven. Nor is a quote cut inside a word or a
number: "£90" does not stand in a passage that says "£90,000".

A reply that fails goes back to the model once, with the list of faults. If the
second one fails too, the caller gets an error and not the answer.

Titles and links come from the corpus manifest and never from the model.

## Consequences

- An invented figure can still appear in `answer`, beside a quote that is real
  and does not support it. This check does not see that, so the evaluation
  measures it.
- A quote can still stop at a whole word and leave out the one that turns its
  meaning. That too is for the evaluation.
- The reply has a limit of tokens. One that reaches it is cut off in the middle
  of its JSON, so the prompt allows five citations and the second attempt is
  asked to be shorter. An answer that lists ten conditions therefore quotes
  fewer than it states, and a reader cannot tell which ones were checked.
- A model that paraphrases where it should quote costs a second call.
- The caller waits for the whole answer, since nothing can be shown before it
  is checked.
