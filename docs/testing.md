# Testing

## The order of a change

A change of behaviour starts with a test that fails.

1. **Red.** Write the test, run it, and read why it fails. It must fail because
   the behaviour is missing. A test that fails on a typing error has shown
   nothing yet, and one that passes at once tests something that was there.
2. **Green.** Write the least code that passes it, and run the whole suite.
3. **Refactor**, with the suite green.

A bug fix starts with the test that reproduces the bug. A change with no
behaviour in it, such as a rename or a document, needs no new test.

The pull request names the test that failed first and quotes the line it failed
on, or says that nothing in it changes behaviour.

## What each kind of test is for

A **unit test** holds a rule that needs no process but its own. An **integration
test** holds the HTTP host, and whatever reaches a database or another server.

SQL, EF Core and the store that keeps the vectors are tested against a real SQL
Server in a container and nothing else. A unit test of the code above that store
may keep its passages in memory, since what it tests is not the store. A model
is always replaced, because a test that calls one gives a different result from
run to run.

Neither kind says whether an answer is good. That is for the **evaluation**,
which puts the fixed set of questions in `evals/golden-set.json` to the service
and fails when one answer is wrong that `evals/known-failures.json` does not
name, or when a score is under `evals/thresholds.json`. CI replays the model's
recorded replies, so a change to a prompt, a passage or a setting has to bring
new ones ([record 8](adr/0008-evaluation-in-ci.md)):

```bash
dotnet run --project tools/GuidanceAssistant.Evals -- record
```

A change to a prompt or to how passages are found starts here and not with a
unit test, which cannot judge an answer: the red step is a question of the set
that comes out wrong, a new one or one on the list of known failures.

A case is checked by a person before it counts. A known failure is added, and a
threshold lowered, only in a pull request that says why.

## What a test must hold

The four rules of `blueprint-backend`'s
[*What an assertion must hold*](https://github.com/alexander-shamray/blueprint-backend/blob/main/docs/testing.md#what-an-assertion-must-hold)
apply here: bound both sides, wait on the test's own signal, assert the exact
count, and show that it fails. Three more hold here:

- For each new test, name the change to the code that would turn it red. A
  review asks this of every one, and a test that nothing can turn red is a
  finding.
- Where the code has a limit, test the last value that passes and the first that
  does not.
- A stub server that a test starts listens on the loopback address only.

## What is not tested

Generated migrations on their own, configuration files that only a person reads,
and what a library promises in its own documentation.

## Mutation

A mutation run changes one expression of `GuidanceAssistant.Core` at a time and
runs the unit tests against each change. A change that no test notices is a
mutant that survives. The run is reported and not gated: a person starts it, and
CI does not.

```bash
dotnet tool restore
cd tests/GuidanceAssistant.UnitTests
dotnet restore
dotnet tool run dotnet-stryker --target-framework net10.0 --output ../../artifacts/mutation
```

It takes two to three minutes and writes `mutation-report.html` and
`mutation-report.json` to `artifacts/mutation/reports`. `stryker-config.json`
beside the test project holds its settings. It names the runner for Microsoft's
testing platform, which these tests run on, and leaves the messages of exceptions
alone.

| Run | Mutants tested | Detected | Score |
|---|---|---|---|
| The first, on 2 January 2027, at `f7b9042` | 423 | 331 | 78.25% |
| The same code, with the tests written for its survivors | 423 | 385 | 91.02% |

A survivor that matters becomes a test, or an issue labelled `test-gap` where the
test cannot be written at once. Three kinds are not gaps:

- **It changes nothing a caller can see**, such as a length compared with `<` in
  place of `<=` where both branches return the same text.
- **It is in code that only the integration tests reach**, and is listed as
  `NoCoverage`. Make the change by hand and run those tests. Stryker is not
  pointed at them, because it starts a new SQL Server for each test.
- **It is in the initialiser of a static member**, such as `AnswerJson.Options`.
  The runner reuses a test process, and where the member is already made there,
  the change is not seen. Make it by hand and run the unit tests.

A static member that is first made while its mutant is active takes the change, and
can keep it for the mutants after it in that process. One of them is then counted
as detected when it was not. One of the 385 is such a mutant, in
`RetrievalOptions.QueryPrefix`, which the evaluation's replay holds. So a score is
good to a mutant or two, and the list of survivors says more than the score.

## Running a gate on its own

The gates under `.github/` run in CI on every pull request: most in
`.github/workflows/gates.yml`, and the rest in `ci.yml`, the output gate after
its build. Each one's `README.md` owns its claim. These run one on a branch
before it is pushed, from the repository's root.

```bash
# The comments the branch adds keep the style guide's rule.
py -3.14 .github/comment-gate/comment_gate.py --base origin/main --head HEAD
# Every commit keeps /commit's form; with --pr <n> in place of --unpublished,
# each must also carry the trailer `PR: #<n>`.
py -3.14 .github/commit-gate/commit_gate.py --unpublished origin/main HEAD
# Every project built into artifacts/ and none left a bin/ or obj/: run it after a build.
py -3.14 .github/output-gate/output_gate.py
```

The duplication gate needs jscpd, which `.github/duplication-gate/README.md`
installs into a directory of its own before `measure` and `check`.
