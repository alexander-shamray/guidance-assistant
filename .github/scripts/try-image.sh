#!/usr/bin/env bash
# Starts both programs of an image: .github/scripts/try-image.sh IMAGE
set -euo pipefail
image=$1

# Nothing the service needs is there, so it is alive and not ready. A prompt, a corpus or a setting that is missing
# stops the start.
docker run -d --name api -p 127.0.0.1:8088:8080 \
  -e "ConnectionStrings__Guidance=Server=nowhere" \
  -e Models__Embedding__Endpoint=http://nowhere/v1 -e Models__Embedding__ApiKey=none \
  -e Models__Embedding__Model=none -e Models__Embedding__Dimensions=1024 \
  -e Models__Chat__Endpoint=http://nowhere/v1 -e Models__Chat__ApiKey=none -e Models__Chat__Model=none \
  -e Auth__ApiKeys__0__Name=ci -e Auth__ApiKeys__0__Key=not-a-secret-of-anything "$image"
curl --silent --show-error --fail --retry 15 --retry-all-errors --retry-delay 1 \
  http://127.0.0.1:8088/health/live || { docker logs api; exit 1; }
docker rm -f api

# Without a command it says how it is used, and ends with 2.
status=0
docker run --rm --entrypoint dotnet "$image" /app/ingestion/GuidanceAssistant.Ingestion.dll || status=$?
[ "$status" = 2 ]
