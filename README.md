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
curl -i http://localhost:8088/health/live
```

Decisions are recorded in [`docs/adr`](docs/adr).

## Licence

There is no licence. The code may be read, and not reused.
