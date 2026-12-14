# Guidance Assistant

A service that answers questions from public UK tax guidance on GOV.UK, cites
the passage each answer rests on, and says so when the guidance does not cover
the question. It is under construction: the host, its API-key check and its
build exist today, and nothing answers a question yet.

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

SQL Server 2025 and the Aspire Dashboard, which shows traces, metrics and logs
at <http://localhost:18888>, run beside the service:

```bash
docker compose -f deploy/docker-compose.yml up -d --wait
dotnet run --project src/GuidanceAssistant.Api
```

The service writes its logs to the dashboard and none to the console. Every
route but the health probes asks for a key in the `X-Api-Key` header. In
development that is `local-development`; anywhere else the service does not
start until `Auth:ApiKeys` names a caller.

```bash
KEY=local-development
curl -i http://localhost:8088/health/live
curl -i -H "X-Api-Key: $KEY" http://localhost:8088/
```

The second answers 404 today, and its trace is on the dashboard.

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
