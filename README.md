# NotionVectorStore

Ingests Notion pages into a local [Qdrant](https://qdrant.tech) vector database and exposes semantic search via an [MCP](https://modelcontextprotocol.io)-compatible HTTP endpoint. Reduces AI token usage by retrieving only the relevant chunks of a page rather than fetching entire documents.

## Prerequisites

- Docker + Docker Compose
- [Ollama](https://ollama.com) running on the host machine with `nomic-embed-text` pulled:
  ```bash
  ollama pull nomic-embed-text
  ```
- A Notion integration token with access to the databases you want to index.

## Quick Start

**1. Configure environment**

```bash
cp .env.example .env
# Edit .env — set NOTION_TOKEN and at least one of NOTION_DATABASE_IDS or NOTION_PAGE_IDS
```

**Option A — index a Notion database:** set `NOTION_DATABASE_IDS` to a comma-separated list of database IDs (the 32-character hex string in the database URL).

**Option B — index a page tree:** set `NOTION_PAGE_IDS` to a comma-separated list of root page IDs. The ingest worker will recursively discover all descendant pages and index each one as a separate document. Useful for Notion wikis where content lives in a page hierarchy rather than a database.

**2. Start Qdrant and the MCP server**

```bash
docker compose up -d
```

**3. Run the ingest worker** (re-run whenever your Notion content changes)

```bash
docker compose run --rm --profile ingest notion-ingest
```

> **Note:** Each ingest run appends new vectors — it does not replace existing ones. To avoid duplicate results after re-indexing, delete the Qdrant volume first:
> ```bash
> docker compose down -v && docker compose up -d
> ```

**4. Configure Claude Code to use the MCP server**

Add to your Claude Code MCP settings (`.claude/settings.json` or global `settings.json`):

```json
{
  "mcpServers": {
    "notion": {
      "url": "http://localhost:5100/mcp"
    }
  }
}
```

Claude can now call `search_notion` to retrieve relevant Notion content without fetching entire pages.

## MCP Tool

### `search_notion`

| Parameter | Type | Default | Description |
|-----------|------|---------|-------------|
| `query` | string | required | Natural language search query |
| `top_k` | int | 5 | Number of results to return |

**Example response:**
```json
{
  "results": [
    {
      "pageTitle": "Engineering Runbook",
      "pageId": "abc123",
      "text": "...relevant chunk...",
      "score": 0.91
    }
  ]
}
```

## Environment Variables

### Ingest (`notion-ingest`)

| Variable | Default | Description |
|----------|---------|-------------|
| `NOTION_TOKEN` | required | Notion integration token |
| `NOTION_DATABASE_IDS` | — | Comma-separated database IDs (at least one of the two ID vars required) |
| `NOTION_PAGE_IDS` | — | Comma-separated root page IDs — indexes each page + all descendants |
| `CHUNK_SIZE` | `500` | Words per chunk |
| `CHUNK_OVERLAP` | `50` | Overlapping words between chunks |
| `OLLAMA_BASE_URL` | `http://host.docker.internal:11434` | Ollama endpoint |
| `QDRANT_URL` | `http://qdrant:6333` | Qdrant REST endpoint |

### MCP Server (`notion-mcp`)

| Variable | Default | Description |
|----------|---------|-------------|
| `OLLAMA_BASE_URL` | `http://host.docker.internal:11434` | Ollama endpoint |
| `QDRANT_URL` | `http://qdrant:6333` | Qdrant REST endpoint |

## Development

```bash
dotnet test          # run all unit tests
dotnet build         # build all projects
```

## Architecture

```
Notion API
    │ (REST)
    ▼
NotionVectorStore.Ingest  ──►  Ollama (nomic-embed-text)  ──►  Qdrant (notion_chunks)
                                                                        │
Claude / AI tool  ◄──  NotionVectorStore.McpServer  ◄─────────────────┘
                           POST /mcp (MCP protocol)
```
