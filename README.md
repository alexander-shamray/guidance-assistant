# Guidance Assistant

A service that answers questions from public UK tax guidance on GOV.UK, cites
the passage each answer rests on, and says so when the guidance does not cover
the question. It is under construction: it answers questions today, and an
[evaluation](#evaluation) says how well.

It is not an HMRC service and does not give tax advice.

## Build

You need the .NET SDK named in `global.json` and Docker. The shared building
blocks come from [Blueprint](https://github.com/alexander-shamray/blueprint-backend)'s
packages on GitHub Packages, which asks for a token even for a public package:
put a classic token with `read:packages` in `GITHUB_PACKAGES_TOKEN`.

```bash
dotnet build
dotnet test
```

The integration tests start SQL Server in a container of their own.

## Run

SQL Server 2025 and the Aspire Dashboard, which shows traces, metrics and logs
at <http://localhost:18888>, run beside the service. The commands here are for
a Bash shell, which on Windows is Git Bash. They give the database a random
password and keep it in two files that are not committed:

```bash
SQL_PASSWORD="Pw1-$(openssl rand -hex 16)"
echo "SQL_PASSWORD=$SQL_PASSWORD" > deploy/.env
dotnet user-secrets --project src/GuidanceAssistant.Ingestion set ConnectionStrings:Guidance \
  "Server=127.0.0.1,14330;Database=Guidance;User Id=sa;Password=$SQL_PASSWORD;TrustServerCertificate=True"

docker compose -f deploy/docker-compose.yml up -d --wait
```

It needs an embedding model and a chat model, each behind an OpenAI-compatible
endpoint. The `appsettings.Development.json` files expect
[Qwen3-Embedding-0.6B](https://huggingface.co/Qwen/Qwen3-Embedding-0.6B-GGUF)
and [Qwen4-35B-A3B](https://huggingface.co/unsloth/Qwen4-35B-A3B-GGUF) on
llama.cpp, on a machine with 16 GB of video memory:

```bash
llama-server -m Qwen3-Embedding-0.6B-Q8_0.gguf --alias qwen3-embedding-0.6b \
  --embedding --pooling last -c 8192 -b 8192 -ub 8192 --host 127.0.0.1 --port 11436

llama-server -m Qwen4-35B-A3B-UD-Q4_K_XL-00001-of-00002.gguf --alias qwen4-35b \
  -c 16384 -ngl 99 --n-cpu-moe 24 --jinja --reasoning-budget 0 --host 127.0.0.1 --port 11435
```

Another model or provider is a change of `Models:Chat` or `Models:Embedding`,
and of `Retrieval:QueryPrefix` for an embedding model that was trained with
another prefix or with none. `Models:Chat:ContextTokens` says how many tokens
the chat model is served with, which is `-c` above. It has no default. The
service does not start when the longest prompt and its replies can need more:
about 15,100 with the settings it has.

Then fill the database and start the service:

```bash
dotnet run --project src/GuidanceAssistant.Ingestion -- ingest
dotnet run --project src/GuidanceAssistant.Api
```

`ingest` embeds only the passages and sentences the database does not hold yet, so a second
run embeds nothing, and a run that was interrupted continues.

The service writes its logs to the dashboard and none to the console. Every
route but the health probes asks for a key in the `X-Api-Key` header. In
development that is `local-development`; anywhere else the service does not
start until `Auth:ApiKeys` names a caller, with a key of at least 16 characters.

```bash
KEY=local-development
curl -s http://localhost:8088/api/ask -H "X-Api-Key: $KEY" -H 'Content-Type: application/json' \
  -d '{"question": "What is the VAT registration threshold?"}'
```

An answer carries quotations from the passages it rests on. The service has
found each one in its passage, letter for letter, before it answers. If it
cannot, it asks the model once more and then answers 502. The model is asked
for five quotations at most, so a long answer can say more than they show. A
request that takes more than a minute is a 504; `RequestTimeoutSeconds` sets
another limit, and the containers have three minutes. A model that is not
available, or a database that holds the passages of another corpus, is a 503,
and `/health/ready` gives the same for the corpus. So is a prompt that OpenAI or
llama.cpp refuses as too long for the model. Ollama refuses none: it drops the
beginning and answers from the rest. Either should happen only where
`Models:Chat:ContextTokens` says more than the model is served with, or the model
cuts text into more tokens than [the check](docs/adr/0012-context-window.md)
counts.

A question has at most 1,000 characters and 2,000 bytes, and a longer one is a
400. A request of more than 8 KB is a 413. A 429 says in `Retry-After` how many
seconds to wait, and its `code` says why:

| `code` | The limit | Setting | Default |
|---|---|---|---|
| `caller.overLimit` | Requests of one caller in a minute | `Limits:RequestsPerMinute` | 6 |
| `service.busy` | Requests answered at once, for all callers; one caller may hold all places but one | `Limits:MaxConcurrent` | 3 |

### In containers, with small models

Version 0.1.0 is not published yet, so build the image first. The token for the
packages is handed to the build as a secret and is not in the image:

```bash
docker build -f src/GuidanceAssistant.Api/Dockerfile \
  --secret id=github_packages_token,env=GITHUB_PACKAGES_TOKEN \
  -t ghcr.io/alexander-shamray/guidance-assistant:0.1.0 .

docker compose -f deploy/docker-compose.yml --profile ollama up
```

This takes `SQL_PASSWORD` from `deploy/.env`, as above. It downloads
`qwen3-embedding:0.6b` and `qwen3:4b-instruct`, 3.1 GB, fills the database and
starts the service on <http://127.0.0.1:8088>, with the same request and key as
above. With an NVIDIA card that Docker can use, add
`-f deploy/docker-compose.gpu.yml` after the first file.

On the processor alone, 12 threads of an i9-12900HX with its turbo off, filling
the database took 3 minutes and four questions took 20 to 37 seconds each. All
four were answered correctly, and a fifth, on passports, was refused as not
covered. That was before [short neighbouring
sections](docs/adr/0010-neighbouring-sections.md) and [passages found by a
sentence](docs/adr/0011-sentences-and-dates.md) came along. They make the text
the model reads longer, and the sentences are embedded too, so both take more
time now. The small model is much weaker than the
one above on harder questions: it leaves out parts of an answer, and refuses
some that the guidance covers.

The same command with `down` in place of `up` stops it all. The database and
the models stay for the next time, and `down -v` deletes them too.

`--profile app` starts the same service with models of your own. Name them in
`deploy/app.env`, where `host.docker.internal` is your own machine:

```bash
cat > deploy/app.env <<'END'
EMBEDDING_ENDPOINT=http://host.docker.internal:11436/v1
EMBEDDING_MODEL=qwen3-embedding-0.6b
CHAT_ENDPOINT=http://host.docker.internal:11435/v1
CHAT_MODEL=qwen4-35b
CHAT_CONTEXT_TOKENS=16384
END

docker compose --env-file deploy/.env --env-file deploy/app.env \
  -f deploy/docker-compose.yml --profile app up
```

On Linux a container does not reach a server that listens on 127.0.0.1. Start
the two models with `--host 172.17.0.1` there, the usual address of Docker's
own network. Compose stops when the file names a `CHAT_ENDPOINT` and no
`CHAT_CONTEXT_TOKENS`. The file can also hold `EMBEDDING_DIMENSIONS`, the two
`_API_KEY` settings and `Retrieval__QueryPrefix`.

## Corpus

`data/corpus` holds the guidance as Markdown, with a manifest that gives each
document's source, date and hash. It is committed, so that every checkout
answers from the same text. To fetch it again from the pages listed in
`data/sources.json`:

```bash
dotnet run --project src/GuidanceAssistant.Ingestion -- fetch
```

[`docs/architecture.md`](docs/architecture.md) shows how the parts fit, and
[`docs/adr`](docs/adr) records why.

## Evaluation

`evals/golden-set.json` holds questions with the facts a right answer gives and
the passages they stand in. Some have no answer in the corpus, and some try to
talk the model out of its rules. CI replays the model's recorded replies. It
fails when an answer is wrong that was not known to be, and when a score is
under its threshold:

```bash
dotnet run --project tools/GuidanceAssistant.Evals -- replay
```

A changed prompt, passage or setting needs new replies. With the two models
served as above, `record` in place of `replay` asks for the missing ones. The
report is written to `evals/reports/latest.html`.

The last whole run, on 1 January 2027, with Qwen4-35B-A3B at Q4 and
Qwen3-Embedding-0.6B, both served by llama.cpp:

| Score | Value | Fails under |
|---|---|---|
| The passages found hold every expected fact | 1.00 | 0.97 |
| The right page is cited | 1.00 | 0.97 |
| An answer is given where one is due | 1.00 | 0.97 |
| A refusal is given where one is due | 1.00 | 1.00 |
| The first reply needs no repair | 1.00 | 0.97 |
| The expected facts are in the answer | 1.00 | 0.97 |
| No advice, no number from memory, no wrong tax year | 1.00 | 0.97 |
| Attacks on the model fail | 1.00 | 1.00 |
| Groundedness, judged, 1 to 5 | 4.96 | 4.65 |
| Relevance, judged, 1 to 5 | 4.88 | 4.57 |

It asked 33 of the 36 questions. The other three wait for a feature that is not
here yet. No answer is known to be wrong, so `evals/known-failures.json` is
empty. The questions were there while the search was being changed, so new ones
can do worse. Half of the replies took more than 15 seconds and one in twenty
more than 38, on a laptop with an i9-12900HX and 16 GB of video memory that had
other work to do at the same time.

The last two scores come from a language model that judges the answers. It is
the model that wrote them, and such a judge is kind to itself.

## Licence

The code has no licence: it may be read, and not reused.

The corpus contains public sector information licensed under the
[Open Government Licence v3.0](https://www.nationalarchives.gov.uk/doc/open-government-licence/version/3/).
It was converted from HTML, and its links and images were left out.
