namespace VirtoCommerce.MCP.Web.Models;

// What the user may do with the platform's own endpoints, as Security grants it.
public class McpSetupRights
{
    // platform:security:read: the platform's roles and who holds them
    public bool CanReadRoles { get; set; }

    // platform:security:roles:create
    public bool CanCreateRoles { get; set; }

    // platform:security:roles:update
    public bool CanUpdateRoles { get; set; }

    // platform:security:roles:delete
    public bool CanDeleteRoles { get; set; }

    // platform:security:oauth_applications:read
    public bool CanReadApplications { get; set; }

    // platform:security:oauth_applications:create and :update: a new application
    public bool CanRegisterApplications { get; set; }

    // platform:security:oauth_applications:update: an endpoint added to an application
    public bool CanUpdateApplications { get; set; }

    // platform:security:oauth_applications:delete
    public bool CanDeleteApplications { get; set; }
}
