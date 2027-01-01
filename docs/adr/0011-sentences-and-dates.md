# 11. A sentence or a date can bring its passage

Date: 2027-01-01. Status: accepted.

## Context

Two answers of the evaluation stayed wrong after
[record 10](0010-neighbouring-sections.md), and for two reasons.

"How long do I have to keep my records?" has an answer for VAT, and it is one
sentence in a passage on what happens after a VAT registration is cancelled.
The vector of that passage says "cancelled" and not "records", so the passage
was the 103rd nearest. To search each guide on its own did not help: the
passage was not near the top of its own guide either.

"Which tax year is the Self Assessment return due on 31 January 2027 for?"
names a date. By meaning every deadline is near it, whatever its day, and the
two passages that give the year were the 43rd and the 51st.

## Decision

Every sentence of every passage gets a vector of its own, without the headings
above it. The three sentences nearest to a question bring the passages they
stand in. With the headings in front, the one on VAT records falls from third
to seventh.

When the question names a full date, the five nearest sentences out of those
that hold the same date do so too. Code reads the dates, in the question and in
the corpus, and no model does.

These passages come after the five nearest and their neighbours, so nothing
that was found before is lost. When no passage is near enough to the question
as a whole, its sentences are not searched, and no chat model is asked, as
before.

`Retrieval:SentenceTopK` and `Retrieval:DatedSentenceTopK` set the two numbers,
and 0 turns either off. Measured on the evaluation's questions, without asking a
model. The facts are counted over the 23 questions that expect one, without the
two that also attack the model:

| Sentences, and with the date | The passages hold every fact | Characters per question, about |
|---|---|---|
| None | 21 of 23 | 2,100 |
| 3, and none | 22 of 23 | 2,400 |
| 3, and 2 | 22 of 23 | 2,400 |
| 3, and 3 | 23 of 23 | 2,500 |
| 3, and 5 | 23 of 23 | 2,500 |
| 6, and 5 | 23 of 23 | 3,100 |

Three sentences are the fewest that find the passage on VAT records. Three with
the date are the fewest that find the tax year, and the service takes five,
which cost next to nothing more.

One search over passages and sentences together, without the neighbours, was
worse than what was there: it lost questions that were right.

## Consequences

- The corpus has 1,287 sentences beside its 358 passages, so a first ingest
  embeds more than four times as many texts, most of them short.
- The recorded vectors grow from 2 MB to 9 MB, and a changed embedding
  model rewrites them all.
- A question takes one more search, and two more when it names a date.
- The sentences are in a collection of their own. A database filled before this
  record is not ready until `ingest` has run again, because the version of the
  passages now covers their sentences.
- A date counts only when it is written in full. "The end of January" finds
  nothing by its date.
- Both numbers were chosen on the questions they are measured with. New
  questions will show whether they hold.
