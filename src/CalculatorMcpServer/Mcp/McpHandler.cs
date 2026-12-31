using System.Diagnostics;
using System.Text.Json.Nodes;
using CalculatorMcpServer.Calculator;

namespace CalculatorMcpServer.Mcp;

/// <summary>
/// Dispatches MCP JSON-RPC 2.0 messages (initialize, ping, tools/list, tools/call)
/// and logs everything that happens.
/// </summary>
public sealed class McpHandler(ILogger<McpHandler> logger, IConfiguration config)
{
    private static readonly string[] SupportedVersions = ["2025-06-18", "2025-03-26", "2024-11-05"];

    /// <summary>Handle one JSON-RPC message. Returns null for notifications (no response body).</summary>
    public JsonNode? HandleMessage(JsonNode? message)
    {
        if (message is JsonArray batch)
        {
            logger.LogInformation("Batch of {Count} message(s)", batch.Count);
            var responses = new JsonArray();
            foreach (var item in batch)
                if (HandleSingle(item) is { } r) responses.Add(r);
            return responses.Count == 0 ? null : responses;
        }
        return HandleSingle(message);
    }

    private JsonObject? HandleSingle(JsonNode? message)
    {
        if (message is not JsonObject msg || msg["jsonrpc"]?.GetValue<string>() != "2.0")
        {
            logger.LogWarning("Invalid JSON-RPC request (missing jsonrpc \"2.0\" / not an object)");
            return JsonRpc.Error(null, JsonRpcErrors.InvalidRequest, "Invalid JSON-RPC 2.0 request.");
        }

        var method = msg["method"]?.GetValue<string>();
        var id = msg["id"];
        var isNotification = id is null;

        if (method is null)
        {
            // A response sent by the client (e.g. to a server request) - nothing to do.
            logger.LogDebug("Ignoring message without method");
            return isNotification ? null : JsonRpc.Error(id, JsonRpcErrors.InvalidRequest, "Missing 'method'.");
        }

        logger.LogInformation("--> {Kind} {Method} (id={Id})", isNotification ? "notification" : "request", method, id?.ToJsonString() ?? "-");
        var sw = Stopwatch.StartNew();

        try
        {
            JsonNode? result = method switch
            {
                "initialize" => Initialize(msg["params"] as JsonObject),
                "ping" => new JsonObject(),
                "tools/list" => ListTools(),
                "tools/call" => CallTool(msg["params"] as JsonObject),
                _ when method.StartsWith("notifications/") => null,
                _ => throw new MethodNotFoundException(method)
            };

            if (isNotification)
            {
                logger.LogInformation("    notification {Method} handled", method);
                return null;
            }

            logger.LogInformation("<-- {Method} ok in {Ms} ms", method, sw.ElapsedMilliseconds);
            return JsonRpc.Success(id, result ?? new JsonObject());
        }
        catch (MethodNotFoundException ex)
        {
            logger.LogWarning("<-- {Method} method not found", ex.Method);
            return isNotification ? null : JsonRpc.Error(id, JsonRpcErrors.MethodNotFound, $"Method not found: {ex.Method}");
        }
        catch (InvalidParamsException ex)
        {
            logger.LogWarning("<-- {Method} invalid params: {Message}", method, ex.Message);
            return isNotification ? null : JsonRpc.Error(id, JsonRpcErrors.InvalidParams, ex.Message);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "<-- {Method} internal error", method);
            return isNotification ? null : JsonRpc.Error(id, JsonRpcErrors.InternalError, "Internal error.");
        }
    }

    private JsonObject Initialize(JsonObject? p)
    {
        var requested = p?["protocolVersion"]?.GetValue<string>();
        var version = requested is not null && SupportedVersions.Contains(requested) ? requested : SupportedVersions[0];
        var clientName = p?["clientInfo"]?["name"]?.GetValue<string>() ?? "unknown";
        var clientVersion = p?["clientInfo"]?["version"]?.GetValue<string>() ?? "?";
        logger.LogInformation("    client connected: {Client} {Version}, requested protocol {Requested}, using {Using}",
            clientName, clientVersion, requested ?? "-", version);

        return new JsonObject
        {
            ["protocolVersion"] = version,
            ["capabilities"] = new JsonObject { ["tools"] = new JsonObject { ["listChanged"] = false } },
            ["serverInfo"] = new JsonObject
            {
                ["name"] = config["Mcp:ServerName"] ?? "calculator-mcp-server",
                ["version"] = config["Mcp:ServerVersion"] ?? "1.0.0"
            },
            ["instructions"] = "A calculator. Use the individual tools for basic math, or 'evaluate' for full expressions."
        };
    }

    private JsonObject ListTools()
    {
        var tools = new JsonArray();
        foreach (var t in CalculatorTools.All)
        {
            tools.Add(new JsonObject
            {
                ["name"] = t.Name,
                ["description"] = t.Description,
                ["inputSchema"] = t.InputSchema.DeepClone()
            });
        }
        logger.LogInformation("    returning {Count} tools", tools.Count);
        return new JsonObject { ["tools"] = tools };
    }

    private JsonObject CallTool(JsonObject? p)
    {
        var name = p?["name"]?.GetValue<string>() ?? throw new InvalidParamsException("Missing 'name'.");
        var tool = CalculatorTools.Find(name) ?? throw new InvalidParamsException($"Unknown tool: {name}");
        var args = p["arguments"] as JsonObject ?? new JsonObject();

        logger.LogInformation("    tool call: {Tool} args={Args}", name, args.ToJsonString());
        try
        {
            var text = tool.Execute(args);
            logger.LogInformation("    tool result: {Tool} = {Result}", name, text);
            return ToolResult(text, isError: false);
        }
        catch (Exception ex) when (ex is ArgumentException or DivideByZeroException or ArithmeticException
                                       or OverflowException or InvalidOperationException)
        {
            // Tool-level failures are reported inside the result so the model can see and react to them.
            logger.LogWarning("    tool error: {Tool}: {Message}", name, ex.Message);
            return ToolResult(ex.Message, isError: true);
        }
    }

    private static JsonObject ToolResult(string text, bool isError) => new()
    {
        ["content"] = new JsonArray(new JsonObject { ["type"] = "text", ["text"] = text }),
        ["isError"] = isError
    };

    private sealed class MethodNotFoundException(string method) : Exception(method) { public string Method { get; } = method; }
    private sealed class InvalidParamsException(string message) : Exception(message);
}
