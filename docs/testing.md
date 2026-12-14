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

| Kind | Where | Holds |
|---|---|---|
| Unit | `tests/GuidanceAssistant.UnitTests` | Rules that need no process but this one. A model is replaced by a double that returns what the test says |
| Integration | `tests/GuidanceAssistant.IntegrationTests` | The HTTP host, and whatever reaches a database or another server |

A database is never replaced by one kept in memory. A test that needs SQL Server
gets a real one in a container. A model is always replaced, because a test that
calls one gives a different result from run to run.

Whether an answer is good is not a question for either kind. It belongs to an
evaluation over a fixed set of questions, which does not exist yet.

## What a test must hold

`blueprint-backend`'s
[*What an assertion must hold*](https://github.com/alexander-shamray/blueprint-backend/blob/main/docs/testing.md)
applies here. In short:

- For each new test, name the change to the code that would turn it red. A test
  that nothing can turn red is removed.
- Check both sides of a limit: the last value that passes and the first that
  does not.
- Wait for the event the test is about, never for a length of time.
- A test listens on the loopback address only.

## What is not tested

Generated migrations on their own, configuration files that only a person reads,
and what a library promises in its own documentation.
