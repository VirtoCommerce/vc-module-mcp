namespace VirtoCommerce.MCP.Web.Models;

public static class McpSetupAgentClientStates
{
    // An application of the agent kind lists the endpoint as a resource.
    public const string Registered = "registered";

    // An application of the agent kind exists, for other endpoints only.
    public const string OtherEndpoint = "other-endpoint";

    public const string NotRegistered = "not-registered";
}
