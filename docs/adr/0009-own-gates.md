# 9. Which of blueprint-backend's own gates run here

Date: 2026-12-15. Status: accepted.

## Context

The harness brings gates that every repository on it runs. blueprint-backend has
more of its own, made for twenty services, a specification of many chapters and
a deployment. This repository is one small service, and each gate it takes has
to be kept working.

## Decision

| Gate | Here | Why |
|---|---|---|
| Format check | Taken, in `build` | |
| CodeQL | Taken, for C# and the workflows | The service reads text that strangers wrote. The Python here is the harness's and is analysed there |
| Daily NuGet audit | Taken | An advisory published between two pushes becomes an issue before it stops a pull request |
| Issue for a red `main` | Taken for `ci.yml`, with the harness's recorder | Two pull requests that are green apart can be red together, and nobody watches `main` |
| Index of decisions | A smaller form, a unit test | It checks that no two files share a number and that the index lists each one |
| Licences of packages | A smaller form, a test | Every package whose files are published, those that come with others included, has to be under MIT or Apache-2.0 or to be cleared by name in the test. blueprint-backend holds the packages it pins to a register |
| Change classes and touch sets | Left out | They keep parallel changes to a long specification apart, and there is none |
| Coverage of the domain | Left out | A mutation run (#4) says which faults the tests notice, and coverage only what they ran |

A vulnerable package still fails every build. blueprint-backend makes that a
warning outside the daily run and a change that moves a package, so that one
advisory does not stop all its open pull requests. Here there are few, and the
failure cannot be missed.

## Consequences

- CodeQL analyses without a build, so it sees less of what comes from packages,
  and nothing of Blueprint's. It asks their feed without a token, is refused,
  and goes on with the packages of nuget.org.
- Its restore can still run code from a pull request. So the analysis only
  reads, and a job with no checkout uploads its results.
- A red CI run on `main` files an issue the first time, without a second
  attempt, so a flaky test files one too. The flaky tests tracker (#12) is
  where it goes. Other workflows that fail on `main` file nothing.
- GitHub stops scheduled workflows in a public repository after 60 days without
  activity. The audit then stops too, until somebody starts it again. Every
  build still fails on an advisory.
