namespace VirtoCommerce.MCP.Web.Models;

// The ids of the readiness check's findings (McpFinding.Id)
public static class McpReadinessFindingIds
{
    public const string NoEndpoint = "no-endpoint";
    public const string EndpointNotTokenResource = "endpoint-not-token-resource";
    public const string NoPublicOrigin = "no-public-origin";
    public const string BackgroundJobsMissing = "background-jobs-missing";
    public const string RoleMissing = "role-missing";
    public const string RoleIncomplete = "role-incomplete";
    public const string RoleNotHeld = "role-not-held";
    public const string NoOAuthApplication = "no-oauth-application";
    public const string NoApprover = "no-approver";
    public const string OneApprover = "one-approver";
    public const string SelfApprovalOn = "self-approval-on";
    public const string ToolsSwitchedOff = "tools-switched-off";
}
