# 12. The service does not start when its longest prompt may not fit

Date: 2027-01-02. Status: accepted.

## Context

How long a prompt gets follows from the settings, the corpus and the question.
Nothing compared the longest one with what the chat model is served with. A
server that holds less refuses the prompt, or, as Ollama does, drops the
beginning and says nothing. The rules stand at the beginning.

The containers gave Ollama 8,192 tokens. [Record 11](0011-sentences-and-dates.md)
had just added up to eight passages to a prompt.

## Decision

`Models:Chat:ContextTokens` says what the model is served with, and the service
does not start when the longest exchange may need more. It has no default: a
number that is right for one model is wrong for another, and nobody would
notice.

The longest exchange is counted and not searched for:

| Part | Tokens |
|---|---|
| The thirteen longest passages and the longest neighbours of five, the rules, the schema and ten faults | 9,517 |
| The longest question, a token for each of its 2,000 bytes | 2,000 |
| The first reply, its copy in the repair round, and the second reply | 3,600 |
| Together | 15,117 |

Three characters of text count as a token. Counted by the tokenizers, the same
text has 4.4 characters to a token for Qwen3 and 4.6 for OpenAI's o200k: all but
the schema is 9,315 here, and 6,322 and 6,064 there. The service does not know
which tokenizer its model has, and a number too high stops a start where one too
low loses the rules.

The faults that go back to the model are ten at most. Without a limit, a reply
with a hundred bad citations would make the prompt longer than anything counted
here.

The containers now give Ollama 16,384 tokens, and `CHAT_CONTEXT_TOKENS` sets the
number for both sides.

## What was not chosen

- **A smaller reserve in the containers**: fewer passages or shorter replies.
  The evaluation measured neither, and the small model is the one that can spare
  the least.
- **12,288 tokens.** The estimate does not pass, and Qwen's own count, about
  12,100, would leave next to nothing.
- **A warning in place of a refusal.** The prompt that is too long comes weeks
  later, and the warning is not read then.
- **Asking the server.** The API shape of [record 5](0005-model-endpoints.md)
  has no such question.

## Consequences

- A deployment from before this record does not start until it names the number.
- Nothing proves that the number is what the server was started with. One that is
  too high brings back what was there before.
- By arithmetic, and not measured, the cache of `qwen3:4b-instruct` takes 2.3 GB
  in place of 1.1. On a small graphics card more of the model then runs on the
  processor.
- A longer corpus or a higher `Retrieval:TopK` can stop a start that worked. With
  50 the estimate is 38,088 tokens.
- A model with a denser tokenizer than three characters to a token is not
  covered.
