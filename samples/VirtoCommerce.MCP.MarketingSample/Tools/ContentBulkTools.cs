using System.ComponentModel;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using VirtoCommerce.MCP.Core;
using VirtoCommerce.MCP.Core.Attributes;
using VirtoCommerce.MCP.Core.Models;
using VirtoCommerce.MCP.Core.Services;
using VirtoCommerce.MCP.MarketingSample.Data;
using VirtoCommerce.MCP.MarketingSample.Jobs;
using VirtoCommerce.MCP.MarketingSample.Services;

namespace VirtoCommerce.MCP.MarketingSample.Tools;

// Content, bulk: copy publications to another store by a background job through IMcpJobDispatcher, and return a job
// handle with the plan. Bulk tools live in a class of their own, marked [McpRequiresBackgroundJobs], so Agent setup can
// tell an administrator when the platform cannot run their jobs.
[McpServerToolType]
[McpScope(McpScopes.Admin)]
[McpRequiresBackgroundJobs]
public class ContentBulkTools(
    ContentDemoStore content,
    MarketingDemoStore marketing,
    IMcpJobDispatcher jobDispatcher)
{
    [McpServerTool(Name = "clone_content_campaign", ReadOnly = false, Destructive = false, Idempotent = false)]
    [McpPermission(MarketingSampleConstants.ContentUpdatePermission)]
    [Description("Copy publications to another store, shifted in time, matching placeholders by name: 'the same Black Friday banners " +
        "for the Fashion store, a week later'. Runs as a background job; call it with dryRun first to see what maps where.")]
    public async Task<object> CloneContentCampaign(
        RequestContext<CallToolRequestParams> context,
        [Description("Publication ids to copy.")] string[] publication_ids,
        [Description("Store to copy to.")] string target_store_id,
        [Description("Days to move the dates by. Defaults to 0.")] int shift_days = 0,
        bool dryRun = false)
    {
        var target = GetStore(context.User, MarketingSampleConstants.ContentUpdatePermission, target_store_id);
        var plan = (publication_ids ?? [])
            .Select(id => GetReadablePublication(context.User, id))
            .Select(x => new
            {
                publication_id = x.Id,
                item = content.GetItem(x.ItemId)?.Name,
                placeholder = x.Placeholder,
                copied = content.GetPlaceholder(target.Id, x.Placeholder) != null,
                note = content.GetPlaceholder(target.Id, x.Placeholder) == null ? $"store {target.Id} has no placeholder '{x.Placeholder}'; skipped" : $"{x.StartDate.AddDays(shift_days):yyyy-MM-dd} to {x.EndDate.AddDays(shift_days):yyyy-MM-dd}",
            })
            .ToList();

        if (plan.Count == 0)
        {
            throw new McpException("Pass at least one publication id.");
        }

        if (dryRun)
        {
            return new { dry_run = true, target_store_id = target.Id, shift_days, publications = plan };
        }

        return await jobDispatcher.EnqueueAsync<CloneContentCampaignJob>(context,
            new CloneContentCampaignPayload { PublicationIds = publication_ids, TargetStoreId = target.Id, ShiftDays = shift_days },
            new McpJobRequest { Title = $"Copy {plan.Count(x => x.copied)} publications to {target.Id}", TotalCount = plan.Count, Preview = plan });
    }

    // A store the permission covers for the user
    private DemoStore GetStore(ClaimsPrincipal user, string permission, string storeId)
    {
        var store = marketing.GetStore(storeId) ?? throw new McpException($"Store '{storeId}' was not found. Stores: {string.Join(", ", marketing.GetStores().Select(x => x.Id))}.");
        MarketingAccess.EnsureAllowed(user, permission, store.Id);

        return store;
    }

    // A publication of a store the user may read content in
    private DemoPublication GetReadablePublication(ClaimsPrincipal user, string publicationId)
    {
        var publication = content.GetPublication(publicationId) ?? throw new McpException($"Publication '{publicationId}' was not found.");
        MarketingAccess.EnsureAllowed(user, MarketingSampleConstants.ContentReadPermission, publication.StoreId);

        return publication;
    }
}
