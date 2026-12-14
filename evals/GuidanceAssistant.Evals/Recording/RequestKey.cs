using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.AI;

namespace GuidanceAssistant.Evals.Recording;

/// <summary>
/// Names a request by a hash of everything that can change the reply, so that a recording cannot answer for a
/// request that is no longer the same.
/// </summary>
public static class RequestKey
{
    /// <exception cref="NotSupportedException">The options hold something that no hash can be made of.</exception>
    public static string ForChat(string kind, string model, IEnumerable<ChatMessage> messages, ChatOptions? options)
    {
        if (options?.RawRepresentationFactory is not null)
        {
            throw new NotSupportedException(
                $"{nameof(ChatOptions.RawRepresentationFactory)} is code, so a recording cannot tell when it changes.");
        }

        return Hash(new JsonObject
        {
            ["kind"] = kind,
            ["model"] = model,
            ["messages"] = new JsonArray([.. messages.Select(Message)]),

            // Whole, so that a setting nobody uses yet is not forgotten here on the day somebody does.
            ["options"] = JsonSerializer.SerializeToNode(options, AIJsonUtilities.DefaultOptions),
            ["tools"] = new JsonArray([.. (options?.Tools ?? []).Select(Tool)]),
        });
    }

    /// <param name="model">Names whatever the vector depends on besides the text, so its size too.</param>
    public static string ForEmbedding(string model, string text) =>
        Hash(new JsonObject { ["kind"] = "embedding", ["model"] = model, ["text"] = text });

    private static JsonNode Message(ChatMessage message) => new JsonObject
    {
        ["role"] = message.Role.Value,
        ["contents"] = JsonSerializer.SerializeToNode(message.Contents, AIJsonUtilities.DefaultOptions),
    };

    // ChatOptions leaves its tools out of its JSON.
    private static JsonNode Tool(AITool tool) => new JsonObject
    {
        ["name"] = tool.Name,
        ["description"] = tool.Description,
        ["parameters"] = tool is AIFunctionDeclaration function
            ? JsonSerializer.SerializeToNode(function.JsonSchema, AIJsonUtilities.DefaultOptions)
            : null,
    };

    // A line end in a text is escaped in its JSON, and is the checkout's and not the author's.
    private static string Hash(JsonObject request)
    {
        string json = request.ToJsonString().Replace(@"\r\n", @"\n", StringComparison.Ordinal);
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(json)));
    }
}
