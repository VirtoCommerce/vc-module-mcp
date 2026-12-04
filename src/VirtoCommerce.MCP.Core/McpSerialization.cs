using System;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using ModelContextProtocol;

namespace VirtoCommerce.MCP.Core;

// The JSON of every tool, prompt and resource the MCP module serves, whichever module registers it: the MCP SDK's
// defaults with snake_case names, the convention of MCP tool results. One set for all modules, so an agent sees the same
// conventions in every tool, and a module does not pass its own. Read-only: a module cannot change it for the others.
// An agent reads the JSON as text, so characters are written as they are ('>', '&', "Müller"), not as \u escapes, which
// read badly and cost tokens; the JSON is not put into an HTML page as it is.
public static class McpSerialization
{
    // The words of System.Text.Json's refusal of a member the type does not have: "The JSON property 'colour' could not be
    // mapped to any .NET member contained in type ...". It names the member in English only, so this is the one place that
    // reads them.
    private const string UnmappedMemberText = "could not be mapped";

    private const char Quote = '\'';

    public static JsonSerializerOptions Options { get; } = CreateOptions();

    // How a tool reads an object an agent sends, such as a section or a row: with the names of Options, and a field the
    // object does not have is refused, not ignored, so a misspelled field never changes nothing silently. Read-only, as
    // Options; TryGetUnmappedMember tells the refused field from the exception.
    public static JsonSerializerOptions StrictOptions { get; } = CreateStrictOptions();

    // Whether the exception refuses a member the type does not have (StrictOptions), and the member's name as the JSON
    // writes it: "colour". The name is null when the message names none.
    public static bool TryGetUnmappedMember(JsonException exception, out string name)
    {
        name = null;
        var message = exception?.Message;
        var textIndex = message?.IndexOf(UnmappedMemberText, StringComparison.Ordinal) ?? -1;

        if (textIndex < 0)
        {
            return false;
        }

        // The name is quoted before the text, and may hold a quote itself: from the first quote to the last one before it.
        var start = message.IndexOf(Quote);
        var end = message.LastIndexOf(Quote, textIndex);

        if (start >= 0 && end > start)
        {
            name = message[(start + 1)..end];
        }

        return true;
    }

    private static JsonSerializerOptions CreateOptions()
    {
        var options = new JsonSerializerOptions(McpJsonUtilities.DefaultOptions)
        {
            PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        };
        options.MakeReadOnly();

        return options;
    }

    private static JsonSerializerOptions CreateStrictOptions()
    {
        var options = new JsonSerializerOptions(Options)
        {
            UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        };
        options.MakeReadOnly();

        return options;
    }
}
