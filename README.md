# Model Context Protocol (MCP) Module

## Overview

The MCP module connects AI agents such as Claude, ChatGPT or your own agent to the Virto Commerce platform through the [Model Context Protocol](https://modelcontextprotocol.io). It is the platform-level MCP infrastructure: it hosts the MCP endpoints, signs users in with the platform's own OAuth, checks permissions, runs every tool call through a common pipeline, holds risky changes for a second person's approval, and audits every call. Feature modules add tools, prompts and resources declaratively and keep to their business logic.

An agent works as the signed-in user: it sees only the tools that user may use, limited to the user's stores, and a change it asks for can wait in the back office until an approver applies it. Built on the official C# SDK, [ModelContextProtocol.AspNetCore](https://www.nuget.org/packages/ModelContextProtocol.AspNetCore).

**Who reads what.** Business users: [Connect an AI agent](#connect-an-ai-agent). Administrators: [Set up the platform for agents](#set-up-the-platform-for-agents). Approvers and administrators: [Work with agents in the back office](#work-with-agents-in-the-back-office). System integrators and developers: [Configuration](#configuration) and the sections after it.

## Key Features

* **Scopes**: one MCP endpoint per kind of agent (`admin`, `vendor`, a buyer scope, your own), at `/{scope}/mcp` or at `/mcp` of a host of its own
* **Platform sign-in**: OAuth 2.1 with PKCE and a token issued for one endpoint (RFC 8707), which the MCP endpoints check; agents that identify themselves with a client ID metadata document, such as Claude, connect with the endpoint URL alone (MCP 3.1002.0 or later), to the back office and to the scopes whose module allows it; anonymous scopes with sign-in on demand per tool; revoked sessions stop working on the next request. The platform accepts a self-registered agent's token only on its MCP endpoint; the token of an agent an administrator registered also works on the rest of the platform: see [What the token protects today](#what-the-token-protects-today)
* **Permissions**: `[Authorize]` for platform permissions, `[McpPermission]` for permissions limited to stores or sellers; tools the user may not use are not listed
* **Confirmation in the chat**: `[McpRequiresConfirmation]` asks the user to confirm a risky call in the agent's chat before it runs (MCP elicitation), with clients that support it
* **Approval with a diff**: `[McpRequiresApproval]` holds a call as a pending change with a dry-run preview until a second person approves it, always or only when a condition on the arguments says so; the requester's access is checked again when it is approved
* **Audit**: every call with user, client, arguments, outcome, duration and trace id; `[McpSensitive]` masks personal data
* **Bulk jobs**: a bulk tool hands its work to a platform background job; the agent follows and cancels it
* **Kill switch**: switch a tool, or a whole scope, off without a release
* **Agent setup**: the roles the installed modules declare for work through agents, created with one action; the agents' OAuth applications, registered per endpoint; and a readiness check that says what is still missing before people can connect
* **Back office**: Admin Shell screens for setting the platform up for agents, the approval queue, the audit log, the tool switches and the connected agents, for desktop and phone
* **Observability**: OpenTelemetry traces, metrics and logs of tool calls, reviews and jobs
* **Guard rails for agents**: a row limit for list tools, errors the model can correct, a common result shape for previews
* **Multi-database support**: SQL Server, MySQL and PostgreSQL

Not in the module, by design: rate limits and CORS, which belong to the infrastructure in front of the platform (see [Rate limiting and CORS](#rate-limiting-and-cors)).

## Connect an AI agent

> [!NOTE]
> The steps below are an example, with the back-office endpoint `/admin/mcp`. The MCP module is the infrastructure: on its own it serves only its approval and job tools. The tools an agent works with, and every scope besides `admin`, are registered by other modules. See [UCP](https://github.com/VirtoCommerce/vc-module-ucp) for a buyer scope, `/ucp/mcp`, with its shopping tools, and the [Samples](#samples) for back-office tools (marketing, content); to write your own, see the [Developer guide](#developer-guide).

You need the **endpoint URL** from your administrator. Claude Code, Claude Desktop and claude.ai identify themselves to the platform, so from MCP 3.1002.0 on the URL is all they need. Another agent, or any agent with an earlier MCP module, may also need a **client id**, which your administrator registers for it.

```text
https://virtostart-demo-admin.govirto.com/admin/mcp
```

The endpoint is your platform's public HTTPS address followed by `/admin/mcp`; replace the demo address above with yours. If you are the administrator and nobody has set the platform up yet, do [Set up the platform for agents](#set-up-the-platform-for-agents) first, once; **Agent setup** then gives the steps below for each agent, with the endpoint and the client id filled in.

Then pick your agent:

**Claude Code**

```bash
claude mcp add --transport http virto https://virtostart-demo-admin.govirto.com/admin/mcp
```

In Claude Code, run `/mcp`, select `virto`, choose **Authenticate**, sign in and allow access. Add `--scope project` to share the server with your team through the folder's `.mcp.json`; the token stays in your profile.

If your administrator gave you a client id, add `--client-id <client id> --callback-port 65111`.

**Claude Desktop and claude.ai**

1. **Settings → Connectors → Add custom connector.**
1. Name: `Virto Commerce`. URL: the endpoint. Leave **Advanced settings** empty, unless your administrator gave you a client id.
1. **Connect**, sign in and allow access.

**ChatGPT**

In developer mode (ChatGPT Business, Enterprise or Edu), **Settings → Apps → Create** an app with the endpoint URL and authentication **OAuth**, with the client id your administrator gave you, then sign in and allow access. See OpenAI's [developer mode guide](https://help.openai.com/en/articles/12584461-developer-mode-apps-and-full-mcp-connectors-in-chatgpt-beta).

**VS Code**

Add the server to `.vscode/mcp.json`, then choose **Start** above it. VS Code opens the sign-in; if it asks for a client id, enter the one your administrator gave you:

```json
{
  "servers": {
    "virto": { "type": "http", "url": "https://virtostart-demo-admin.govirto.com/admin/mcp" }
  }
}
```

**Other agents.** Any MCP client with the streamable HTTP transport and OAuth works the same way: give it the endpoint, and a client id if it does not identify itself with a client ID metadata document or the MCP module is older than 3.1002.0.

**The consent page.** The first time, the platform asks you to allow the agent, once per agent and endpoint. An agent that registered itself is marked as such, with the site it comes from when it identifies itself with a client ID metadata document, for example *claude.ai*: allow it only if you are connecting that agent right now.

**Try it.** The agent works as you: it sees only the tools you may use, in your stores. Ask for example:

* *What can you do in Virto Commerce?*
* *Which promotions end this week, and how do they perform?*
* *Pause the "Summer sale" promotion.* When a tool needs approval, the change waits in **Agent approvals** until an approver applies it, and the agent gives you its change id.

Menu names in the agents change from release to release; if a step does not match, check the agent's own documentation. If the sign-in fails, see [Troubleshooting](#troubleshooting).

## Set up the platform for agents

An administrator does this once per platform, mostly on one screen of the Admin Shell: **Agent setup**, in its **Configuration** menu (`mcp:manage`). Its **Readiness** section at the top says what is still missing, why it matters and how to fix it, and shows *Ready for agents* when nothing critical is left.

1. **Install** `VirtoCommerce.MCP` (platform 3.1112.0 or later) and the modules that bring the toolsets and the scopes, such as Store, Catalog, Site Builder, UCP or your own (see the [Samples](#samples)). Tools that change many objects at once also need `VirtoCommerce.BackgroundJobs`.
1. **Set the endpoints up** in `appsettings.json`, then restart the platform:

    ```json
    "Authorization": {
      "Resources": [ "https://virtostart-demo-admin.govirto.com/admin/mcp" ]
    },
    "MCP": {
      "PublicOrigin": "https://virtostart-demo-admin.govirto.com"
    }
    ```

    The platform issues tokens only for the endpoints `Authorization:Resources` lists. Readiness shows each endpoint as *In Authorization:Resources* or *Missing from Authorization:Resources*, and for a missing one gives the whole line to set. Outside Development, an endpoint without a public origin refuses every token; see [appsettings.json](#appsettingsjson).
1. **In Agent setup, create the roles and register the agents:**
    * **Roles** lists the roles the installed modules declare, such as **Store administrator (AI agents)** and **Catalog manager (AI agents)**, each with its permissions, why the role needs each one, and the tools it opens. **Create the missing roles** creates those the platform has no role for, under their declared names, which end in *(AI agents)* so that they take no name of the platform's other roles, such as the B2B storefront's Store administrator. A role made for one of them, one that holds its module's own permissions or has its declared name, that lacks some of its permissions, for example after a module that adds to it was installed later or after a permission was taken away in Security, gets **Add the missing permissions** in its blade, which removes nothing. A created role holds its permissions for the whole platform: rename it, or limit it to some stores or catalogs, in **Security → Roles**.
    * **OAuth applications** has a row per endpoint and kind of agent: Claude Code, Claude Desktop and claude.ai, ChatGPT and VS Code. **Register** creates the agent's application for the endpoint, and **Add the endpoint** adds the endpoint to the application the agent already has for another one. **How to connect** on each row says what the user does in that agent, with the endpoint and the client id filled in. Agents that identify themselves with a client ID metadata document, such as Claude Code, Claude Desktop and claude.ai, need no application on a scope that lets agents register themselves; see [Agents that register themselves](#agents-that-register-themselves).
1. **Give the roles to people** in **Security → Users**. Agents have no permissions of their own: an agent sees the tools its user's permissions open, the same permissions that protect the back office and the REST API. Give the toolset's role to the people who do the work, and **Agent approver** (`mcp:approve`) together with the toolset's role to the people who approve the agents' changes, because an approved change runs as its approver. `mcp:audit:read` opens **Agent audit log**, and `mcp:manage` the screens that run the agents.
1. **Hand out** the endpoint address and the client id of each agent you registered, once Readiness says *Ready for agents*.

Agent setup shows the platform's roles, their holders and its OAuth applications only to a user who may read them in **Security**, and it saves through the platform's own endpoints, so each action needs the platform's permission for it:

| Action | Permission |
| --- | --- |
| See the platform's roles and their holders; the role and approver checks | `platform:security:read` |
| **Create the missing roles**, **Add the missing permissions**, **Delete the role** | `platform:security:roles:create`, `:update`, `:delete` |
| See the OAuth applications; the application check | `platform:security:oauth_applications:read` |
| **Register**, **Add the endpoint**, **Delete** an application | `platform:security:oauth_applications:create` and `:update`, `:update`, `:delete` |

Deleting cuts people and agents off. An agent signed in with a deleted application is refused at its next request, on every endpoint the application served. The holders of a deleted role lose its permissions; an agent that is already signed in keeps them until its token renews, within the access token's lifetime (`Authorization:AccessTokenLifeTime`, 30 minutes by default), and **Disconnect** in **Connected agents** stops it at once.

**What Readiness reports**, most severe first:

| Finding | Severity | Fix |
| --- | --- | --- |
| No endpoint to hand out: every MCP scope is disabled, or their OAuth resources could not be read | critical | Enable a scope (`MCP:Scopes:{scope}:Enabled`), then a restart; the platform log names a resource provider that failed |
| An endpoint is missing from `Authorization:Resources` | critical | The line to set, then a restart |
| An endpoint has no public origin, outside Development | critical | `MCP:PublicOrigin`, or `MCP:Scopes:{scope}:PublicOrigin`, then a restart |
| A tool that starts background jobs is installed without `VirtoCommerce.BackgroundJobs` | critical | Install the module |
| Nobody may approve the agents' changes in a scope, and self-approval is off | critical | **Agent approver**, with the toolset's role, for a person who reviews the changes |
| Only one person may approve them | warning | **Agent approver** for a second person |
| A declared role is missing, lacks permissions, or nobody holds it | warning | **Create the missing roles**, **Add the missing permissions**, or Security → Users |
| No public OAuth application lists an endpoint | warning | **Register** |
| Self-approval is on | info | Turn `MCP.Approval.AllowSelfApproval` off, unless one administrator runs the platform or it is a demo |
| Tools are switched off | info | **Agent tools** |

The people who may approve are the administrators and the holders of a role with the scope's approval permission, each counted once, and only those who may sign in. A check whose data the user may not read is left out and named, with the permission it needs.

<details>
<summary>Without the Admin Shell: register an agent and create a role by hand</summary>

**An agent's OAuth application.** Register one application per kind of agent in **Security → OAuth applications**: the screen is the same in the Admin Shell (3.1094.0 or later) and in the classic Manager (`VirtoCommerce.AdminAngularJs` 3.1096.0 or later). Select **Add**, then:

1. **Display name** and **Client ID**: the agent shows the name on the consent page; the user enters the client ID in the agent.
1. **Client type**: *Public*. The secret disappears, and **Require PKCE** switches on.
1. **Consent**: *Explicit*.
1. **Grant types**: *Authorization code* and *Refresh token* only.
1. **Redirect URIs**: the agent's address from the table below; type it and press Enter.
1. **Resources (MCP endpoints and APIs)**: tick the MCP endpoint the agent connects to, for example *MCP: Virto Commerce Back Office*. The screen lists the endpoint of every scope at its public origin; an endpoint marked *Not in Authorization:Resources* needs step 2 first. An address the list does not show, such as another host of the scope, goes to **Other resources**.
1. **Save**.

![A Claude client for the back-office MCP endpoint in Security → OAuth applications of the Admin Shell](docs/media/oauth-app-agent-admin-shell.png)

<details>
<summary>The same client in the classic Manager</summary>

![The same client in the OAuth applications blade of the classic Manager](docs/media/oauth-app-agent-classic.png)

</details>

| Agent | Redirect URI |
| --- | --- |
| Claude Code | `http://localhost:65111/callback` (the port of `--callback-port`) |
| Claude Desktop, claude.ai | `https://claude.ai/api/mcp/auth_callback` |
| ChatGPT | `https://chatgpt.com/connector_platform_oauth_redirect` |
| VS Code | `http://127.0.0.1:33418` and `https://vscode.dev/redirect` |

The redirect URI is where the agent receives the result of the sign-in, not an address of the platform. The values are the ones the agents use at the time of writing, and Agent setup registers the same; check the agent's documentation if a sign-in ends with an error page.

<details>
<summary>Why each field of the client</summary>

* **Client type** *Public*: the agent holds no secret, only the user's token.
* **Require PKCE**: the sign-in is protected by PKCE, as the MCP specification requires.
* **Consent** *Explicit*: the user sees which agent they let act as them, once per user and agent.
* **Grant types**: an agent signs the user in with an authorization code and renews the token with a refresh token. *Client credentials* and *Password* would let a client get tokens without the user's sign-in, so they stay off.
* **Resources**: the resources the client may ask a token for (RFC 8707), stored as `rsrc:` permissions; it must match the URL the agent uses exactly, scheme and port included. It limits what a client may request, not what it receives: a token request that names no resource gets a token for the whole platform API (`resource_server`). MCP clients name the MCP endpoint, so their tokens are for that endpoint only; see [What the token protects today](#what-the-token-protects-today).
* **Scopes**: an agent asks for the scopes the endpoint lists in its metadata (`/.well-known/oauth-protected-resource/admin/mcp`): `openid`, `profile` and `offline_access`. Of these the client needs only `scp:profile`; without it the sign-in ends with *This client application is not allowed to use the specified scope*. `openid` and `offline_access` need no `scp:` permission: `offline_access` comes with the *Refresh token* grant.
* What the screen shows after **Save** is what is stored. Scripts can send the same fields to `POST /api/platform/oauthapps`, as permissions and requirements:

    ```json
    {
      "clientId": "claude-code",
      "displayName": "Claude Code",
      "clientType": "public",
      "consentType": "explicit",
      "redirectUris": [ "http://localhost:65111/callback" ],
      "permissions": [
        "ept:authorization", "ept:token", "ept:end_session",
        "gt:authorization_code", "gt:refresh_token", "rst:code",
        "scp:profile",
        "rsrc:https://virtostart-demo-admin.govirto.com/admin/mcp"
      ],
      "requirements": [ "ft:pkce" ]
    }
    ```

</details>

**A role.** Each toolset module's README lists its role's permissions and why the role needs each, such as the Store module's *The role*. Create the role in **Security → Roles**, or with `PUT /api/platform/security/roles`. A script gives the role a new `id`: a role sent without an id under a name another role has replaces that role's permissions.

</details>

### Agents that register themselves

An agent that identifies itself with a client ID metadata document uses the HTTPS URL of a JSON document it publishes as its client id, as the MCP authorization specification recommends. The platform fetches the document at the sign-in, checks it, and treats the agent as a public client with PKCE, explicit consent, the authorization code and refresh token grants, and tokens only for the MCP endpoint it names, which the platform accepts only on that endpoint. The agent appears in **Security → OAuth applications** when a user first allows it, and in **Connected agents** like any other. **Connected agents** marks it *Self-registered* and filters by how the agent registered, and so does **OAuth applications** in the Admin Shell; the classic Manager lists it without the mark.

* Per scope: `MCP:Scopes:{scope}:AllowSelfRegisteredClients` set to `false` leaves a scope, such as a buyer scope, to the agents an administrator registered. Without the setting, the scope's own default applies: on for the back-office scope `admin`, off for the scopes of other modules unless their module turns it on.
* Closing a scope doesn't disconnect the agents already connected to it: **Connected agents** keeps listing them with the endpoints their users allowed, and their consent applies again if the scope opens again. Disconnect them there to make their users allow them again.

Which sites may register, and dynamic client registration for agents that don't publish a document, are platform settings: see [Clients that register themselves](https://github.com/VirtoCommerce/vc-platform/blob/dev/docs/techniques/oauth-sign-in-and-consent.md#clients-that-register-themselves) in the platform documentation.

### Troubleshooting

| Symptom | Cause |
| --- | --- |
| The sign-in page does not open, or the sign-in ends with an error page | The redirect URI or the callback port of the client does not match its registration |
| A self-registered agent gets *This client application is not allowed to use the specified resource(s)* | The MCP module is older than 3.1002.0, which does not support self-registering agents yet (register a client for the agent instead); or the scope doesn't allow agents that register themselves (`MCP:Scopes:{scope}:AllowSelfRegisteredClients`); or the endpoint is not in `Authorization:Resources` |
| A registered client gets *This client application is not allowed to use the specified scope* | The client lacks `scp:profile` (see *Why each field of the client*) |
| A registered client gets *The client application is not allowed to use the 'offline_access' scope* | The client lacks the *Refresh token* grant (`gt:refresh_token`) |
| An agent without a client id gets *The specified 'client_id' is invalid* | The platform could not use the agent's client metadata document: the documents are turned off, the site is not in `AllowedHosts`, or the document is invalid, and the platform log tells why. Or the agent does not support metadata documents: register a client for it |
| `invalid_token` after the sign-in | The token was issued for another address: the URL the agent uses must be listed in `Authorization:Resources` and ticked in the client's **Resources** exactly, scheme and port included. Or it was issued without an OAuth client (password grant): connect with the registered client |
| HTTP 403 | The scope requires a permission the user lacks, for example `vendor_portal:access` for `/vendor/mcp` |
| HTTP 403 from a client that runs in a browser | Its page origin is not the scope's origin: add it to `MCP:AllowedOrigins` or `MCP:Scopes:{scope}:AllowedOrigins` (see [Browser origins](#browser-origins)) |
| The agent sees fewer tools than expected | Tools the user has no permission for are not listed; a tool switched off in **Agent tools** is not listed either |
| **Agent setup** shows no platform roles or no OAuth applications | The user lacks `platform:security:read` or `platform:security:oauth_applications:read`; Readiness names the checks it left out |
| claude.ai or ChatGPT cannot reach the endpoint | They connect from their own cloud: the endpoint must be reachable from the internet over HTTPS |

To check a connection, ask the agent "What can you do in Virto Commerce?": **Agent audit log** (Admin Shell, **Configuration** menu) shows the call with the user and the client id, and **Connected agents** lists the agent. The [MCP Sample Module](samples/VirtoCommerce.MCP.SampleModule/README.md) walks through all of this on a local platform with Claude Code.

## Work with agents in the back office

Everything people do with agents is in the back office, in the Admin Shell's **Configuration** menu, on desktop and phone:

| Screen | Who | What it does |
| --- | --- | --- |
| Agent setup | `mcp:manage`; each action needs the platform's own permission for it in Security | Whether the platform is ready for agents: the endpoints to hand out and what is still missing, with the fix. The roles the installed modules declare, with **Create the missing roles**, **Add the missing permissions** and **Delete the role**; the agents' OAuth applications per endpoint, with **Register**, **Add the endpoint**, **Delete** and **How to connect**; the tools no declared role opens. See [Set up the platform for agents](#set-up-the-platform-for-agents). |
| Agent approvals | approvers of a scope (`mcp:approve`, or the scope's `ApprovalPermission`) | The queue of changes agents asked to make, with a menu counter. A change opens with **what will change**: the object, a *now → after* diff and the warnings of its dry run, then the request and the arguments. **Approve** runs the tool right away as the reviewer, with the same rules as `approve_pending_change`; **Reject** records the reason. Once applied, the screen shows the tool's result as a diff. |
| Agent audit log | `mcp:audit:read` | Every tool call with the user, the client, the scope, the duration and the outcome, filtered by outcome and scope. The search box takes a tool name, or the trace id an agent reported. A call links to the change it submitted or executed. |
| Agent tools | `mcp:manage` | Every tool of every scope with its kind (read, write, needs approval) and a switch; one switch per scope turns a whole scope off. |
| Connected agents | every signed-in user for their own agents, `mcp:manage` for everyone's | The agents users signed in to: the OAuth client, the user, the MCP endpoint, when it was connected and last used, and its active sign-ins. An agent that registered itself, without an administrator, is marked *Self-registered*, and the list filters by it. **Disconnect** revokes the sign-in at once. |

The global search of the back office (**Ctrl+K**) finds them too: **Agent tools** by name, title or description, with an *Off* or *Approval* mark (`mcp:manage`), and **Connected agents** by client or user name (one's own, or everyone's with `mcp:manage`). A result opens its screen with the search filled in; type `tools:` or `agents:` to search only there.

### Approve or reject a change

A tool marked as risky does not change anything when an agent calls it: the agent submits the change with a dry run and gives the user the change id. An approver opens it in **Agent approvals**, reads what will change and the warnings of the dry run, and approves or rejects it with a comment. **Approve** first checks that the requester may still make the change (the tool's dry run is repeated as the requester), then runs the tool right away, as the approver. By default nobody approves their own change, and a change that nobody reviews expires after 72 hours; [Approval](#approval) has all the rules.

### Find a call in the audit log

**Agent audit log** lists every tool call with the user, the agent's OAuth client, the scope, the duration and the outcome. When a user reports a problem, ask for the trace id the agent shows with an error and paste it in the search box: it finds the call, and the same id leads to the traces in your monitoring.

### Switch a tool off

An administrator switches tools off without a release on the **Agent tools** screen, or with the `MCP.Tools.Disabled` setting, one entry per line:

| Entry | Switches off |
| --- | --- |
| `activate_promotion` | the tool in every scope |
| `admin/activate_promotion` | the tool in the `admin` scope only |
| `vendor/*` | every tool of the `vendor` scope |

A tool that is switched off disappears from `tools/list`, a call to it is refused with a message the agent can pass on to the user and audited as `Disabled`, and its pending changes cannot be approved until it is switched on again. The change applies to the next request, with no restart.

### Disconnect an agent

In **Connected agents**, users see the agents they signed in to, with when they were last used. **Disconnect** ends an agent's sign-in at once: its next request is refused, and the user signs in again to reconnect. With `mcp:manage`, an administrator sees and disconnects everyone's agents.

Disconnect does not touch what the agent already handed over to the platform:

- The changes it submitted for approval stay in **Agent approvals** and can still be approved, as the requester's own changes. A change records the user, not the agent: when the user has several agents, the **Agent audit log** entry of the submission (outcome `PendingApproval`, with the change id and the client) shows which agent submitted it. After disconnecting an agent that misbehaved, reject its pending changes there.
- The bulk jobs it started keep running, and queued ones still start; the user or an approver cancels them with `cancel_job` from another session.

## Configuration

> [!NOTE]
> This section and the ones after it are for system integrators and developers.

### appsettings.json

```json
"MCP": {
  "PublicOrigin": "https://admin.example.com",
  "MaxRequestBodySize": 1048576,
  "ValidateAgentTokensOnAllEndpoints": true,
  "AllowedOrigins": [],
  "Scopes": {
    "vendor": { "Enabled": false },
    "ucp": { "Hosts": [ "store.example.com" ] },
    "admin": { "AllowedOrigins": [ "https://mcp-console.example.com" ] }
  }
}
```

| Key | Description |
| --- | --- |
| `MCP:PublicOrigin` | Origin advertised in the OAuth metadata and expected in token audiences. **Required outside Development**: without it, or the scope's own origin, `/{scope}/mcp` refuses access tokens and the module logs an error at startup (not for a scope with its own origin resolver, such as `ucp`, whose origin can come from the store URL), because the origin would otherwise come from the request's `Host` and forwarded headers. In Development it defaults to the origin of the request. |
| `MCP:MaxRequestBodySize` | Largest MCP request body in bytes, `1048576` (1 MB) by default; a larger request is answered with `413`: before it is read when it declares its length, and as soon as it passes the limit when it is sent chunked. `0` turns the limit off. The platform itself sets no limit, and tool arguments are small JSON. |
| `MCP:ValidateAgentTokensOnAllEndpoints` | `true` by default: on every endpoint of the platform, an agent's token is looked up in the token store, so **Disconnect** ends an agent's access to the REST API and GraphQL at once, not only to MCP: a request with a revoked agent token gets `401 invalid_token`. An agent's token is one issued for an MCP endpoint (its audience, of any scope, switched off or not), or issued to a client application registered for an MCP resource, as **Connected agents** lists them; the second covers a token of the agent's authorization requested without a resource. Other tokens, cookies and API keys are not looked up, so the rest of the platform behaves as before. It costs one token store lookup per request with an agent's token, and one cached client lookup per client. |
| `MCP:AllowedOrigins` | Origins of browser pages allowed to call every scope, besides each scope's own origin, for example a web MCP client such as MCP Inspector (`http://localhost:6274`). Empty by default. See [Browser origins](#browser-origins). |
| `MCP:Scopes:{scope}:Enabled` | Switches a scope off. Defaults to `true`. A scope switched off has no endpoint and no metadata, and is not on **Agent tools**; `{scope}/*` in `MCP.Tools.Disabled` instead keeps the endpoint and refuses every call. |
| `MCP:Scopes:{scope}:PublicOrigin` | Origin of one scope, for example the storefront host for a buyer scope. A module can decide the origin of its own scope instead: the UCP module takes it from `MCP:Scopes:ucp:PublicOrigin`, otherwise from the URL of the request's store. |
| `MCP:Scopes:{scope}:Hosts` | Hosts that serve the scope at `/mcp`, for example `store.example.com`. An entry with a port matches that port only. A host serves one scope; a host listed for two scopes stops the platform at startup. Add `https://{host}/mcp` to `Authorization:Resources`. |
| `MCP:Scopes:{scope}:AllowedOrigins` | Origins of browser pages allowed to call this scope only. |
| `MCP:Scopes:{scope}:AllowSelfRegisteredClients` | Whether agents that register themselves (client ID metadata document, dynamic registration) may connect to the scope with its URL only. Without it, the scope's own default applies (`McpScope.AllowSelfRegisteredClients`: `true` for `admin`, `false` unless the module that registers the scope turns it on); `false` leaves the scope to the agents an administrator registered, for example a buyer scope. See [Agents that register themselves](#agents-that-register-themselves). |

Invalid origins stop the platform at startup: an origin is an absolute `http` or `https` address without a path, query or fragment.

#### Browser origins

The MCP transport requires a server to check the `Origin` header, so a web page a user opens cannot reach an MCP server, for example through DNS rebinding. The module checks it on every scope, before the token:

- A request without `Origin` is not checked. Server-side MCP clients (Claude, ChatGPT, agents, MCP Inspector's CLI) send none, so they are not affected.
- A browser page may call a scope from the scope's own origin, the one its tokens are checked against on that endpoint (`MCP:Scopes:{scope}:PublicOrigin` or `MCP:PublicOrigin` at `/{scope}/mcp`, the host itself at `/mcp` of a host of `MCP:Scopes:{scope}:Hosts`, or the origin the scope's module resolves, such as UCP's store), and from the origins of `MCP:AllowedOrigins` and the scope's `AllowedOrigins`.
- Without a configured origin, the scope's origin is the request's own, whose `Host` a rebinding page chooses; it is accepted on `localhost` and loopback addresses only, the Development case.
- Any other origin, including the opaque `null` of sandboxed pages and files, is answered with `403` and a warning in the log.

A web MCP client hosted on another origin, such as MCP Inspector's browser UI, needs its origin in `AllowedOrigins`. The `Host` header itself is limited by the platform's `AllowedHosts` setting.

> [!NOTE]
> On a deployment where `Authorization:OAuthLoginPath` points to the storefront login page, the platform host needs the per-host login path from [VirtoCommerce/vc-platform#3121](https://github.com/VirtoCommerce/vc-platform/pull/3121) for the `admin` scope sign-in to work.

### Application Settings

| Setting | Type | Default | Description |
| --- | --- | --- | --- |
| `MCP.Approval.AllowSelfApproval` | Boolean | `false` | Allow a user to approve their own change. |
| `MCP.Approval.PendingChangeLifetimeHours` | Integer | `72` | Lifetime of a pending change. |
| `MCP.Audit.Enabled` | Boolean | `true` | Audit tool calls made through MCP scopes. |
| `MCP.Audit.LogArguments` | Boolean | `true` | Store tool call arguments in the audit log. |
| `MCP.Cleanup.Enabled` | Boolean | `true` | Run the recurring cleanup job (`MCP.Cleanup`). |
| `MCP.Cleanup.Cron` | Cron | `0 3 * * *` | Cleanup schedule, in UTC. |
| `MCP.Cleanup.AuditRetentionDays` | Integer | `90` | Audit entries and finished jobs older than this are deleted. |
| `MCP.Cleanup.PendingChangeRetentionDays` | Integer | `90` | Applied, failed, rejected and expired changes older than this are deleted. An approved change that never completed is kept for investigation. |
| `MCP.Tools.Disabled` | Long text | empty | Tools switched off, one per line: `tool`, `scope/tool` or `scope/*`. The **Agent tools** screen writes it. |
| `MCP.Tools.MaxTake` | Integer | `50` | Largest number of rows a list tool returns in one call. A tool that is not given a number returns 20 rows, or fewer if this limit is lower. |

### Permissions

| Permission | Description |
| --- | --- |
| `mcp:approve` | Review, approve and reject changes submitted in the `admin` scope. Other scopes name their own approver permission. |
| `mcp:audit:read` | Read the tool call audit log |
| `mcp:manage` | Open **Agent setup**; see the tools of every scope and switch them on and off; see and disconnect the AI agents of every user (without it, users see and disconnect their own) |

There is no permission to connect an agent. A tool is protected by the permission of what it does, the same one the back office and the REST API check, so an agent can do what its user can do and no more. Who may connect at all is decided by the OAuth clients an administrator registers, the sites allowed to register agents themselves (see [Agents that register themselves](#agents-that-register-themselves)), the user's consent, **Disconnect** in **Connected agents** and the scope switch in **Agent tools**. An MCP endpoint accepts only a token issued to a client: a token with no client, which the platform's password grant issues to an anonymous client, skips the consent and could not be disconnected, so it is refused. A scope can still require a permission for every request (`McpScope.Permissions`), as `vendor` requires `vendor_portal:access`.

### Observability

The audit log is the business record of who did what, kept in the database for the back office and for compliance. For operations, the module emits OpenTelemetry signals with the .NET APIs (`ActivitySource`, `Meter`, `ILogger`), so it needs no OpenTelemetry package; the [OpenTelemetry module](https://github.com/VirtoCommerce/vc-module-opentelemetry) exports them when the deployment opts in:

```json
"OpenTelemetry": {
  "Enabled": true,
  "Endpoint": "http://collector:4317",
  "Sources": [ "VirtoCommerce.MCP", "Experimental.ModelContextProtocol" ],
  "Meters": [ "VirtoCommerce.MCP", "Experimental.ModelContextProtocol" ]
}
```

| Signal | Name | Tags |
| --- | --- | --- |
| Span per tool call | `MCP tool {tool}` | `vc.mcp.scope`, `gen_ai.tool.name`, `mcp.method.name`, `vc.mcp.client_id`, `vc.mcp.outcome`, `vc.mcp.pending_change_id`; status `Error` for `Failed` and `Error` |
| Span per back-office review | `MCP review {decision} {tool}`, decision `approve` or `reject` | `vc.mcp.scope`, `gen_ai.tool.name`, `vc.mcp.pending_change_id`, `vc.mcp.approval.decision`, `vc.mcp.review.channel`; the spans the tool creates are inside it |
| Counter | `vc.mcp.tool.calls` | scope, tool, outcome |
| Histogram, seconds | `vc.mcp.tool.duration` | scope, tool, outcome |
| Counter | `vc.mcp.approval.decisions` | scope, tool, decision (`submitted`, `approved`, `applied`, `failed`, `rejected`, `expired`) |
| Counter | `vc.mcp.jobs` | final status |
| Log | `MCP tool {ToolName} called in scope {ScopeName} by {UserName}: {Outcome} in {DurationMs} ms` | with the trace and span ids |

An approved change that runs is recorded in the audit log and in `vc.mcp.approval.decisions`, not as an `MCP tool` span or in the tool call metrics.

Each scope has its own route, so the requests are named after it in traces and Application Insights: `POST /admin/mcp`, `POST /vendor/mcp`. `Experimental.ModelContextProtocol` adds the SDK's own spans and metrics for the JSON-RPC requests (`tools/call {tool}`, `mcp.server.operation.duration`). With the platform's ASP.NET Core and EF Core instrumentation, one tool call is one trace: the HTTP request, the SDK span, the tool span and the database queries inside it. The trace id is returned to the agent in `_meta.trace_id` and stored on the audit entry, so a user's report, the audit log and the traces lead to each other.

The SDK copies the text of a tool's error result into the status description of its `tools/call` span. That text can carry a caller's data, so the module keeps the span's `Error` status but replaces the description with the fixed `The tool returned an error.`; the agent still receives the full error, and the audit entry keeps it behind its permission.

### Rate limiting and CORS

The module does not limit the request rate and does not add CORS headers: both belong to the infrastructure in front of the platform. Limit the rate of requests to `/*/mcp`, and to `/mcp` on the hosts of scopes, in the API gateway or the load balancer, because an agent that goes into a loop can call a tool hundreds of times a minute. CORS is needed only for MCP clients that run in a browser, and such a client's origin must also be listed in `MCP:AllowedOrigins` (see [Browser origins](#browser-origins)); Claude, ChatGPT and other hosted clients call the server from their own back end.

## Architecture

```
┌────────────────────────────────────────────────────────────────────────────┐
│  AI agents: Claude, ChatGPT, IDEs, your own (OAuth 2.1 + PKCE)             │
├────────────────────────────────────────────────────────────────────────────┤
│  MCP endpoints  /admin/mcp · /vendor/mcp · /{scope}/mcp · /mcp of a host   │
├────────────────────────────────────────────────────────────────────────────┤
│  MCP module: scope, token, permissions, tool switches, approval, audit,    │
│  jobs, telemetry · Admin Shell plugin · REST API                           │
├────────────────────────────────────────────────────────────────────────────┤
│  Tools, prompts and resources of feature modules (Marketing, Catalog, ...) │
├────────────────────────────────────────────────────────────────────────────┤
│  Module services · background jobs · SQL Server / MySQL / PostgreSQL       │
└────────────────────────────────────────────────────────────────────────────┘
```

### Request pipeline

The MCP endpoints are endpoints of the platform's request pipeline, like its controllers, so an MCP request goes through the platform's error handling, security headers, forwarded headers, authentication and account lockout. The scope of a request is the metadata of the endpoint that routing matched (`McpScopeEndpointMetadata`), and the module adds its steps through the platform's module hooks:

| Where | Hook | What runs |
| --- | --- | --- |
| After routing, before authentication | `IPlatformStartup.ConfigureAfterRouting` | The body size limit (`413` before anything reads the body), the JSON-RPC request read once (`HttpContext.GetMcpRequest()`), then the compatibility of JSON-only `tools/list` probes |
| After authentication, before authorization | `IPlatformStartup.ConfigureAfterAuthentication` | The `Origin` of browser requests (`403` for an origin the scope does not allow), after the modules' steps after routing so the scope's origin is resolved; then the scope's token rules: the user comes from the MCP access token only; the `401` challenge and `403` of the MCP authorization flow. On the other endpoints, an agent's token is looked up in the token store (`MCP:ValidateAgentTokensOnAllEndpoints`) |
| With the platform's endpoints | `IModule.PostInitialize` | `UseEndpoints(e => e.MapMcpScopes())`: `/{scope}/mcp` of every scope, and `/mcp` of a scope's hosts (`RequireHost`) |

The MCP steps run only for a request whose endpoint is an MCP endpoint; other requests pass them untouched, except for the token store lookup of an agent's token. A module that adds a step for its own scope, such as UCP's store of the request, registers it in the same hooks and finds the scope with `HttpContext.GetMcpScope()`.

A step that decides per operation, such as a quota for write tools or an extra access rule, reads the operation with `HttpContext.GetMcpRequest()` instead of parsing the body again: its `Method` (`tools/call`, `tools/list`, ...) and the tool names of a `tools/call`. The MCP server reads the parameters ignoring case, so a request can carry several names (`name` and `Name`); `ToolNames` has every one of them, `ToolName` is set only when there is exactly one, and `IsAmbiguous` tells the two apart. Decide on every name: the module's own sign-in challenge does. Registered in `ConfigureAfterAuthentication`, the step also sees the validated user, and refuses with any HTTP status, for example `429` with `Retry-After`.

### Tool call flow

1. The agent sends `tools/call` to a scope's endpoint with the user's bearer token.
1. The module resolves the scope from the path or the host, reads the token with the platform's OpenIddict validation, and checks that it was issued for this endpoint, to an OAuth client, for a user (not to the client itself), and is still valid in the platform token store.
1. The scope's permission, if it has one, and the tool's `[Authorize]` permissions are checked, then the tool switch (`MCP.Tools.Disabled`), then `[McpPermission]` and, for review tools, whether the user is an approver.
1. Arguments are validated. An argument the tool does not take, its name compared exactly (`dry_run` or `DryRun` for `dryRun`), and a missing required argument are returned as the tool's error, not a protocol error, so the model can correct the call; the first names the arguments the tool takes.
1. A tool marked `[McpRequiresConfirmation]` asks the user in the chat first, when the client can ask (see [Confirmation in the chat](#confirmation-in-the-chat)); a call the user declines does not run.
1. A tool marked `[McpRequiresApproval]` does not run: it runs once with its `dryRun` (or `dry_run`) parameter set, and the call is stored as a pending change with that preview. If the dry run fails, nothing is submitted and the agent gets the error. A tool that requires approval but has no dry-run parameter is refused, and reported as an error at startup. With a `Condition`, only the calls the condition selects are held.
1. Otherwise the tool runs as the user and calls the module's services.
1. The call is audited (user, OAuth client, tool, arguments, outcome, duration, trace id), logged and traced.
1. An approver reviews the pending change in the back office or with the review tools. Approving repeats the dry run as the requester, and then runs the tool with the stored arguments, as the approver. The scope's call filters run around both, as around the call that submitted it.

A tool refuses a request with `McpException` (audited as `Failed`) or `McpForbiddenException` (audited as `Forbidden`): the agent gets the message as it is, as the tool's error. A call that returns a tool error carries the trace id in `_meta.trace_id`; protocol errors, such as an unknown tool, are JSON-RPC errors without it.

### Scopes

A scope is an MCP surface for one kind of agent. Only the tools, prompts and resources marked for a scope are visible and callable on it.

| Scope | Endpoint | Registered by | Who connects |
| --- | --- | --- | --- |
| `admin` | `/admin/mcp` | this module | signed-in platform users; each sees the tools their permissions allow |
| `vendor` | `/vendor/mcp` | the vendor portal module (not yet; this module no longer registers it) | vendor portal users with the `vendor_portal:access` permission |
| `ucp` | `/ucp/mcp` | the [UCP module](https://github.com/VirtoCommerce/vc-module-ucp), from version 3.1011.0; switching the scope off turns all of UCP off; earlier UCP versions map the endpoint themselves (see [Coexistence](#coexistence-with-modules-that-host-their-own-mcp-endpoint)) | buyers and shopping agents |

Every request is stateless: the scope and the user are resolved per HTTP request, so replicas need no session affinity and one deployment serves all scopes side by side.

A scope can also be served at `/mcp` on hosts of its own, for example the storefront host for a buyer scope, set with `MCP:Scopes:{scope}:Hosts`; the scope stays available at `/{scope}/mcp` as well. At `/mcp` of a host, the OAuth resource is that host's address, so a token for `https://store.example.com/mcp` is not accepted at `https://store.example.com/ucp/mcp`, and the other way round.

### Authentication

MCP endpoints accept only bearer tokens issued by the platform for the exact MCP resource (RFC 8707 audience), read with the platform's OpenIddict validation. Cookies, API keys and basic authentication are ignored on them. A token issued to the client itself (client credentials, whose subject is the client) is refused: every call acts as a signed-in user. An anonymous request to a scope that requires a user gets an HTTP 401 challenge pointing to the scope's protected resource metadata (RFC 9728), which starts the platform OAuth flow in the MCP client:

```
GET /.well-known/oauth-protected-resource/{scope}/mcp
GET /.well-known/oauth-protected-resource/mcp        (the /mcp endpoint of a scope host)
```

On every request the token is also looked up in the platform token store, so a revoked token or sign-in session stops working on all replicas right away. A tool that signs the user out, such as a buyer's `logout`, calls `IMcpSessionService.SignOutAsync(user)`.

A token without a token id is refused while the platform stores tokens, which it does by default.

#### What the token protects today

The MCP endpoints check that a token was issued for them. The platform accepts the token of an agent that registered itself only on the path of its MCP endpoint, and refuses it with `invalid_token` anywhere else. It doesn't check the audience of other tokens, so a token issued for `/admin/mcp` to an agent an administrator registered is also accepted by the platform's REST API and GraphQL, with the permissions of its user. For such agents:

- The tool switch, `[McpRequiresApproval]`, `[McpRequiresConfirmation]` and the MCP audit apply to calls made through MCP. They guard the user against an agent's mistakes; they are not a boundary against whoever holds the token, who can call the REST API the tools wrap directly.
- **Disconnect** stops the agent's token at once on MCP and, with `MCP:ValidateAgentTokensOnAllEndpoints` (on by default), on the REST API and GraphQL as well. With it off, the token works on the REST API until it expires. The platform's own `Authorization:EnablePersistentStorageTokenValidation` checks every token instead, which also ends a token as soon as its user's password or roles change.
- A client registered with `rsrc:` permissions that asks for a token without naming a resource gets a token for the whole platform API (`resource_server`). It is still an agent's token: **Disconnect** ends it on the REST API too, and the back office refuses it for reviewing pending changes.

### Approval

- By default a change cannot be approved by the user who requested it (`MCP.Approval.AllowSelfApproval`), nor by another user while the requester is signed in as them (`security:loginOnBehalf`).
- Pending changes are reviewed by a person: `approve_pending_change` runs only after the user confirms it in the chat, and the back office's approve and reject endpoints refuse an agent's token.
- The approver must also be allowed to run the tool, and a tool switched off cannot be approved.
- The requester must still be able to make the change: before it runs as the approver, the tool's dry run is repeated as the requester. A requester whose account is gone or locked, who lost the tool's permission, or whose stores or sellers do not cover the change is refused, and the change stays pending for the approver to reject. A tool that requires approval therefore needs a dry run.
- The change runs as the approver, whose access may be wider. A tool held for approval should store the scope of the change explicitly in its arguments (for example the store ids), not "every store I may use", which differs between the requester and the approver.
- The requester's dry run sees the requester as `RequestContext.User` only; `HttpContext.User` and the platform services that read the current user still see the approver. A tool's dry run should take the user from its request context.
- The dry run runs again at approval, so a dry run must not have side effects (counters, lookups that write).
- The approver sees the preview of the dry run made when the change was submitted, but an approval does not apply that preview: the tool runs with the request's arguments on the data as they are at approval. When the data changed while the change waited, the approval is either refused, because the requester's dry run now fails (the change stays pending: reject it, or ask the requester to submit it again), or it applies what the preview did not show: an argument that holds a complete list, for example, removes an entry added in the meantime. The result recorded with the change shows what the tool did, in **Agent approvals** and in `get_pending_change`. So approve a change soon, and reject one whose object changed since it was submitted, so that the requester submits it again.
- `get_pending_change`, `approve_pending_change` and `reject_pending_change` answer with the arguments whole when they take at most 16 KB (16,384 characters). Longer arguments come back shortened, at any depth and as `McpShorteningExtensions` shortens data ([Previews](#previews)): a list of more than 30 items is replaced by `{ "truncated": true, "length": <its characters>, "items": <its number of items>, "first": [<its first 20 items>] }`, and a text of more than 55 characters shows its first 50 and ends with `...`. Objects and shorter lists stay, their contents shortened the same way. When items with many fields still make the arguments shown longer than 16 KB, the lists show half as many items, and half again, down to 1. Only the lists and the texts are bounded: an object is never cut, so a wide object, or one wide item, can still make the arguments shown longer than 16 KB. The preview and the result beside the arguments are not shortened: the tool that made them keeps them short. `arguments_note`, before `arguments`, gives the length of the whole arguments, names the truncated lists (`rows`, `rows[].images`) and says when texts were cut. The stored arguments stay whole, and the note ends with where, by the change's status: the approved run uses them (pending), the approved run used them (approved, applied or failed), or the stored arguments are kept whole (rejected or expired). To an approver who may review the change it adds that they see them whole in **Agent approvals**; to any other user, such as a requester without the approval permission, it does not name the screen, which they cannot open. `approve_pending_change` tells the agent to say so to the user before the user asks to approve.
- A change expires after `MCP.Approval.PendingChangeLifetimeHours` (72 by default) and can no longer be approved.
- A change is executed at most once, even if two approvers, or two replicas, approve it at the same time.
- A call with `dryRun: true` changes nothing, so it runs right away instead of being submitted.
- Changes are approved in scopes with approval only (`McpScope.ApprovalPermission`; `admin` by default). In any other scope, a call to a tool marked `[McpRequiresApproval]` is refused and audited as `Error`, and the tool is reported as an error in the log at startup. So is such a tool without `[McpScope]`, because on endpoints without a scope its calls are not held for approval.
- An approved change runs to the end and its result is recorded, even if the approver's client disconnects.

Changes are reviewed in the back office or with the first four tools below, present in every scope with approval; the two job tools are in the `admin` scope, and in the `vendor` scope where the vendor portal module registers it. An approver of a scope works with every change of that scope; any other user sees and withdraws only the changes they requested.

| Tool | Purpose | Who |
| --- | --- | --- |
| `list_pending_changes` | Compact list of submitted changes, by status | approvers: all changes; others: their own |
| `get_pending_change` | Arguments, dry-run preview, reviewer and result of one change; arguments longer than 16 KB come back shortened, as `arguments_note` says ([Approval](#approval)) | approvers: any change; others: their own |
| `approve_pending_change` | Approves the change and runs the tool with the stored arguments, as the approver, after the requester's dry run passes; its confirmation in the chat shows the tool, the requester and the first 10 masked arguments of the change, then how many others it has ([Confirmation in the chat](#confirmation-in-the-chat)); with a client that cannot ask, it is refused and the change is approved in the back office | approvers only |
| `reject_pending_change` | Rejects the change; the requester uses it to withdraw their own change | approvers: any change; others: their own |
| `get_job_status` | Status and progress of a background job started by a bulk tool, and the job's result when its handler recorded one; a result longer than 16 KB comes back shortened, as `result_note` says ([Bulk tools and jobs](#bulk-tools-and-jobs)) | the user who started it, the requester of the change that started it, approvers |
| `cancel_job` | Cancels a queued or running background job | as `get_job_status` |

### Settings tools

Two read-only tools in the `admin` scope answer questions about the platform's settings, for every role. They need `platform:setting:read`, the permission the back office's **Settings** screen reads with, and they show what that screen shows: hidden settings are left out, and the values are the platform-wide ones. Unlike the screen, they leave out a setting the platform's configuration sets, by `VirtoCommerce:Settings:Override:CurrentValue` or in the `PlatformSettings` section: it is neither listed nor explained. A default the configuration sets (`VirtoCommerce:Settings:Override:DefaultValue`) is the default they show, and a value is changed when it differs from that default.

| Tool | Purpose |
| --- | --- |
| `search_settings` | Settings found by words in their name, title, description or group, by module, or changed from their defaults, each with its title, description, module, group, type, value and default; pages with `skip` and `take` |
| `explain_setting` | One setting: what it does, its value, default and allowed values, whether a change needs a restart, whether objects such as stores keep their own values, and a link that opens it on the **Settings** screen |

No tool changes a setting: the answers name the screen that does. A secret is never listed and its value is never returned, so an agent never proposes to send one. A setting is a secret when it is typed `SecureString`, when its name has the word Key, Secret, Password, Token or Credential, also as a plural or followed by digits (`ApiKeys`, `ApiKey2`), when it is a setting of a Virto Commerce module known to be a secret, or when a module names it:

```csharp
// Module.Initialize
serviceCollection.AddMcpSecretSettings("MyModule.SigningCode");
```

The rule errs on the safe side: settings such as `VirtoCommerce.Search.ElasticSearch8.TokenFilter` are hidden too. A module whose own tools describe settings applies the same rule through `IMcpSecretSettings`, and a solution replaces the rule for every toolset by registering its own ([Describe settings](docs/toolset-helpers.md#describe-settings)).

### Audit and cleanup

Every call made through a registered scope is audited with one of the outcomes `Succeeded`, `PendingApproval`, `Forbidden`, `Declined` (the user did not confirm it in the chat), `Canceled` (the call was canceled while it ran, by a timeout or a client that went away; it may have changed data partly), `Disabled` (the tool is switched off), `Failed` (the tool returned an error or refused the request with an `McpException`) or `Error` (unknown tool, invalid arguments, a tool that needs approval in a scope without it, unexpected error). Reviews made in the back office are audited with the client id `back-office`. A tool that acts on a pending change links its audit entry to it with `requestContext.SetAuditPendingChangeId(changeId)`.

The recurring job `MCP.Cleanup` deletes audit entries, finished jobs, and applied, failed, rejected and expired changes older than the retention settings. An approved change that never completed is kept: it needs a person to look at it. The job also marks overdue pending changes as expired, which removes their sensitive arguments.

### Admin Shell plugin

The screens of [Work with agents in the back office](#work-with-agents-in-the-back-office) are an [Admin Shell](https://github.com/VirtoCommerce/vc-module-admin-shell) plugin built with VC-Shell. The plugin is in `src/VirtoCommerce.MCP.Web/vue` (Vue 3, `@vc-shell/framework`, Yarn 4). `dotnet publish`, and so `vc-build Compress`, builds it into the package as `plugins/admin-shell`; `-p:SkipAdminShellPlugin=true` leaves it out. To work on it against a running platform:

```bash
cd src/VirtoCommerce.MCP.Web/vue
yarn install
yarn build    # then copy ../plugins/admin-shell to modules/VirtoCommerce.MCP/plugins/admin-shell; no restart needed
```

### Coexistence with modules that host their own MCP endpoint

A module that maps its own MCP endpoint, as earlier UCP versions do at `/ucp/mcp`, shares the same MCP server. On such an endpoint, primitives marked with `[McpScope]` are removed, so scoped tools never appear where scopes are not enforced. [Upgrading from a version that hosted its own MCP endpoint](https://github.com/VirtoCommerce/vc-module-ucp#upgrading-from-a-version-that-hosted-its-own-mcp-endpoint) in the UCP README describes what moved and what stays in UCP. Both modules must use the same version of the MCP SDK (2.3.0 for this module): the platform loads one copy of an assembly, the newest, for all modules.

## Developer guide

### Add tools to a scope

Tools are ordinary SDK tool types. Mark the class or the method with `[McpScope]`, protect it with a platform permission, and register the type from the module's `Initialize`:

```csharp
[McpServerToolType]
[McpScope(McpScopes.Admin)]
[Authorize(MarketingConstants.Security.Permissions.Read)]
public class PromotionTools
{
    [McpServerTool(Name = "search_promotions", ReadOnly = true)]
    [Description("Search promotions. Returns compact rows.")]
    public Task<object> SearchPromotions(IMcpPageSizeResolver pageSizeResolver, string query, int? take = null) { ... }

    [McpServerTool(Name = "activate_promotion", Destructive = true)]
    [Description("Activate a promotion.")]
    [Authorize(MarketingConstants.Security.Permissions.Update)]
    [McpRequiresApproval]
    public Task<object> ActivatePromotion(string promotionId, bool dryRun = false) { ... }
}

// Module.Initialize
serviceCollection.AddMcpTools<PromotionTools>();
```

- `AddMcpPrompts<T>()` and `AddMcpResources<T>()` register prompts and resources the same way. A static class is registered with `AddMcpTools([typeof(MyTools)])`. `AddMcpCapabilities<TAssemblyMarker>()` registers every tool, prompt and resource class of the assembly of `TAssemblyMarker`, an empty class of the module's MCP project (`McpAssemblyMarker` by convention).
- Every tool, prompt and resource is serialized with `McpSerialization.Options`, the same for all modules: the MCP SDK's defaults with snake_case names, so an agent sees one convention in every tool. Characters are written as they are (`>`, `&`, `Müller`), not as `\u` escapes, because the agent reads the JSON as text. A module does not pass options of its own, and the options are read-only.
- A tool reads an object an agent sends, such as a section or a row, with `McpSerialization.StrictOptions`: the same names, and a field the object does not have is refused instead of ignored, so a misspelled field never changes nothing silently. `McpSerialization.TryGetUnmappedMember(exception, out var name)` tells that refusal from a value of the wrong kind and gives the refused field's name (`colour`), for the tool's own message.
- A primitive without `[McpScope]` is not exposed on any registered scope. Names must be unique within a scope; a duplicate is reported as an error in the log at startup.
- `[Authorize]` hides the tool from `tools/list` and refuses `tools/call` for users without the permission, before the tool runs.
- In a scope that requires a signed-in user, every tool must say who may use it: `[Authorize]`, `[McpPermission]`, `[AllowAnonymous]`, or `[McpAnyUser]` for a tool every signed-in user may call because it checks access to its data itself. A tool that says none of them is not served in that scope, and a warning at startup names it, so a forgotten permission hides the tool instead of opening it to every user. Prompts and resources are not covered by this rule; protect them with `[Authorize]` or `[McpPermission]` when they return data. A prompt or resource whose `[McpPermission]` the user does not have is neither listed nor readable; prompts and resources are not audited and have no switch.
- Tool methods can take any registered service as a parameter, as well as `RequestContext<CallToolRequestParams>` and `CancellationToken`. `HttpContext.GetMcpScope()` returns the scope of the current request.
- In a scope open to anonymous users (`RequireAuthenticatedUser = false`), mark a tool that needs a signed-in user with `[McpRequiresUser]`: it is listed to anonymous users, and an anonymous call to it is answered with an OAuth challenge, so the client signs the user in and repeats the call. A tool with `[Authorize]` or `[McpPermission]` is answered the same way, but is not listed to anonymous users.
- A tool that returns a list takes an optional `take` and passes it through `IMcpPageSizeResolver.GetPageSizeAsync(take)`, so an agent cannot load thousands of rows into its context with one call.

### Add a scope

A module can register its own scope, or replace the description of a built-in one (the last registration of a name wins):

```csharp
serviceCollection.AddMcpScope(new McpScope
{
    Name = "category-manager",
    Title = "Category Manager",
    Instructions = "Tools for category managers...",
    RequireAuthenticatedUser = true,
    Permissions = ["catalog:access"],
    ApprovalPermission = "catalog:approve", // optional: turns approval on in the scope
    AllowSelfRegisteredClients = true,       // optional: agents connect with the URL only; MCP:Scopes:{scope}:AllowSelfRegisteredClients overrides it
});
```

A scope that needs its own challenge bodies, its own public origin or its own step in the tool calls declares them with the scope; they apply to its requests only, and every other scope keeps the module's:

```csharp
serviceCollection.AddMcpScope(new McpScope { Name = "ucp", RequireAuthenticatedUser = false }, scope => scope
    .WithChallengeWriter<UcpMcpChallengeWriter>()          // McpChallengeWriter: bodies of the 401 and 403 responses
    .WithPublicOriginResolver<UcpMcpPublicOriginResolver>() // IMcpPublicOriginResolver: OAuth resource and token audience
    .WithCallToolFilter<UcpMcpCallToolFilter>());           // IMcpCallToolFilter: a step around every tool call
```

The services are registered under the scope's key and resolved with `IServiceProvider.GetMcpScopeService<T>(scope)`, so an implementation never checks which scope it serves.

`Version` sets the server version reported to MCP clients; it defaults to the version of this module. With `ApprovalPermission`, the review tools appear in the scope and work with its changes only; to narrow what an approver reviews, for example to the changes of their own seller, override `McpApprovalService.CanReviewAsync`.

### Wrap the tool calls of a scope

A module that needs its own step around every tool call of its scope, for example its own error format or its own telemetry, implements `IMcpCallToolFilter` and registers it for the scope:

```csharp
public sealed class StoreToolCallFilter(IStoreService storeService) : IMcpCallToolFilter
{
    public async ValueTask<CallToolResult> InvokeAsync(
        McpRequestHandler<CallToolRequestParams, CallToolResult> next,
        RequestContext<CallToolRequestParams> context,
        CancellationToken cancellationToken)
    {
        // check or change the call, then call the tool
        return await next(context, cancellationToken);
    }
}

serviceCollection.AddMcpCallToolFilter<StoreToolCallFilter>("category-manager"); // McpScopes.Any for every scope
```

A module that registers the scope itself declares the filter with it instead: `.WithCallToolFilter<StoreToolCallFilter>()` (see [Add a scope](#add-a-scope)).

The filter is resolved from the request's services and runs inside the module's pipeline: after the permission checks, the switch and the argument validation, and within the audit and the `MCP tool` span, so the result it returns is the one that is audited and its spans are children of the tool's span. Calls of other scopes and of endpoints without a scope skip it. For a call held for approval it runs for the dry run; when the change is approved, it runs again around the requester's dry run and around the execution, so a per-tool policy also applies to approved changes. The [UCP module](https://github.com/VirtoCommerce/vc-module-ucp) uses it for its buyer error envelopes and its `UCP {operation}` spans.

### Permissions limited to stores or sellers

`[Authorize("marketing:read")]` accepts a permission granted globally only: a user whose role grants `marketing:read` for some stores (a permission scope, such as `MarketingStoreSelectedScope`) would not see the tool at all. Use `[McpPermission]` instead: the tool is visible to users who have the permission globally or with scopes, and the tool limits the data itself.

```csharp
[McpServerTool(Name = "search_promotions", ReadOnly = true)]
[McpPermission("marketing:read")]
public object SearchPromotions(RequestContext<CallToolRequestParams> context, string store_id = null)
{
    var grant = context.User.GetMcpPermissionGrant("marketing:read");
    var storeIds = grant.IsGlobal ? null : grant.GetScopeValues("MarketingStoreSelectedScope"); // null: every store

    if (store_id != null && !grant.Allows("MarketingStoreSelectedScope", store_id))
    {
        throw new McpForbiddenException($"You do not manage the marketing of store '{store_id}'.");
    }
    ...
}
```

- `GetMcpPermissionGrant` reads the scopes as type and value, so the tool does not depend on the scope classes of the module that defines them. A scoped claim that cannot be read grants no scope, never the global permission.
- `user.IsGranted(permission, scopeType, scopeValue)` checks one value, such as a store: the permission granted globally or for that value. Without a scope type, for a permission whose module cannot limit it, only a global grant counts.
- `McpForbiddenException` returns the message to the agent as the tool's error, and the call is audited as `Forbidden`.
- `[McpPermission]` and `[Authorize]` can be combined; the user needs both.
- `[McpPermission]` only says that the permission is granted somewhere. A tool must narrow the data itself, for every argument that names a store or a seller and for every object it loads by id, as the marketing sample's `MarketingAccess` and `ContentTools` do. A tool that skips it lets a user limited to one store work on all of them.

> [!NOTE]
> The platform role manager keeps permission scopes only when a role is updated: a role created with scoped permissions in one call is saved with global permissions. Save the role once more after creating it, until this is fixed in the platform.

### Design a toolset

Give each role a toolset with five layers, in roughly this ratio. [Build an MCP toolset for a role](docs/role-toolsets.md) is the whole method: the role brief, the tools, the safeguards, the role's permissions, an example routine and tests. [Helpers and tests for MCP toolsets](docs/toolset-helpers.md) has the building blocks: pages, findings and the rows a module makes of them (`CopyAs`, `GetFix`), links to screens, time windows, the shapes of a setup that modules plug into, settings described as the back office does without secrets, and a test package that calls tools as a user and checks the conventions.

| Layer | Count | What it is | The module helps with |
| --- | --- | --- | --- |
| Orientation | 2-3 | "Where am I, what is the state": aggregated, opinionated reads that the model can reason over | |
| Finders | 2-4 | Scoped searches returning ids and the 5-8 fields that matter for the decision, never full objects | `IMcpPageSizeResolver` for the page size |
| Analysis | 1-3 | Answers the platform computes cheaply and the model cannot: what is over budget, what stacks, what is missing | |
| Intent-level actions | 3-6 | The verbs of the role, not entity saves: `pause_promotion`, `hold_order_for_review`. Each takes `dryRun` and returns a diff. | `McpChangePreview` for the diff, `[McpRequiresApproval]` for a second person |
| Bulk | 1-2 | Accept a list or a filter, start a background job, return a job handle and a preview of the first items | `IMcpJobDispatcher` and `get_job_status` |

### Previews

`McpChangePreview` is a common shape for what an action does or did: the action, the object, a list of field changes (`from`, `to`) and warnings for the approver. Return it from the dry run and from the real run, so the agent, the approver and the audit see the same thing; the **Agent approvals** screen renders it as a diff.

```csharp
var preview = new McpChangePreview { Action = "extend", ObjectType = "promotion", ObjectId = promotion.Id, DryRun = dryRun }
    .AddChange("end", promotion.EndDate, newEndDate)
    .AddWarning("Estimated extra discount cost: about 30,000 USD.");
```

A preview of many objects gives counts and examples rather than every object, and shortens its data as `McpShorteningExtensions` (namespace `VirtoCommerce.MCP.Core.Extensions`) does, the same in every module:

- `ShortenText` cuts a text of more than 55 characters to its first 50 and `...`; a text only a little longer than 50 stays whole.
- `ShortenList` shows the first 20 items of a list of more than 30, and every item of a shorter one.
- `JoinShortened` separates the items `ShortenList` shows with commas and says how many it leaves out: `Red, Green and 12 more`, `... and 1,997 more`.
- `PickExamples` picks the examples of a list: every item of up to 30, else 20 picked by a hash of each item's key (SHA-256 of the key in lower case), shown in the list's order. The same items give the same examples in any order and in every process, so the dry run, the stored preview and a later dry run show the same ones.

Shorten data only (names, descriptions, values, the items of a list), and write the tool's own messages, warnings and summaries whole.

### Approval conditions

When only some calls of a tool are risky, name a condition: a public static method of the tool class that decides from the arguments.

```csharp
[McpRequiresApproval(Condition = nameof(NeedsApproval))]
public Task<object> GenerateCoupons(string promotion_id, int count, bool dryRun = false) { ... }

// One code for a complaint runs at once; a mass mailing waits for a second person.
public static bool NeedsApproval(IReadOnlyDictionary<string, JsonElement> arguments) =>
    !arguments.TryGetValue("count", out var count) || count.ValueKind != JsonValueKind.Number || count.GetInt32() > 1000;
```

A condition that cannot be found counts as "needs approval" and is reported as an error in the log at startup, so a typo never skips the approval.

### Confirmation in the chat

A call that changes something at once, without a second person, can still ask its own user first: the agent's client shows the question in the chat with **Confirm** and **Decline**, and the tool runs only after **Confirm**.

```csharp
[McpServerTool(Name = "pause_promotion", Destructive = true)]
[McpRequiresConfirmation("Pause promotion {promotion_id} now? Buyers stop getting its discount right away. Reason: {reason}")]
public object PausePromotion(string promotion_id, string reason, bool dryRun = false) { ... }
```

- `{argument}` in the message is replaced by the value of that argument of the call; `[McpSensitive]` values are shown as `***`, and a value of more than 55 characters shows its first 50 and `...` ([Previews](#previews)). A list shows its number of items and its first 3, each cut so: `2,000 items: a1, a2, a3 and 1,997 more`; a list of up to 4 items shows them all (`4 items: a, b, c, d`). An object shows its JSON, cut so. Without a message, the question names the tool and lists its first 10 arguments, then a line `and N more arguments` when the call has more. The confirmation of `approve_pending_change` lists the change's arguments the same way.
- A declined or dismissed question ends the call with a tool error ("The user did not confirm the call, so nothing was done"), and the call is audited as `Declined`. A confirmed call runs and is audited as usual; the question itself is not audited.
- A dry run (`dryRun: true`) does not ask. A tool with both attributes asks before it submits the change for approval.
- The answer is tied to the question: the server issues the question's state protected with ASP.NET Core data protection (signed and encrypted), bound to the user, the tool, the arguments and a nonce, and valid for 10 minutes and once. A client cannot make up a state and attach an answer to its first call; if the agent repeats the call with other arguments, the user is asked again.
- The module's own `approve_pending_change` asks the approver before it applies a change; the marketing sample's `pause_promotion` asks before it pauses a promotion.

**Clients.** The question uses MCP elicitation (form mode). The MCP endpoints are stateless, so a server can't send a client a request of its own in the middle of a call; it answers the call with an input-required result instead, and the client asks the user and repeats the call with the answer: multi round-trip requests (MRTR), from the 2026-07-28 protocol revision. Clients that speak that revision and declare elicitation ask the user. What happens with other clients, today most of them, is the tool's `Fallback`:

| `Fallback` | With a client that cannot ask |
| --- | --- |
| `McpConfirmationFallback.Allow` (default) | The call runs as without the attribute; most clients ask the user to allow each tool call with their own prompt. `pause_promotion` uses it. |
| `McpConfirmationFallback.Refuse` | The call does not run and is audited as `Declined`; the agent is told to have the user do it in the back office. `approve_pending_change` uses it, so a change is approved only where a person confirms it: in the chat of a client that can ask, or in **Agent approvals**. |

```csharp
[McpRequiresConfirmation("Approve change {change_id} and run it now, as you?", Fallback = McpConfirmationFallback.Refuse)]
```

**Not a security control.** The client reports the user's answer, so confirmation guards the user against an agent's mistake, not against a client that answers by itself. For a change that a second person must check, use [approval](#approval).

### Bulk tools and jobs

A bulk tool hands the work to the platform background job engine through `IMcpJobDispatcher` and returns at once:

```csharp
return await jobDispatcher.EnqueueAsync<GenerateCouponsJob>(requestContext, payload, new McpJobRequest
{
    Title = $"Generate {count} coupons",
    TotalCount = count,
    Preview = firstCodes,
});
```

- The handler is an ordinary `IBackgroundJobHandler<TPayload>`, registered with `AddBackgroundJob`. Its progress reports become the progress of the job, shown in the admin UI and returned by `get_job_status`.
- Mark the tool `[McpRequiresBackgroundJobs]`, or its class when every tool of the class starts jobs: without `VirtoCommerce.BackgroundJobs` the tool answers that background jobs are not available, and the mark lets the back office tell an administrator so. The conventions check ([`background-jobs`](docs/toolset-helpers.md#check-the-conventions)) requires the mark on every tool that takes `IMcpJobDispatcher`, so keep the bulk tools in a class of their own.
- The result is an `McpJobHandle`: `job_id`, `status`, `title`, `total_count`, `message` and the preview. The job keeps the preview as tool answers are written (`McpSerialization.Options`, snake_case names), and `get_job_status` returns it beside the job's result, written the same way. A queued job is canceled at once by `cancel_job`; a running one stops when the job engine supports cancellation. A queued job of a tool switched off with `MCP.Tools.Disabled`, or whose user or the requester of its change no longer exists or is locked, does not start.
- The handler records what the job did, such as its counts and every item it refused, as the job's result: the job context it is given implements `IMcpJobResultContext`, and `await context.SetMcpJobResultAsync(result, cancellationToken);` (`McpJobExecutionContextExtensions`) records it; in the context of a job that runs without the MCP module's tracking it does nothing. The result is serialized as tool answers are (`McpSerialization.Options`) and saved with the job's next progress save and with its final save, so a failed or canceled job keeps the partial result. The job keeps the result whole, with no length limit. `get_job_status` returns it whole when it takes at most 16 KB (16,384 characters), and a longer one shortened, by the rules and the code that shorten the arguments of a pending change ([Approval](#approval)): a list of more than 30 items shows its first 20, with `"truncated": true`, its length and its number of items, and a text of more than 55 characters shows its first 50 and ends with `...`. `result_note`, before `result`, gives the length of the whole result and names what was shortened. No tool or screen shows a longer result whole, and `get_job_status` takes no paging, so a handler keeps the result to what the request named and gives counts beside its lists: numbers are never shortened. A handler records the result before it reports progress, as a progress save writes the result recorded so far.
- A job is visible to the user who ran the tool and, when an approved change started it, to the user who requested the change; approvers of a scope see every job of that scope.
- A job runs outside any request, so it has no signed-in user of its own. `IMcpUserPrincipalFactory.CreateAsync(userId)` gives the principal of the user it runs as, with the roles and permissions a sign-in gives, or null when that user no longer exists or is locked out. For a job that an approved change started, `CreateRequesterAsync(requesterId, approverId)` (`McpUserPrincipalFactoryExtensions`) gives the requester as well, so the job does only what both may do: null when the approver requested the change, and an `McpException` when the requester no longer exists or is locked out.

### Sensitive arguments

Mark the arguments that carry personal data with `[McpSensitive]`, on a tool method parameter or on a property of an argument type, nested types and collections included:

```csharp
public Task<object> UpdateContact(string contactId, [McpSensitive] string email, ContactInput contact) { ... }

public class ContactInput
{
    [McpSensitive]
    public string Phone { get; set; }
}
```

Their values are replaced with `***` in the audit log, in `get_pending_change` and in the REST API. A property is found under the name the serializer gives it (`[JsonPropertyName]`), and a property of the values of a dictionary with string keys is found under every key. A change waiting for approval keeps the values, because the tool needs them when the change is approved; they are replaced in the store as soon as the change is approved, and the approved change runs from the values in memory. The dry-run preview and the result of a tool are stored and shown as the tool returns them, and the result of a job as its handler records it, so none of them may hold sensitive values.

### Where to put the MCP code of a module

Keep everything a module exposes through MCP in a project of its own, `VirtoCommerce.<Module>.MCP`, next to `Core`, `Data` and `Web`. The MCP surface of the module is then visible at a glance, and only this project depends on the MCP SDK.

```
src/
  VirtoCommerce.Marketing.Core/
  VirtoCommerce.Marketing.Data/
  VirtoCommerce.Marketing.MCP/      tools, prompts, resources; references VirtoCommerce.MCP.Core
    McpAssemblyMarker.cs            an empty class: AddMcpCapabilities<McpAssemblyMarker>() finds the project by it
    Tools/PromotionTools.cs
  VirtoCommerce.Marketing.Web/      Module.cs references the MCP project
```

- Tools stay thin: they validate arguments and call the module's services, which keep the business logic. A service replaced through DI changes the tool too.
- Register the project with one line in `Module.Initialize`: `serviceCollection.AddMcpCapabilities<McpAssemblyMarker>()` registers its tools, prompts and resources.
- Declare the dependency on `VirtoCommerce.MCP` in `module.manifest`.

## Package a connector for a solution

A system integrator ships "Virto Commerce for Contoso" to a client's Claude organization as a connector, so the client's people click **Connect** and sign in, with no setup of their own:

1. **Toolset.** Put the solution's tools, prompts and resources in a `VirtoCommerce.<Solution>.MCP` project (see [Add tools to a scope](#add-tools-to-a-scope)), protected by the client's roles; extend the standard toolsets as described in [How to extend](#how-to-extend).
1. **Name and instructions.** Register the `admin` scope again with the solution's title and instructions; Claude shows them as the server's name and reads the instructions before using the tools:

    ```csharp
    serviceCollection.AddMcpScope(new McpScope
    {
        Name = McpScopes.Admin,
        Title = "Contoso Commerce",
        Instructions = "Contoso sells office supplies in three stores. Prices are in USD. Always run a dry run first...",
        RequireAuthenticatedUser = true,
        ApprovalPermission = ModuleConstants.Security.Permissions.Approve,
    });
    ```

1. **Address.** Serve the endpoint on a public HTTPS host, for example `https://virtostart-demo-admin.govirto.com/admin/mcp`, or give it a host of its own with `MCP:Scopes:admin:Hosts` (`https://mcp.contoso.com/mcp`), and add it to `Authorization:Resources`.
1. **Roles.** Grant the client's people the permissions of their tools, limited to their stores; approvers get `mcp:approve`.
1. **Claude organization.** An owner of the client's Claude Team or Enterprise organization adds a custom connector for everyone, with the URL alone (organization settings, connectors; the exact menu names change, check the current Claude documentation). Each person then connects once and signs in with their Virto account.
1. **Routines.** Each person keeps their own routines in Claude, for example as skills. The solution's documentation gives one example routine per role to copy and adapt, and the organization can share the routines it agrees on as Claude skills.
1. **Operations.** The client's administrators use the back office: approvals, the audit log, tool switches and connected agents.

A listing in Claude's public connector directory is for a product every Virto Commerce customer could use, and goes through Anthropic's review; a client's own solution stays a custom connector of that client's organization. Claude identifies itself with a client ID metadata document, so no OAuth client is registered for it; to let only Claude register itself, set `Authorization:ClientRegistration:ClientIdMetadataDocuments:AllowedHosts` to `claude.ai`.

## How to extend

### Extend another module's toolset without changing it

A partner project changes the behaviour of a module's tools with the platform's usual extension points, in a module of its own that depends on the extended one:

| Need | Extension point |
| --- | --- |
| A new field on a model | `AbstractTypeFactory<T>.OverrideType<T, TDerived>()` |
| Company rules in existing tools | Register a derived service in place of the original one; the tools resolve it from DI |
| New tools, prompts and resources next to the existing ones | `AddMcpCapabilities<McpAssemblyMarker>()` with the same `[McpScope]` |
| Settings of the extension | Options bound from configuration |
| A tool that must not be used | **Agent tools** or `MCP.Tools.Disabled` |
| Another implementation of a tool | `ConfigureMcpScope(scope, s => s.ReplaceTool<TToolType>(name))` |
| A tool the solution does not serve at all | `ConfigureMcpScope(scope, s => s.RemoveTool(name))` |

- Declare the extended module as a dependency in `module.manifest`, so the platform initializes your module after it and your registrations win.
- A tool name is unique in a scope. Change the behaviour of an existing tool through the services it uses when they are open for it; otherwise replace the tool:

```csharp
// In the module that depends on UCP
serviceCollection.ConfigureMcpScope("ucp", scope => scope
    .ReplaceTool<MyProductTools>("search_products") // MyProductTools has [McpScope("ucp")] and a tool named search_products
    .RemoveTool("list_regions"));
```

`ReplaceTool` registers the tools of the type and serves the last registration of the name in that scope instead of the first; other scopes keep the original. `RemoveTool` stops serving the tool in that scope only. Without them, a second tool of the same name is not served, and the module logs an error at startup.
- To be extensible this way, a module creates its models with `AbstractTypeFactory`, registers its services in DI, and makes their methods `virtual`.

The [extension sample](samples/VirtoCommerce.MCP.MarketingExtensionSample/README.md) applies the model, service and new-tool rows to the marketing sample, with unit tests; `ReplaceTool` and `RemoveTool` are shown in the snippet above.

### Replace the MCP infrastructure

A module outside this repository references `VirtoCommerce.MCP.Core` only, so the behaviour of this module is replaced through the contracts there:

- `IMcpPublicOriginResolver` decides the public origin of a scope, for example from a store URL instead of configuration. For one scope, declare it with the scope (`WithPublicOriginResolver<T>()`, see [Add a scope](#add-a-scope)); replacing the registration changes it for every scope.
- `IMcpOriginValidator` decides which browser origins may call a scope (see [Browser origins](#browser-origins)). For one scope, declare it with the scope (`WithOriginValidator<T>()`).
- `McpChallengeWriter` writes the HTTP 401 and 403 responses of the MCP endpoints; a module with an error format of its own replaces the bodies and keeps the status codes and the `WWW-Authenticate` header. For one scope, declare it with the scope (`WithChallengeWriter<T>()`).
- `IMcpSessionService` is for tools: it tells whether the user's token is still active and signs the user out.
- `IMcpTokenValidator` holds the rules an MCP access token must meet: OpenIddict's bearer token only, issued for the resource, to a client, for a user, and active in the token store. The MCP endpoints use it, and so can another endpoint that accepts the same tokens, such as UCP's REST API.
- `IMcpToolAvailabilityService` decides the tool switches. Its context carries the scope, the tool, the user and the request, so a replacement can switch a tool off for one store, organization or user; the default reads `MCP.Tools.Disabled` per scope. The user is the one the call runs for: the caller of a tool; at the approval of a pending change, the approver and then the requester; for a queued job, the user it runs as and the requester of the change that started it, without a request.
- `IMcpCallToolFilter` adds a step to the tool calls of a scope (`WithCallToolFilter<T>()` or `AddMcpCallToolFilter<T>(scope)`).
- `IMcpJobDispatcher` starts and tracks the jobs of bulk tools.
- `IMcpUserPrincipalFactory` gives the principal of another user, as a sign-in gives it: the requester of a pending change when it is approved, and the users of a job.
- `IMcpPageSizeResolver` decides how many rows a list tool returns.
- `IMcpApprovalService` implements the pending change lifecycle; `McpApprovalService` has virtual methods for the self-approval and expiration rules, and `CanReviewAsync` for which changes an approver may review.
- `IMcpCleanupService` decides what the cleanup deletes.

The classes of `VirtoCommerce.MCP.Web` (`McpCallToolFilter`, `McpPendingChangeExecutor`, `McpPendingChangeReviewService`, `McpAuditWriter`, `McpToolAuthorizationService`, `McpJsonShortener`) are not in a package; their virtual methods are for this repository's own modules and tests. A solution replaces how the approval tools shorten arguments, and `get_job_status` a job's result, through `IMcpJsonShortener` (MCP.Core).

## Components

### Projects

| Project | Layer | Purpose |
| --- | --- | --- |
| `VirtoCommerce.MCP.Core` | Core | Models, service interfaces, attributes (`[McpScope]`, `[McpPermission]`, `[McpAnyUser]`, `[McpRequiresApproval]`, `[McpRequiresConfirmation]`, `[McpRequiresUser]`, `[McpSensitive]`, `[McpApprovalTool]`, `[McpApproverOnly]`, `[McpRequiresBackgroundJobs]`), the roles modules declare for Agent setup (`McpRole`, `McpRoleAddition`, `IMcpRoleSource`, `McpRoleAssembler`), registration extensions, diagnostics. The only package a module with tools references. |
| `VirtoCommerce.MCP.Data` | Data | Approval, audit and job services, EF Core repository, cleanup |
| `VirtoCommerce.MCP.Data.SqlServer` | Data | SQL Server migrations |
| `VirtoCommerce.MCP.Data.MySql` | Data | MySQL migrations |
| `VirtoCommerce.MCP.Data.PostgreSql` | Data | PostgreSQL migrations |
| `VirtoCommerce.MCP.Web` | Web | MCP endpoints, authentication middleware, execution pipeline, review, job and settings tools, REST API, module bootstrapping; the Admin Shell plugin in `vue/` |
| `VirtoCommerce.MCP.Tests` | Tests | Unit and endpoint tests |

### Key Services

| Service | Interface | Responsibility |
| --- | --- | --- |
| `McpScopeRegistry` | `IMcpScopeRegistry` | Scopes registered by modules and configuration; finds the scope of a request by path or host |
| `McpCallToolFilter` | | The execution pipeline of every `tools/call`: switches, permissions, arguments (unknown and missing ones refused), approval, audit, telemetry |
| `McpApprovalService` | `IMcpApprovalService` | Pending change lifecycle: submit, approve, complete, reject, expire |
| `McpPendingChangeExecutor` | | Runs an approved change as the approver, in an MCP session or from the back office |
| `McpPendingChangeReviewService` | | Back-office review with the same rules as the review tools |
| `McpAuditWriter` | | Audit entries with masked arguments |
| `McpJobDispatcher` | `IMcpJobDispatcher` | Background jobs of bulk tools and their tracking |
| `McpJsonShortener` | `IMcpJsonShortener` | Long JSON in the answers, shortened with a note: the arguments of a pending change in the approval tools, a job's result in `get_job_status` |
| `McpUserPrincipalFactory` | `IMcpUserPrincipalFactory` | The principal of another user, as a sign-in gives it: the requester of a pending change, the users of a job |
| `McpToolAuthorizationService` | | `[Authorize]`, `[McpPermission]` and approver checks |
| `McpToolAvailabilityService` | `IMcpToolAvailabilityService` | Tool switches (`MCP.Tools.Disabled`) |
| `McpTokenValidator` | `IMcpTokenValidator` | The rules an MCP access token must meet |
| `McpToolCatalog` | | The tools each scope serves, after `RemoveTool` and `ReplaceTool` |
| `McpCleanupService` | `IMcpCleanupService` | Retention of audit entries, changes and jobs |
| `McpPublicOriginResolver` | `IMcpPublicOriginResolver` | Public origin and OAuth resource of a scope |
| `McpLinkResolver` | `IMcpLinkResolver` | Links to the screens of the admin UIs: the classic back office, or any admin UI app by its id, wherever the platform serves it; none to the classic back office while the platform's admin UI is switched off (`VirtoCommerce:PlatformUI:Enable`) |
| `McpAdminShellLinks` | | The Admin Shell's address (`IMcpLinkResolver.GetAppLinkAsync`), which the answer to a submitted change gives for **Agent approvals**; none without the Admin Shell. It stays while the platform's admin UI is switched off, as the platform still serves the Admin Shell at `/apps/admin-shell/` |
| `McpSecretSettings` | `IMcpSecretSettings` | The secret rule of every tool that describes settings |
| `McpSettingTexts` | `IMcpSettingTexts` | Settings' titles and descriptions, from the modules' English localization files |
| `McpSetupValues` | `IMcpSetupValues` | How a setup compares a value from a request with a stored one: numbers and booleans by value, two texts exactly |
| `McpAgentTokenClassifier` | | Which tokens are an agent's: an MCP audience, or a client registered for an MCP resource (cached per client) |
| `McpOriginValidator` | `IMcpOriginValidator` | Browser origins allowed to call a scope |
| `McpSessionService` | `IMcpSessionService` | Sign-out, and token validity for tools |
| `McpConnectedAgentService` | | Agents connected to MCP endpoints (OAuth clients with an MCP resource) and their disconnection |
| `McpRoleAssembler` | `IMcpRoleAssembler` | The roles the installed modules declare, with the permissions other modules add to them (`AddMcpRole`, `AddMcpRolePermissions`, `AddMcpRoleSource`) |
| `McpToolListService` | | The tools a user sees in a scope, worked out as `tools/list` works them out, and the switched-off ones apart |
| `McpSetupService` | | Agent setup's answer: the declared roles and the platform's roles that cover them, the agents' OAuth applications per endpoint, the payloads the screen sends to the platform's own endpoints, and the readiness check |
| `McpReadinessCheck` | | Whether the platform is ready for agents: the endpoints and what is missing, as findings; the checks the user may not read are named with the permission they need |
| `McpSettingsService` | | The settings the settings tools describe: the platform's settings with their platform-wide values (Settings V2) and the defaults the configuration sets, titles from the localization files, and the secret rule; the settings the configuration sets are left out |

### REST API

Base route: `api/mcp`

| Method | Endpoint | Permission | Description |
| --- | --- | --- | --- |
| `GET` | `/scopes` | signed in | Scopes, with whether the user approves in each |
| `GET` | `/summary` | signed in | Changes waiting for the user, failed calls of the last day, switched-off tools |
| `POST` | `/pending-changes/search` | approver of the searched scopes | Search submitted changes |
| `GET` | `/pending-changes/{id}` | approver of the change's scope | A change with its arguments, preview and result |
| `POST` | `/pending-changes/{id}/approve` | approver of the change's scope, allowed to run the tool | Approve and run a change; body `{ "comment": "..." }` |
| `POST` | `/pending-changes/{id}/reject` | approver of the change's scope | Reject a change; body `{ "comment": "..." }` |
| `POST` | `/audit/search` | `mcp:audit:read` | Search the audit log, by tool, outcome, scope, user, trace id, pending change or date range |
| `GET` | `/setup` | `mcp:manage` | Agent setup: the declared roles with the platform's roles that cover them, the agents' OAuth applications per endpoint, the tools no declared role opens, and the readiness check. The platform's roles and applications show only with the permission that reads them in Security |
| `GET` | `/tools` | `mcp:manage` | The tools of every scope and whether they are switched on |
| `PUT` | `/tools/availability` | `mcp:manage` | Switch a tool, or a scope with `*`, on or off; body `{ "scopeName", "toolName", "enabled" }` |
| `POST` | `/connected-agents/search` | signed in; everyone's with `mcp:manage` | Agents users signed in to, with their client, how it registered (`registrationType`), endpoint and activity; `keyword` matches the client id, the client name or the user name; `selfRegistered` keeps the agents that registered themselves (`true`) or the ones an administrator registered (`false`) |
| `DELETE` | `/connected-agents/{id}` | the agent's user, or `mcp:manage` | Disconnect an agent: revoke its authorization and tokens |

MCP endpoints: `POST /{scope}/mcp`, `POST /mcp` on a host of a scope, and the protected resource metadata at `GET /.well-known/oauth-protected-resource/{scope}/mcp` and, for a scope host, `GET /.well-known/oauth-protected-resource/mcp`. A `tools/list` request that accepts only `application/json`, as registry crawlers and health checks send, gets a plain JSON answer instead of HTTP 406.

## Samples

| Sample | What it shows |
| --- | --- |
| [Sample module](samples/VirtoCommerce.MCP.SampleModule/README.md) | The smallest module with tools: a permission, approval with a dry run, a sensitive argument |
| [Marketing sample](samples/VirtoCommerce.MCP.MarketingSample/README.md) | A complete toolset for a marketer, in the five layers of [Design a toolset](#design-a-toolset), on realistic mock data |
| [Marketing extension sample](samples/VirtoCommerce.MCP.MarketingExtensionSample/README.md) | A partner module that adds its own rules and tools to the marketing toolset without changing it, with unit tests |

Do not install the samples on a shared or production environment.

## Documentation

* [Samples](samples/README.md): what each sample shows and where to start
* [MCP Sample Module](samples/VirtoCommerce.MCP.SampleModule/README.md): a ten-minute demo; Claude Code signs in to a local platform, calls tools, and a second user approves its change
* [MCP Marketing Sample](samples/VirtoCommerce.MCP.MarketingSample/README.md): a marketer's toolset and a week of work with it
* [Build an MCP toolset for a role](docs/role-toolsets.md): from the person's requests to the tools, safeguards, permissions, an example routine and tests
* [Helpers and tests for MCP toolsets](docs/toolset-helpers.md): `McpPage<T>`, `McpFinding`, `IMcpLinkResolver`, `McpTimeWindow`, the setup shapes (`McpSetupPartPlan` and others), `IMcpSettingTexts`, `IMcpSecretSettings`, and the `VirtoCommerce.MCP.Testing` package: call tools as a user, check the conventions, keep the README on the role
* [UCP module](https://github.com/VirtoCommerce/vc-module-ucp): shopping assistants for buyers, served as the `ucp` scope
* [View on GitHub](https://github.com/VirtoCommerce/vc-module-mcp/)

## References

* [Model Context Protocol specification](https://modelcontextprotocol.io/specification)
* [MCP C# SDK](https://github.com/modelcontextprotocol/csharp-sdk)
* [Deployment](https://docs.virtocommerce.org/platform/developer-guide/Tutorials-and-How-tos/Tutorials/deploy-module-from-source-code/)
* [Installation](https://docs.virtocommerce.org/platform/user-guide/modules-installation/)
* [Home](https://virtocommerce.com)
* [Community](https://www.virtocommerce.org)
* [Download latest release](https://github.com/VirtoCommerce/vc-module-mcp/releases/latest)

## License

Copyright (c) Virto Solutions LTD.  All rights reserved.

Licensed under the Virto Commerce Open Software License (the "License"); you
may not use this file except in compliance with the License. You may
obtain a copy of the License at

<https://virtocommerce.com/open-source-license>

Unless required by applicable law or agreed to in writing, software
distributed under the License is distributed on an "AS IS" BASIS,
WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or
implied.
