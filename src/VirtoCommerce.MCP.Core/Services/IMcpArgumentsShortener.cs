using System.Text.Json.Nodes;

namespace VirtoCommerce.MCP.Core.Services;

// The arguments of a pending change as the approval tools show them to an agent: the masked arguments, shortened when
// they are long, and a note that says what was shortened (null when nothing was). A solution replaces it in DI to show
// arguments its own way; the stored arguments are never changed.
public interface IMcpArgumentsShortener
{
    (JsonNode Arguments, string Note) Shorten(string maskedArguments);
}
