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

Neither kind says whether an answer is good. That takes an evaluation over a
fixed set of questions, and there is none yet. Until there is, a pull request
that changes a prompt or how passages are found lists the questions it was tried
with and what came back.

## What a test must hold

The four rules of `blueprint-backend`'s
[*What an assertion must hold*](https://github.com/alexander-shamray/blueprint-backend/blob/main/docs/testing.md#what-an-assertion-must-hold)
apply here: bound both sides, wait on the test's own signal, assert the exact
count, and show that it fails. Three more hold here:

- For each new test, name the change to the code that would turn it red. A test
  that nothing can turn red is removed.
- Where the code has a limit, test the last value that passes and the first that
  does not.
- A stub server that a test starts listens on the loopback address only.

## What is not tested

Generated migrations on their own, configuration files that only a person reads,
and what a library promises in its own documentation.
