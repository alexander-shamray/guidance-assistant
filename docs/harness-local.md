# Harness-local: guidance-assistant

What the payload's commands name by role, filled in for this repository.
The four headings are fixed by the payload's `docs/harness-boundaries.md`,
*Managed files*; this file is the repository's own and no sync writes it.

## Documents

| Role | Path |
|---|---|
| Change contract | none |
| Style guide | none |
| Testing document | `docs/testing.md` |
| Product specification | none |
| Roadmap | none |
| Closed records | none |
| Measurements | none |

The decisions behind the code are in `docs/adr/`.

## Ship checks

None. CI runs every check the repository has: `build`, which checks the
format, builds and tests, and `secrets`, which scans the history.

The required checks, which `/ship` step 6's wait holds the list to:
`harness-drift`. It is the only one until the pull request that adds the
harness suite's job names the whole list here. There is no change contract, so
no `locality-gate`, and step 5 runs no locality read.

## Residuals

Beyond `docs/harness-boundaries.md`'s own, one:

- **The secret scanner's image moves by hand.** `.github/workflows/ci.yml`
  names it by digest, and Dependabot does not read an image named in a `run`
  step.

## Review examples

- An answer, a citation or a refusal that reaches a caller without the code
  that checks it having run.
- A question or a retrieved passage treated as an instruction.
- A test that nothing can turn red, such as one that asserts what its own
  double returned.
- A default that is right for one model or one machine and wrong for another,
  with nothing that says so.
- A document that describes what is planned as though it exists.
