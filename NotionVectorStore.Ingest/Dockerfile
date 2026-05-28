FROM mcr.microsoft.com/dotnet/runtime:10.0 AS base
WORKDIR /app

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY ["NotionVectorStore.Core/NotionVectorStore.Core.csproj", "NotionVectorStore.Core/"]
COPY ["NotionVectorStore.Ingest/NotionVectorStore.Ingest.csproj", "NotionVectorStore.Ingest/"]
RUN dotnet restore "NotionVectorStore.Ingest/NotionVectorStore.Ingest.csproj"
COPY . .
RUN dotnet publish "NotionVectorStore.Ingest/NotionVectorStore.Ingest.csproj" \
    -c Release -o /app/publish --no-restore

FROM base AS final
WORKDIR /app
COPY --from=build /app/publish .
ENTRYPOINT ["dotnet", "NotionVectorStore.Ingest.dll"]
