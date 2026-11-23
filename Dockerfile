FROM node:24.18.0-bookworm-slim AS ui
WORKDIR /build/ui
COPY src/IdentityServer.Ui/package.json src/IdentityServer.Ui/package-lock.json ./
RUN npm ci
COPY src/IdentityServer.Ui/ ./
RUN npm run build

FROM mcr.microsoft.com/dotnet/sdk:11.0.100 AS build
WORKDIR /build
COPY global.json Directory.Build.props Directory.Packages.props ./
COPY src/IdentityServer.Domain/ src/IdentityServer.Domain/
COPY src/IdentityServer.Application/ src/IdentityServer.Application/
COPY src/IdentityServer.Infrastructure/ src/IdentityServer.Infrastructure/
COPY src/IdentityServer.Host/ src/IdentityServer.Host/
RUN dotnet restore src/IdentityServer.Host/IdentityServer.Host.csproj --locked-mode
RUN dotnet publish src/IdentityServer.Host/IdentityServer.Host.csproj --no-restore -c Release -o /publish
COPY --from=ui /build/ui/dist/browser/ /publish/wwwroot/

FROM mcr.microsoft.com/dotnet/aspnet:11.0.0
WORKDIR /app
COPY --from=build /publish/ ./
ENV ASPNETCORE_URLS=https://+:8443
EXPOSE 8443
USER $APP_UID
ENTRYPOINT ["dotnet", "IdentityServer.Host.dll"]
