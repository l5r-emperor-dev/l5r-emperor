FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /source
# Issue #1394 (V3): the root build settings (nullable and analyzer gates) and the card content Core embeds (L5R.Core.csproj's EmbeddedResource items) are part of the build.
# NuGet.Config is left out: its local Godot feed exists only in a developer checkout. global.json is left out so the image's own SDK builds it.
COPY Directory.Build.props Directory.Build.targets ./
COPY content/deck-pool.json content/printed-text.json content/
COPY content/published/ content/published/
COPY src/L5R.Core/ src/L5R.Core/
COPY src/L5R.Server/ src/L5R.Server/
# Issue #1764: there is no .git here, so the commit is given: docker build --build-arg L5R_BUILD_COMMIT="$(git rev-parse HEAD)" ... Without it, /health says it is unknown.
ARG L5R_BUILD_COMMIT=
RUN dotnet publish src/L5R.Server/L5R.Server.csproj -c Release -o /published -p:L5RBuildCommit="$L5R_BUILD_COMMIT"

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
RUN mkdir /data && chown "$APP_UID" /data
COPY --from=build /published .
USER $APP_UID
ENV ASPNETCORE_URLS=http://+:8080
ENV L5R__StoragePath=/data
EXPOSE 8080
ENTRYPOINT ["dotnet", "L5R.Server.dll"]
