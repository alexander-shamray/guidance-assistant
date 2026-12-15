# syntax=docker/dockerfile:1
# Built from the root of the repository. The token for Blueprint's packages is a build secret: it is in the
# environment of one command, and in no layer.
#   docker build -f src/GuidanceAssistant.Api/Dockerfile --secret id=github_packages_token,env=GITHUB_PACKAGES_TOKEN .
FROM mcr.microsoft.com/dotnet/sdk:10.0.302 AS build
WORKDIR /source
COPY . .
RUN --mount=type=secret,id=github_packages_token,env=GITHUB_PACKAGES_TOKEN,required=true \
    dotnet restore src/GuidanceAssistant.Api && dotnet restore src/GuidanceAssistant.Ingestion
RUN dotnet publish src/GuidanceAssistant.Api --no-restore -o /app/api -p:UseAppHost=false \
 && dotnet publish src/GuidanceAssistant.Ingestion --no-restore -o /app/ingestion -p:UseAppHost=false \
 && rm /app/api/appsettings.Development.json /app/ingestion/appsettings.Development.json \
 && rm -r /app/api/runtimes/win* /app/ingestion/runtimes/win*

# No shell and no package manager. The "extra" variant has ICU, which the SQL Server client needs.
FROM mcr.microsoft.com/dotnet/aspnet:10.0.16-noble-chiseled-extra
LABEL org.opencontainers.image.source=https://github.com/alexander-shamray/guidance-assistant
LABEL org.opencontainers.image.description="Answers questions from UK tax guidance and cites the passage"
COPY --from=build /app /app
# Both programs find the corpus from here: the service beside itself, and ingestion under the current directory.
WORKDIR /app/api
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "GuidanceAssistant.Api.dll"]
