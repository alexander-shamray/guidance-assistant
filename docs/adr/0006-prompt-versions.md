# 6. A prompt is a file named after its version

Date: 2026-12-14. Status: accepted.

## Context

A change of wording in a prompt changes behaviour as much as a change of code.
It has to be reviewed, compared and traced from an answer back to the text that
produced it.

## Decision

Keep prompts in `prompts/<name>.v<n>.md`, with a section for each message. The
name is the version, a setting selects it, and every answer carries it.

A prompt that has been used is not edited: a change is a new file.

The program fills named placeholders in one pass over the file, so a
placeholder inside a question or a passage stays text. It refuses at start-up a
prompt that lacks a section or a placeholder, or that names one nothing fills.

Passages are wrapped in `<document>` tags. Inside a passage, its heading or the
question, anything that would open or close such a tag is broken by a space.

## Consequences

- Two versions can be run side by side over the evaluation set.
- The tags show the model where a document ends. They do not make it obey, so
  the answer is still checked afterwards.
