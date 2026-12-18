using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using VirtoCommerce.MCP.Web.Models;
using VirtoCommerce.MCP.Web.Services;
using Permissions = VirtoCommerce.MCP.Core.ModuleConstants.Security.Permissions;

namespace VirtoCommerce.MCP.Web.Controllers.Api;

// Agent setup (Configuration → AI agents (MCP) → Agent setup). It only reads: the screen sends the roles and the OAuth
// applications it gets here to the platform's own endpoints, which check the user's rights in Security.
[Authorize(Permissions.Manage)]
[Route("api/mcp/setup")]
public class McpSetupController(McpSetupService setupService) : Controller
{
    /// <summary>
    /// The roles the installed modules declare with the platform's roles that cover them, the agents' OAuth applications
    /// per endpoint, and the tools no declared role opens.
    /// </summary>
    [HttpGet]
    public async Task<ActionResult<McpSetup>> GetSetup()
    {
        return Ok(await setupService.GetSetupAsync(User, HttpContext, HttpContext.RequestAborted));
    }
}
