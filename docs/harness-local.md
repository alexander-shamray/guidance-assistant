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

Selected by what the diff touched:

- **`dotnet format --verify-no-changes`, `dotnet build` and `dotnet test`**
  whenever the change reaches `src/**`, `tools/**`, `tests/**`, `prompts/**`,
  `evals/**`, `data/**` or a file the build reads (`Directory.*.props`,
  `global.json`, `nuget.config`, `.editorconfig`). The integration tests start
  SQL Server in a container, so Docker has to be running. A change to
  `docs/adr/**` runs the unit tests, which hold the index to the files. A change
  to other documents alone runs none of them and says so. No grant names
  `dotnet`, and none is needed: a dispatched run is in auto mode, whose check let
  these commands through on 2 January 2027.
- **`dotnet run --project tools/GuidanceAssistant.Evals -- replay`** for the
  same paths. It calls no model. A request that has no recording fails it, and
  then `record` needs the two models the README names, so a run without them
  stops there and says so.
- **A change to `src/GuidanceAssistant.Api/Dockerfile`, `.dockerignore` or
  `deploy/**`** is covered by CI's `image` job, which builds the image and
  starts it; the pull request body says it was not run here, or how it was.
- **A change under `.github/main-red-guard/`** runs its suite,
  `py -3.14 -m unittest` there; CI's `workflow-lint` job runs it too.
- **A change under `.claude/`** runs the harness's own suite over
  `.claude/scripts`, by the command `ship.md`'s `allowed-tools` grants for it.

The checks `/ship` step 6's wait requires: `build`, `closure-gate`, `CodeQL`,
which GitHub posts and which fails on a new alert of an error or of high
severity, `codeql (actions)`, `codeql (csharp)`, `codeql (upload)`,
`comment-gate`, `commit-gate`, `duplication-gate`, `harness (macos-latest)`,
`harness (ubuntu-latest)`, `harness (windows-latest)`, `harness-drift`, `image`,
`secrets` and `workflow-lint`. The evaluation's replay is a step of `build`. The
ruleset on `main` is the owner's to apply; a check is added here first, so the
wait is not short of the ruleset, and no gate compares the two. There is no
change contract, so `locality-gate` posts a pass with nothing to judge and is
not in the list, and step 5 runs no locality read. Nor is `gate-suites`, which
`gates.yml` keeps out of any ruleset.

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
