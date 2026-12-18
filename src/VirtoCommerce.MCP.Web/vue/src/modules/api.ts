// Same-origin client of the MCP module's back-office API (api/mcp), typed after the C# models in
// VirtoCommerce.MCP.Core/Models and VirtoCommerce.MCP.Web/Models, and of the platform endpoints Agent setup saves and
// deletes with.

export interface SearchResult<T> {
  results?: T[];
  totalCount?: number;
}

export interface McpScopeInfo {
  name: string;
  title?: string;
  path?: string;
  supportsApproval?: boolean;
  approvalPermission?: string;
  isApprover?: boolean;
  isDisabled?: boolean;
}

export interface McpSummary {
  pendingChangeCount: number;
  failedCallCount: number;
  disabledToolCount: number;
  since?: string;
}

export interface McpPendingChange {
  id: string;
  scopeName?: string;
  toolName?: string;
  arguments?: string;
  status?: string;
  requestedByUserId?: string;
  requestedByUserName?: string;
  reviewedByUserName?: string;
  reviewedDate?: string;
  reviewComment?: string;
  createdDate?: string;
  expirationDate?: string;
}

export interface McpPendingChangeDetails {
  change: McpPendingChange;
  status: string;
  argumentsJson?: string;
  previewJson?: string;
  resultJson?: string;
  canReview: boolean;
  cannotApproveReason?: string;
}

export interface McpAuditEntry {
  id: string;
  createdDate?: string;
  scopeName?: string;
  toolName?: string;
  userId?: string;
  userName?: string;
  clientId?: string;
  arguments?: string;
  outcome?: string;
  errorMessage?: string;
  durationMs?: number;
  pendingChangeId?: string;
  traceId?: string;
}

export interface McpToolInfo {
  scopeName: string;
  name: string;
  title?: string;
  description?: string;
  readOnly?: boolean;
  destructive?: boolean;
  requiresApproval?: boolean;
  isEnabled: boolean;
  disabledBy?: "Tool" | "Scope";
}

export interface McpConnectedAgent {
  id: string;
  clientId?: string;
  clientName?: string;
  registrationType?: "client_id_metadata_document" | "dynamic_registration";
  userId?: string;
  userName?: string;
  resources?: string[];
  connectedDate?: string;
  lastUsedDate?: string;
  activeSessionCount: number;
}

// Agent setup (McpSetupModels.cs). The platform leaves nulls out of its JSON, so a value the API gives as null is
// undefined here.
export interface McpSetupRights {
  canReadRoles: boolean;
  canCreateRoles: boolean;
  canUpdateRoles: boolean;
  /** platform:security:roles:delete */
  canDeleteRoles: boolean;
  canReadApplications: boolean;
  /** platform:security:oauth_applications:create and :update: a new application */
  canRegisterApplications: boolean;
  /** platform:security:oauth_applications:update: an endpoint added to an application */
  canUpdateApplications: boolean;
  /** platform:security:oauth_applications:delete */
  canDeleteApplications: boolean;
}

export interface McpSetupRolePermission {
  name: string;
  /** The module that adds it; none for a permission of the platform itself */
  moduleId?: string;
  reason?: string;
  canBeLimited: boolean;
  isKnown: boolean;
}

export interface McpSetupPlatformRole {
  id: string;
  name: string;
  covers: boolean;
  holderCount: number;
  otherPermissionCount: number;
  limitedPermissions: string[];
  missingPermissions: string[];
  /** For a role that lacks permissions: the role to send to PUT api/platform/security/roles */
  updatePayload?: PlatformRole;
}

export interface McpSetupRole {
  id: string;
  name: string;
  description?: string;
  moduleId?: string;
  scopeName?: string;
  /** None when the user may not read the platform's roles */
  state?: "covered" | "incomplete" | "missing";
  /** The role holds its scope's approval permission: its people approve the changes of the scope */
  isApprover: boolean;
  permissions: McpSetupRolePermission[];
  tools: string[];
  switchedOffTools: string[];
  platformRoles: McpSetupPlatformRole[];
  /** The role to send to PUT api/platform/security/roles to create it; none when a platform role covers it or was made for it */
  createPayload?: PlatformRole;
}

export interface McpSetupEndpoint {
  title?: string;
  url: string;
  /** The name of the endpoint's server in an agent, as How to connect gives it: each endpoint has its own */
  serverName: string;
}

/** An OAuth application of a kind of agent, as stored */
export interface McpSetupAgentApplication {
  clientId: string;
  displayName?: string;
  /** The addresses it may get tokens for: MCP endpoints of this platform, or of others */
  resources: string[];
}

/** A step of How to connect (McpAgentConnectStep in MCP.Core) */
export interface McpAgentConnectStep {
  /** A translation key of the screen, or plain text in which {url}, {clientId} and {redirectUris} are filled in */
  text: string;
  /** A command or a file to copy, in which {url}, {clientId}, {callbackPort} and {server} are filled in */
  code?: string;
}

/** A kind of agent at an MCP endpoint */
export interface McpSetupAgentClient {
  presetId: string;
  title?: string;
  redirectUris: string[];
  /** How to connect the agent: the kind's steps, none for a kind that brings no steps */
  connectSteps: McpAgentConnectStep[];
  endpoint: McpSetupEndpoint;
  state: "registered" | "other-endpoint" | "not-registered";
  /** The applications that list the endpoint (registered), or the ones the endpoint can be added to (other-endpoint) */
  applications: McpSetupAgentApplication[];
  /** The client id the agent enters; none until the agent kind is registered */
  clientId?: string;
  /** The application to send to POST api/platform/oauthapps; none when registered */
  payload?: OAuthApplication;
}

export interface McpSetupScopeTools {
  scopeName: string;
  tools: string[];
}

/** One thing an analysis tool found (McpFinding in MCP.Core): the texts are English sentences the server writes */
export interface McpFinding {
  /** The kind of finding, such as "role-missing": several findings can be of one kind */
  id: string;
  severity: "critical" | "warning" | "info";
  /** The finding in one sentence */
  title: string;
  /** Why it matters */
  why?: string;
  /** The figures or the names behind it */
  evidence?: string;
  /** What to do */
  fix?: string;
  /** Where in the back office it is fixed, such as "Security → Users" */
  screen?: string;
  /** Fixed by a person only, never through the tools */
  manualOnly?: boolean;
  category?: string;
  objectType?: string;
  objectId?: string;
  objectName?: string;
}

export interface McpReadinessEndpoint extends McpSetupEndpoint {
  /** Authorization:Resources lists it, so the platform issues tokens for it; a critical finding gives the fix if not */
  isTokenResource: boolean;
}

/** A check the user may not see, with the permission it needs */
export interface McpReadinessNotChecked {
  check: "roles" | "approvers" | "oauth-applications";
  /** What it checks, such as "The declared roles and who holds them" */
  title: string;
  permission: string;
}

/** Whether the platform is ready for agents: the endpoints to hand out, what is missing, and the checks left out */
export interface McpReadiness {
  /** No critical finding among the checks made; warnings and info may remain */
  ready: boolean;
  endpoints: McpReadinessEndpoint[];
  /** Critical first, then warning, then info */
  findings: McpFinding[];
  notChecked: McpReadinessNotChecked[];
}

export interface McpSetup {
  rights: McpSetupRights;
  /** The roles a platform role covers or was made for, then the missing ones; each by name */
  roles: McpSetupRole[];
  /** Per MCP endpoint and kind of agent, by agent and then by endpoint; empty when the user may not read the applications */
  agentClients: McpSetupAgentClient[];
  toolsWithoutRole: McpSetupScopeTools[];
  readiness: McpReadiness;
}

// A role of the platform (Role) and an OAuth application (OpenIddictApplicationDescriptor): Agent setup sends the ones the
// API prepared as they are, so only the fields it reads are typed.
export interface PlatformRole {
  id?: string;
  name: string;
  [field: string]: unknown;
}

export interface OAuthApplication {
  clientId?: string;
  [field: string]: unknown;
}

// What the platform's security endpoints answer, also when they refuse
export interface SecurityResult {
  succeeded: boolean;
  errors?: string[];
}

export interface PendingChangeCriteria {
  scopeNames?: string[];
  statuses?: string[];
  toolName?: string;
  sort?: string;
  skip?: number;
  take?: number;
}

export interface AuditCriteria {
  scopeName?: string;
  toolName?: string;
  outcomes?: string[];
  traceId?: string;
  pendingChangeId?: string;
  startDate?: string;
  endDate?: string;
  sort?: string;
  skip?: number;
  take?: number;
}

export class McpApiError extends Error {
  constructor(
    message: string,
    public readonly status: number,
  ) {
    super(message);
  }
}

async function request<T>(method: string, url: string, body?: unknown, signal?: AbortSignal): Promise<T> {
  const response = await fetch(url, {
    method,
    signal,
    credentials: "same-origin",
    headers: body === undefined ? { Accept: "application/json" } : { "Content-Type": "application/json", Accept: "application/json" },
    body: body === undefined ? undefined : JSON.stringify(body),
  });
  const text = await response.text();
  if (!response.ok) {
    // the review endpoints answer { message } for a refusal the reviewer can act on, the platform's security endpoints
    // { errors }
    let message = text;
    try {
      const refusal = JSON.parse(text) as { message?: string; errors?: unknown };
      message = refusal.message ?? (Array.isArray(refusal.errors) ? refusal.errors.join(" ") : text);
    } catch {
      // not JSON
    }
    throw new McpApiError(message || `${response.status} ${response.statusText}`, response.status);
  }
  return (text ? JSON.parse(text) : undefined) as T;
}

export const mcpApi = {
  getScopes: () => request<McpScopeInfo[]>("GET", "/api/mcp/scopes"),
  getSummary: () => request<McpSummary>("GET", "/api/mcp/summary"),
  searchPendingChanges: (criteria: PendingChangeCriteria) =>
    request<SearchResult<McpPendingChange>>("POST", "/api/mcp/pending-changes/search", criteria),
  getPendingChange: (id: string) => request<McpPendingChangeDetails>("GET", `/api/mcp/pending-changes/${encodeURIComponent(id)}`),
  approve: (id: string, comment?: string) =>
    request<McpPendingChangeDetails>("POST", `/api/mcp/pending-changes/${encodeURIComponent(id)}/approve`, { comment }),
  reject: (id: string, comment?: string) =>
    request<McpPendingChangeDetails>("POST", `/api/mcp/pending-changes/${encodeURIComponent(id)}/reject`, { comment }),
  searchAudit: (criteria: AuditCriteria) => request<SearchResult<McpAuditEntry>>("POST", "/api/mcp/audit/search", criteria),
  getTools: () => request<McpToolInfo[]>("GET", "/api/mcp/tools"),
  setToolEnabled: (scopeName: string, toolName: string, enabled: boolean) =>
    request<McpToolInfo[]>("PUT", "/api/mcp/tools/availability", { scopeName, toolName, enabled }),
  searchConnectedAgents: (
    criteria: { userId?: string; clientId?: string; selfRegistered?: boolean; keyword?: string; skip?: number; take?: number },
    signal?: AbortSignal,
  ) => request<SearchResult<McpConnectedAgent>>("POST", "/api/mcp/connected-agents/search", criteria, signal),
  disconnectAgent: (id: string) => request<void>("DELETE", `/api/mcp/connected-agents/${encodeURIComponent(id)}`),
  getSetup: () => request<McpSetup>("GET", "/api/mcp/setup"),
};

// The platform's own endpoints Agent setup saves and deletes with: they check the user's rights in Security. Saving a role
// answers 200 with succeeded false when the platform refuses it, such as a taken name. The deletes answer without a body.
export const platformApi = {
  saveRole: (role: PlatformRole) => request<SecurityResult>("PUT", "/api/platform/security/roles", role),
  deleteRole: (id: string) => request<void>("DELETE", `/api/platform/security/roles?ids=${encodeURIComponent(id)}`),
  saveApplication: (application: OAuthApplication) => request<OAuthApplication>("POST", "/api/platform/oauthapps", application),
  deleteApplication: (clientId: string) =>
    request<void>("DELETE", `/api/platform/oauthapps?clientIds=${encodeURIComponent(clientId)}`),
};
