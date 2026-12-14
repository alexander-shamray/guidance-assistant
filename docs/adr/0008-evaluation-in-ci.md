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

## Consequences

- A change of behaviour cannot reach `main` without its new answers in review.
- An upgrade of the client library can change how a request is written as JSON.
  Then everything has to be recorded again, although nothing has changed.
- Scores are those of the model that was recorded. They say nothing of another.
- Replay costs nothing, so its time is not a measurement. Latency is taken from
  the recordings.
