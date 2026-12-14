// Statuses of pending changes (McpPendingChangeStatus) and outcomes of tool calls (McpAuditOutcome)
export const CHANGE_STATUSES = ["Pending", "Approved", "Applied", "Failed", "Rejected", "Expired"];
export const OUTCOMES = ["Succeeded", "Failed", "Error", "Forbidden", "PendingApproval", "Declined", "Canceled", "Disabled"];

type Variant = "success" | "warning" | "danger" | "info" | "primary";

export function changeStatusVariant(status?: string): Variant {
  switch (status) {
    case "Pending":
      return "warning";
    case "Applied":
      return "success";
    case "Failed":
      return "danger";
    case "Approved":
      return "primary";
    default:
      return "info";
  }
}

export function outcomeVariant(outcome?: string): Variant {
  switch (outcome) {
    case "Succeeded":
      return "success";
    case "PendingApproval":
      return "warning";
    case "Failed":
    case "Error":
      return "danger";
    case "Forbidden":
    case "Declined":
    case "Canceled":
    case "Disabled":
      return "primary";
    default:
      return "info";
  }
}

export const changeStatusKey = (status?: string) => `MCP.STATUS.${status ?? "Pending"}`;
export const outcomeKey = (outcome?: string) => `MCP.OUTCOME.${outcome ?? "Error"}`;
export const registrationKey = (registrationType: string) => `MCP.AGENTS.REGISTRATIONS.${registrationType.toUpperCase()}`;

// Agent setup: a declared role covered by a platform role (McpSetupRoleStates), or an agent kind's application registered
// for the endpoint (McpSetupAgentClientStates), is done; any other state has something to do. A role has no state when
// the user may not read the platform's roles.
export function roleStateVariant(state?: string): Variant {
  if (!state) return "info";
  return state === "covered" ? "success" : "warning";
}

export function agentClientVariant(state: string): Variant {
  return state === "registered" ? "success" : "warning";
}

// "other-endpoint" -> MCP.SETUP.CLIENT_STATES.OTHER_ENDPOINT
export const agentClientStateKey = (state: string) => `MCP.SETUP.CLIENT_STATES.${state.toUpperCase().replace(/-/g, "_")}`;

// The dry-run preview of an intent-level tool (McpChangePreview): what it does to which object, as a diff.
export interface ChangePreview {
  action?: string;
  object_type?: string;
  object_id?: string;
  object_name?: string;
  changes?: { field: string; from?: unknown; to?: unknown }[];
  warnings?: string[];
  is_error?: boolean;
  message?: unknown;
}

export function parseJson<T>(json?: string): T | undefined {
  if (!json) return undefined;
  try {
    return JSON.parse(json) as T;
  } catch {
    return undefined;
  }
}

// A preview or a result shaped as McpChangePreview, or nothing when the tool returned something else.
export function asChangePreview(json?: string): ChangePreview | undefined {
  const value = parseJson<ChangePreview>(json);
  return value && typeof value === "object" && (Array.isArray(value.changes) || Array.isArray(value.warnings))
    ? value
    : undefined;
}

export function formatValue(value: unknown): string {
  if (value === null || value === undefined || value === "") return "—";
  if (typeof value === "object") return JSON.stringify(value);
  return String(value);
}

// "activate_promotion" -> "Activate promotion", for a tool without a title
export function humanize(name?: string): string {
  if (!name) return "";
  const text = name.replace(/_/g, " ");
  return text.charAt(0).toUpperCase() + text.slice(1);
}

// "Nov 3, 2026, 10:38 AM" in the user's locale and time zone
export function formatDateTime(value?: string): string {
  if (!value) return "—";
  const date = new Date(value);
  return Number.isNaN(date.getTime()) ? value : date.toLocaleString(undefined, { dateStyle: "medium", timeStyle: "short" });
}
