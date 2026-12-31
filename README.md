# Calculator MCP Server

A Model Context Protocol (MCP) server written in C# / .NET 10. It exposes a calculator as MCP tools over
**JSON-RPC 2.0** and the **Streamable HTTP** transport, using plain request/response JSON (no SSE).
It has no MCP SDK dependency, so the protocol handling is easy to read.

## Run

```bash
dotnet run --project src/CalculatorMcpServer
```

The server listens on `http://localhost:5288`, and the MCP endpoint is `POST /mcp`.
Every HTTP request, JSON-RPC message, tool call and result is logged to the console.

```
16:00:30.486 info: HTTP POST /mcp from ::1
16:00:30.486 info: --> request tools/call (id=3)
16:00:30.487 info:     tool call: add args={"a":2,"b":3.5}
16:00:30.488 info:     tool result: add = 5.5
16:00:30.488 info: <-- tools/call ok in 2 ms
```

## Tools (30)

| Group | Tools |
|---|---|
| Arithmetic | `add`, `subtract`, `multiply`, `divide`, `modulo`, `power` |
| Single number | `sqrt`, `abs`, `square`, `cube`, `negate`, `floor`, `ceil`, `factorial`, `ln`, `log10`, `sin`, `cos`, `tan` (trig in degrees) |
| Rounding and percent | `round`, `percentage`, `percent_change` |
| Integers | `gcd`, `lcm` |
| Lists | `sum`, `average`, `min`, `max`, `median` |
| Expression | `evaluate`, for example `(2 + 3) * 4 ^ 2 / sqrt(16)` |

Errors such as division by zero come back as a tool result with `isError: true`, so the model can see them.

## Expose with ngrok

```bash
ngrok http 5288
```

Your endpoint is `https://<id>.ngrok-free.app/mcp`.

**Protect it**: the URL is public. Set a bearer token in `appsettings.json` (`Mcp:AuthToken`) or with the
environment variable `Mcp__AuthToken`. Clients must then send `Authorization: Bearer <token>`.

## Connect

- **Claude Code:** `claude mcp add --transport http calculator https://<id>.ngrok-free.app/mcp`
  (add `--header "Authorization: Bearer <token>"` if you set a token)
- **Claude Desktop / claude.ai:** Settings > Connectors > Add custom connector, then paste the URL.
- **MCP Inspector:** `npx @modelcontextprotocol/inspector`, choose transport "Streamable HTTP" and paste the URL.

## Try it with curl

```bash
curl -X POST http://localhost:5288/mcp -H "Content-Type: application/json" \
  -d '{"jsonrpc":"2.0","id":1,"method":"tools/call","params":{"name":"evaluate","arguments":{"expression":"2^10"}}}'
```

## Layout

```
src/CalculatorMcpServer/
  Program.cs                  HTTP pipeline, /mcp endpoint, request logging, optional auth
  Mcp/JsonRpc.cs              JSON-RPC 2.0 envelopes and error codes
  Mcp/McpHandler.cs           initialize, ping, tools/list, tools/call and logging
  Calculator/CalculatorTools.cs   tool registry
  Calculator/ExpressionEvaluator.cs   expression parser
```
