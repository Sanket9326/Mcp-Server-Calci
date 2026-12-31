using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;
using CalculatorMcpServer.Calculator;
using CalculatorMcpServer.Mcp;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddSingleton<McpHandler>();

var app = builder.Build();
var log = app.Logger;

// ---- HTTP request logging (every request: method, path, status, duration) ----
app.Use(async (ctx, next) =>
{
    var sw = Stopwatch.StartNew();
    log.LogInformation("HTTP {Method} {Path} from {Remote}", ctx.Request.Method, ctx.Request.Path, ctx.Connection.RemoteIpAddress);
    await next();
    log.LogInformation("HTTP {Method} {Path} -> {Status} in {Ms} ms", ctx.Request.Method, ctx.Request.Path, ctx.Response.StatusCode, sw.ElapsedMilliseconds);
});

// ---- Optional bearer-token auth (set Mcp:AuthToken to enable) ----
var token = app.Configuration["Mcp:AuthToken"];
if (!string.IsNullOrEmpty(token))
{
    log.LogInformation("Bearer token auth is ENABLED");
    app.Use(async (ctx, next) =>
    {
        if (ctx.Request.Path.StartsWithSegments("/mcp") &&
            ctx.Request.Headers.Authorization.ToString() != $"Bearer {token}")
        {
            log.LogWarning("Rejected request: missing/invalid bearer token");
            ctx.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return;
        }
        await next();
    });
}
else
{
    log.LogWarning("Bearer token auth is DISABLED - anyone with the URL can call this server");
}

app.MapGet("/", () => Results.Text("Calculator MCP server is running. POST JSON-RPC 2.0 to /mcp"));
app.MapGet("/health", () => Results.Ok(new { status = "ok", tools = CalculatorTools.All.Count }));

// Streamable HTTP transport: single endpoint, JSON responses only (no SSE).
app.MapPost("/mcp", async (HttpContext ctx, McpHandler mcp) =>
{
    JsonNode? message;
    try
    {
        message = await JsonNode.ParseAsync(ctx.Request.Body);
    }
    catch (JsonException ex)
    {
        log.LogWarning("Parse error: {Message}", ex.Message);
        return Results.Json(JsonRpc.Error(null, JsonRpcErrors.ParseError, "Parse error."));
    }

    var response = mcp.HandleMessage(message);
    // Notifications / responses only -> 202 Accepted with no body.
    return response is null ? Results.StatusCode(StatusCodes.Status202Accepted) : Results.Json(response);
});

// No server-initiated SSE stream, so GET/DELETE on /mcp are not supported.
app.MapMethods("/mcp", ["GET", "DELETE"], () => Results.StatusCode(StatusCodes.Status405MethodNotAllowed));

log.LogInformation("Calculator MCP server starting with {Count} tools: {Tools}",
    CalculatorTools.All.Count, string.Join(", ", CalculatorTools.All.Select(t => t.Name)));

app.Run();
