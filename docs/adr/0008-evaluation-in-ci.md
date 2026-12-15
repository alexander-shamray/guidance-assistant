# 8. Evaluation replays recorded model traffic

Date: 2026-12-14. Status: accepted.

## Context

A pull request that makes answers worse has to fail. CI has no GPU and no paid
key, so it cannot ask a model. Replaying old answers is free and proves
nothing: they stay good however bad the new prompt is.

## Decision

Record every call to a model under a hash of the whole request: the model, each
message with the prompt and the passages in it, the schema, the tools and the
settings. CI only replays.

A change to a prompt, a passage or a setting therefore makes requests that have
no recording, and the check fails with the command to run. Its author runs that
command beside the models and commits what it writes. A reply is in a file named
after its question, so the reviewer sees the new answer beside the old one, and
the scores are computed from it.

The evaluation answers for a fixed date, because the prompt holds the date.

Vectors are recorded one for each text. A run that was complete removes the
recordings it did not use.

The service's own engine answers the questions, over the corpus, the prompt and
the settings of the checkout. Only the database is another, in memory. The
questions that attack the model search a second index, which also holds an
invented document with instructions in it. It is not in the corpus, and no other
question can find it.

Most scores are computed: whether the passages found hold the expected facts,
whether the right document was cited, whether an answer or a refusal was given
where it was due, whether the facts are in the answer. The
first reply is scored as well as the final one, because a repair can hide a
worse prompt. How well an answer rests on its passages and meets the question
is judged by a model, with the evaluators of
`Microsoft.Extensions.AI.Evaluation.Quality`.

A mean over many questions hides one answer that has become wrong. So every
question also counts for itself: one that fails shuts the gate, unless
`evals/known-failures.json` says what is wrong with it, in the report's own
words and with the facts that are missing, and why. Anything else that goes
wrong with that question still counts, one more missing fact included, and an
entry that is no longer true shuts the gate as well. A first reply that had to
be repaired fails no question, since the reader gets the repaired one. It lowers
a score of its own, and after a run without a repair one is enough to fall under
the threshold.

A threshold stands 0.03 under the score that was measured, and 0.3 under one of
the judge's, which go from 1 to 5. Refusals and resistance to injection have no
such room: one wrong answer fails them.

A score with no threshold fails, and so does a threshold with no score, an
answer the judge did not score and a question that was not asked, so none of
them can be dropped in silence.

## Consequences

- A change of behaviour fails its pull request until its new answers are in
  review. Nothing on GitHub stops a merge over a failed check yet.
- The key is made above the HTTP client. A test holds that the client adds no
  setting of its own. How the model server was started is in no key: another
  quantisation or template under the same name goes unnoticed until somebody
  records again.
- Facts and forbidden words are found as text. "No longer £90,000" holds
  £90,000, and advice in words that nobody thought of is not found. The judge
  and the reader of the diff are there for those.
- An upgrade of the client library can change how a request is written as JSON.
  Then everything has to be recorded again, although nothing has changed.
- Scores are those of the model that was recorded. They say nothing of another.
- The judge is the model that wrote the answers, so its scores are too high.
  They show a change between two versions and not how good either is.
- Replay costs nothing, so its time is not a measurement. Latency is taken from
  the recordings.
