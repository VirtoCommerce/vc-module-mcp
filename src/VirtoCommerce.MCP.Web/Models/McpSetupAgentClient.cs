using System.Collections.Generic;
using OpenIddict.Abstractions;
using VirtoCommerce.MCP.Core.Models;

namespace VirtoCommerce.MCP.Web.Models;

public class McpSetupAgentClient
{
    public string PresetId { get; set; }

    public string Title { get; set; }

    public IList<string> RedirectUris { get; set; } = [];

    // How to connect the agent: the kind's steps (McpAgentClientPreset.ConnectSteps)
    public IList<McpAgentConnectStep> ConnectSteps { get; set; } = [];

    public McpSetupEndpoint Endpoint { get; set; }

    // registered, other-endpoint or not-registered (McpSetupAgentClientStates)
    public string State { get; set; }

    // The applications that list the endpoint, with the client ids to hand out (registered), or the ones the endpoint can be
    // added to (other-endpoint)
    public IList<McpSetupAgentApplication> Applications { get; set; } = [];

    // The client id the agent enters: of the first application that lists the endpoint (registered), or of the one the
    // endpoint is added to (other-endpoint); null until the agent kind is registered
    public string ClientId { get; set; }

    // The application to send to POST api/platform/oauthapps: a new one (not-registered), or a stored one with the
    // endpoint added (other-endpoint). It never holds a client secret.
    public OpenIddictApplicationDescriptor Payload { get; set; }
}
