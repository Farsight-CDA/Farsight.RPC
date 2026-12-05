FROM node:26-alpine AS ui
WORKDIR /app
COPY src/ui/package.json src/ui/package-lock.json ./
RUN npm ci
COPY src/ui/ ./
RUN npm run build

FROM mcr.microsoft.com/dotnet/sdk:11.0 AS build

RUN apt update && apt upgrade -y

WORKDIR /source
COPY . .
# Publish fingerprints and precompresses wwwroot for MapStaticAssets.
COPY --from=ui /app/dist src/api/wwwroot/
RUN dotnet publish "src/api/Farsight.Rpc.Api.csproj" -c Release -o /app/publish

FROM mcr.microsoft.com/dotnet/aspnet:11.0 AS runtime

RUN apt update && apt install -y libgssapi-krb5-2 curl && rm -rf /var/lib/apt/lists/*

WORKDIR /app
COPY --from=build /app/publish ./

ENTRYPOINT ["dotnet", "Farsight.Rpc.Api.dll"]
