# 10. Short sections beside a found one come along

Date: 2026-12-15. Status: accepted.

## Context

Three answers of the first evaluation were wrong because the search missed a
passage. One of them is typical of this guidance: the deadline for a paper
return and the one for an online return are two short sections, side by side. A
question about both is near to one, and the other was the 31st.

More of the nearest passages do not help: with fifteen in place of five the
same three are missing. Neither does a search by keywords whose ranking is
joined with the one by meaning. To add the seven best passages by keyword to
the five nearest does find one of the three, the tax year of a deadline. It
takes about twice the text, and is left for
[#15](https://github.com/alexander-shamray/guidance-assistant/issues/15).

## Decision

After the five nearest passages the model also gets the section before and the
section after each of them, where it is under the same heading and no longer
than 300 characters. The text that opens a page counts as beside the page's
first section. `Retrieval:NeighbourLength` sets the length, and 0 turns it off.

Two ways were recorded and judged in full:

| | None | Every section beside | Short, same heading |
|---|---|---|---|
| The passages hold every fact | 0.88 | 0.92 | 0.92 |
| Characters of guidance per question, about | 1,800 | 3,200 | 2,100 |
| Median reply | 12.0 s | 18.2 s | 12.2 s |

Every length from 250 to 500 characters finds the facts for the same questions,
so 300 is not fitted to one of them.

The relevance judge sees no passages. In the run with every section it marked
down a right date, because it remembered another. It is now told that facts are
checked elsewhere, so relevance scores from before this record do not compare
with those after it.

## Consequences

- The corpus is read from the files at the start, and the neighbours come from
  there and not from the database. The service already refuses to answer while
  the database holds another corpus.
- A neighbour has no distance to the question, because it was not searched for.
- Two misses stay. The sections that hold those facts are on other pages, or
  far from a found one. [Record 11](0011-sentences-and-dates.md) finds them.
