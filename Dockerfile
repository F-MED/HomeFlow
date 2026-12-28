FROM node:24-bookworm-slim AS web
WORKDIR /app
COPY package*.json ./
RUN npm ci --ignore-scripts
COPY client client
COPY tools tools
COPY tsconfig.json .
RUN npm run build

FROM mcr.microsoft.com/dotnet/sdk:11.0 AS build
WORKDIR /app
COPY Directory.Build.props .
COPY src src
COPY --from=web /app/src/Host/wwwroot src/Host/wwwroot
RUN dotnet restore src/Host --locked-mode && dotnet publish src/Host -c Release --no-restore -o /out

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /out .
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet","Host.dll"]
