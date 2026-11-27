# The API gateway's image, with the forum client in its web root (spec/references/00-architecture.md §4,
# D-25). Build context: the project root.
#   1. client  builds src/Clients/ForumWeb into src/Gateways/ApiGateway/wwwroot
#   2. build   publishes the gateway, the page included
#   3. the runtime image, as for the services (service.Dockerfile)
FROM node:24-alpine AS client
WORKDIR /src/src/Clients/ForumWeb
COPY src/Clients/ForumWeb/package.json src/Clients/ForumWeb/package-lock.json ./
RUN npm ci
COPY src/Clients/ForumWeb ./
RUN npm run build

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY nuget.config Directory.Build.props Directory.Packages.props ./
COPY src/BuildingBlocks src/BuildingBlocks
COPY src/Gateways/ApiGateway src/Gateways/ApiGateway
COPY --from=client /src/src/Gateways/ApiGateway/wwwroot src/Gateways/ApiGateway/wwwroot
RUN dotnet publish src/Gateways/ApiGateway/ApiGateway.csproj -c Release -o /app

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app .
ENV ASPNETCORE_HTTP_PORTS=8080
USER $APP_UID
ENTRYPOINT ["dotnet", "ApiGateway.dll"]
