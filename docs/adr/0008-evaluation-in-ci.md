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
command beside the models and commits what it writes. The reviewer sees the new
answers in the diff, and the scores are computed from them.

The evaluation answers for a fixed date, because the prompt holds the date.

Vectors are recorded one for each text. A run that was complete removes the
recordings it did not use.

The service's own engine answers the questions, over the corpus, the prompt and
the settings of the checkout. Only the database is another, in memory. The
questions that attack the model search a second index, which also holds an
invented document with instructions in it. It is not in the corpus, and no other
question can find it.

Most scores are computed: whether the right document was found and cited,
whether a refusal was due, whether the expected facts are in the answer. The
first reply is scored as well as the final one, because a repair can hide a
worse prompt. How well an answer rests on its passages and meets the question
is judged by a model, with the evaluators of
`Microsoft.Extensions.AI.Evaluation.Quality`.

A score with no threshold fails, and so does a threshold with no score, so
neither can be dropped in silence.

## Consequences

- A change of behaviour cannot reach `main` without its new answers in review.
- An upgrade of the client library can change how a request is written as JSON.
  Then everything has to be recorded again, although nothing has changed.
- Scores are those of the model that was recorded. They say nothing of another.
- The judge is the model that wrote the answers, so its scores are too high.
  They show a change between two versions and not how good either is.
- Replay costs nothing, so its time is not a measurement. Latency is taken from
  the recordings.
