using System.Collections.Generic;

namespace VirtoCommerce.MCP.Testing;

// A section of a README.md (McpReadme.GetSection): the text under its heading and the permissions its ```json block lists.
public sealed class McpReadmeSection
{
    public string Heading { get; init; }

    // The lines between the heading and the json block, trimmed and joined by spaces
    public string Text { get; init; }

    public IReadOnlyList<string> Permissions { get; init; } = [];
}
