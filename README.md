# Guidance Assistant

A service that answers questions from public UK tax guidance on GOV.UK, cites
the passage each answer rests on, and says so when the guidance does not cover
the question. It is under construction: it answers questions today, and the
evaluation that says how well is not here yet.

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
another prefix or with none.

Then fill the database and start the service:

```bash
dotnet run --project src/GuidanceAssistant.Ingestion -- ingest
dotnet run --project src/GuidanceAssistant.Api
```

`ingest` embeds only the passages the database does not hold yet, so a second
run embeds nothing, and a run that was interrupted continues.

The service writes its logs to the dashboard and none to the console. Every
route but the health probes asks for a key in the `X-Api-Key` header. In
development that is `local-development`; anywhere else the service does not
start until `Auth:ApiKeys` names a caller.

```bash
KEY=local-development
curl -s http://localhost:8088/api/ask -H "X-Api-Key: $KEY" -H 'Content-Type: application/json' \
  -d '{"question": "What is the VAT registration threshold?"}'
```

An answer carries quotations from the passages it rests on. The service has
found each one in its passage, letter for letter, before it answers. If it
cannot, it asks the model once more and then answers 502. The model is asked
for five quotations at most, so a long answer can say more than they show. A
request that takes more than a minute is a 504. A model that is not available,
or a database that holds the passages of another corpus, is a 503, and
`/health/ready` gives the same for the corpus.

## Corpus

`data/corpus` holds the guidance as Markdown, with a manifest that gives each
document's source, date and hash. It is committed, so that every checkout
answers from the same text. To fetch it again from the pages listed in
`data/sources.json`:

```bash
dotnet run --project src/GuidanceAssistant.Ingestion -- fetch
```

Decisions are recorded in [`docs/adr`](docs/adr).

## Licence

The code has no licence: it may be read, and not reused.

The corpus contains public sector information licensed under the
[Open Government Licence v3.0](https://www.nationalarchives.gov.uk/doc/open-government-licence/version/3/).
It was converted from HTML, and its links and images were left out.
