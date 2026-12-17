---
name: mcp-code-mode
description: Rules for adding an MCP integration (Cloudflare Code Mode by default). Use when adding or changing an MCP integration.
---
# MCP integrations (Code Mode)

- Token efficiency is a requirement. A new MCP integration uses Cloudflare
  Code Mode by default: the agent writes code against a TypeScript API
  generated from the MCP tools and runs it in a sandbox, so tool
  definitions and intermediate results stay out of the context. The MCP
  server stays underneath; only the way the agent calls it changes.
  Package: `@cloudflare/codemode` (experimental, check Cloudflare's docs
  before use).
- Exception: for 1-3 simple tools plain MCP calls are fine. The pull
  request says why.
- The pull request states roughly how many tokens are saved (tool
  definition tokens before vs after, plus a typical call chain), and how it
  was estimated.
- Never give the sandboxed code credentials; the connector holds them.
