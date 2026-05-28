FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS base
WORKDIR /app
EXPOSE 5100

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY ["NotionVectorStore.Core/NotionVectorStore.Core.csproj", "NotionVectorStore.Core/"]
COPY ["NotionVectorStore.McpServer/NotionVectorStore.McpServer.csproj", "NotionVectorStore.McpServer/"]
RUN dotnet restore "NotionVectorStore.McpServer/NotionVectorStore.McpServer.csproj"
COPY . .
RUN dotnet publish "NotionVectorStore.McpServer/NotionVectorStore.McpServer.csproj" \
    -c Release -o /app/publish --no-restore

FROM base AS final
WORKDIR /app
COPY --from=build /app/publish .
ENTRYPOINT ["dotnet", "NotionVectorStore.McpServer.dll"]
