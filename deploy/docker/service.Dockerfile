# One image per service, from the same two-stage build (spec/references/00-architecture.md §4).
# The gateway has its own, gateway.Dockerfile, which also builds the demo page. Build context: the project root.
#   SRC_DIR  the folder to copy besides the building blocks: src/Services/Reports
#   PROJECT  the project to publish, inside SRC_DIR: Reports.API
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
ARG SRC_DIR
ARG PROJECT
WORKDIR /src

COPY nuget.config Directory.Build.props Directory.Packages.props ./
COPY src/BuildingBlocks src/BuildingBlocks
COPY ${SRC_DIR} ${SRC_DIR}
RUN dotnet publish ${SRC_DIR}/${PROJECT}/${PROJECT}.csproj -c Release -o /app

FROM mcr.microsoft.com/dotnet/aspnet:10.0
ARG PROJECT
# Npgsql looks for the GSSAPI library when it opens a connection and logs an error when the image has none.
RUN apt-get update && apt-get install -y --no-install-recommends libgssapi-krb5-2 && rm -rf /var/lib/apt/lists/*
WORKDIR /app
COPY --from=build /app .
ENV ASPNETCORE_HTTP_PORTS=8080 \
    SERVICE_DLL=${PROJECT}.dll
USER $APP_UID
ENTRYPOINT ["sh", "-c", "exec dotnet $SERVICE_DLL"]
