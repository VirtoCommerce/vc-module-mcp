using System;
using System.Linq;
using System.Text.Json;
using ModelContextProtocol;
using VirtoCommerce.MCP.Core;
using VirtoCommerce.MCP.Core.Models;
using VirtoCommerce.Platform.Core.Common;
using Xunit;

namespace VirtoCommerce.MCP.Tests.Helpers;

[Trait("Category", "Unit")]
public class McpFindingTests
{
    private const string Link = "https://admin.example.com/#!/workspace/marketing";

    private static readonly McpFinding[] _findings =
    [
        new() { Id = "a", Severity = McpFindingSeverities.Info },
        new() { Id = "b", Severity = McpFindingSeverities.Critical },
        new() { Id = "c", Severity = McpFindingSeverities.Warning },
        new() { Id = "d", Severity = McpFindingSeverities.Critical },
    ];

    [Fact]
    public void OrderBySeverity_PutsCriticalFirst_AndKeepsTheOrderWithinASeverity()
    {
        Assert.Equal(["b", "d", "c", "a"], _findings.OrderBySeverity().Select(x => x.Id));
    }

    [Fact]
    public void GetHighestSeverity_IsTheMostSevere()
    {
        Assert.Equal(McpFindingSeverities.Critical, _findings.GetHighestSeverity());
        Assert.Null(Array.Empty<McpFinding>().GetHighestSeverity());
    }

    [Fact]
    public void CountBySeverity_CountsOneSeverity()
    {
        Assert.Equal(2, _findings.CountBySeverity(McpFindingSeverities.Critical));
    }

    [Fact]
    public void GetRank_PutsAnUnknownSeverityLast()
    {
        Assert.True(McpFindingSeverities.GetRank("severe") > McpFindingSeverities.GetRank(McpFindingSeverities.Info));
    }

    // Why and Screen are optional: the answers of a toolset that does not set them stay as they were.
    [Fact]
    public void Serialize_LeavesWhyAndScreenOut_WhenTheyAreNotSet()
    {
        var json = JsonSerializer.Serialize(new McpFinding { Id = "a", Severity = McpFindingSeverities.Info }, McpSerialization.Options);

        Assert.DoesNotContain("\"why\"", json);
        Assert.DoesNotContain("\"screen\"", json);
    }

    [Fact]
    public void Serialize_WritesWhyAndScreen_WhenTheyAreSet()
    {
        var finding = new McpFinding { Id = "a", Why = "Customers cannot pay.", Screen = "Stores > EU store > Payment methods" };

        using var document = JsonDocument.Parse(JsonSerializer.Serialize(finding, McpSerialization.Options));

        Assert.Equal("Customers cannot pay.", document.RootElement.GetProperty("why").GetString());
        Assert.Equal("Stores > EU store > Payment methods", document.RootElement.GetProperty("screen").GetString());
    }

    // ManualOnly is written only when it is true, so the answers of other toolsets stay as they were.
    [Fact]
    public void Serialize_WritesManualOnly_OnlyWhenItIsTrue()
    {
        var unset = JsonSerializer.Serialize(new McpFinding { Id = "a" }, McpSerialization.Options);
        using var document = JsonDocument.Parse(JsonSerializer.Serialize(new McpFinding { Id = "a", ManualOnly = true }, McpSerialization.Options));

        Assert.DoesNotContain("manual_only", unset);
        Assert.True(document.RootElement.GetProperty("manual_only").GetBoolean());
    }

    // Every field of the finding reaches the copy, so a field McpFinding gains is not left behind; the fields the row adds
    // keep their defaults.
    [Fact]
    public void CopyAs_CopiesEveryFieldOfTheFinding_IntoTheRow()
    {
        var finding = new McpFinding();
        var properties = typeof(McpFinding).GetProperties().Where(x => x.CanWrite).ToList();
        foreach (var property in properties)
        {
            property.SetValue(finding, property.PropertyType == typeof(bool) ? true : $"{property.Name} value");
        }

        var row = finding.CopyAs<RowFinding>();

        Assert.All(properties, property => Assert.Equal(property.GetValue(finding), property.GetValue(row)));
        Assert.Null(row.Sku);
    }

    // The row is created through AbstractTypeFactory, so the type a solution puts in place of the row is the one created.
    [Fact]
    public void CopyAs_CreatesTheTypeThatOverridesTheRow()
    {
        AbstractTypeFactory<OverriddenRowFinding>.OverrideType<OverriddenRowFinding, SolutionRowFinding>();

        var row = new McpFinding { Id = "a" }.CopyAs<OverriddenRowFinding>();

        Assert.Equal("a", Assert.IsType<SolutionRowFinding>(row).Id);
    }

    // The fix as the tools answer it: the finding's own fix, the tool's sentence, then the screen with its link. A finding
    // only a person can fix names no tool.
    [Theory]
    [InlineData(false, "Fill it. Tool: pause_promotion. Back office: Marketing > Promotions (" + Link + ").")]
    [InlineData(true, "Fill it. Back office: Marketing > Promotions (" + Link + ").")]
    public void GetFix_NamesTheTool_UnlessOnlyAPersonCanFixTheFinding(bool manualOnly, string expected)
    {
        var finding = new McpFinding { Fix = "Fill it.", Screen = "Marketing > Promotions", ManualOnly = manualOnly };

        Assert.Equal(expected, finding.GetFix("Tool: pause_promotion.", Link));
    }

    // What is missing is left out: the finding's own fix, the tool, the screen, or its link.
    [Theory]
    [InlineData(null, "Tool: pause_promotion.", "Marketing > Promotions", Link, "Tool: pause_promotion. Back office: Marketing > Promotions (" + Link + ").")]
    [InlineData("Fill it.", null, "Marketing > Promotions", Link, "Fill it. Back office: Marketing > Promotions (" + Link + ").")]
    [InlineData("Fill it.", "Tool: pause_promotion.", null, Link, "Fill it. Tool: pause_promotion.")]
    [InlineData("Fill it.", null, "Marketing > Promotions", null, "Fill it. Back office: Marketing > Promotions.")]
    [InlineData(null, null, null, Link, "")]
    public void GetFix_LeavesOutWhatIsMissing(string fix, string toolFix, string screen, string link, string expected)
    {
        var finding = new McpFinding { Fix = fix, Screen = screen };

        Assert.Equal(expected, finding.GetFix(toolFix, link));
    }

    // A module's row: the finding and a field of its own.
    private sealed class RowFinding : McpFinding
    {
        public string Sku { get; set; }
    }

    private class OverriddenRowFinding : McpFinding;

    private sealed class SolutionRowFinding : OverriddenRowFinding;
}

[Trait("Category", "Unit")]
public class McpTimeWindowTests
{
    private static readonly DateTime _now = new(2026, 11, 12, 10, 0, 0, DateTimeKind.Utc);

    private readonly FixedTime _time = new(_now);

    [Fact]
    public void LastHours_DefaultsWhenTheAgentGivesNothing()
    {
        var window = McpTimeWindow.LastHours(null, _time);

        Assert.Equal(_now.AddHours(-24), window.From);
        Assert.Equal(_now, window.To);
        Assert.Equal(24, window.Hours);
        Assert.False(window.WasCapped);
    }

    [Fact]
    public void LastHours_IsCapped_AndSaysSo()
    {
        var window = McpTimeWindow.LastHours(10_000, _time, maxHours: 72);

        Assert.Equal(72, window.Hours);
        Assert.True(window.WasCapped);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-3)]
    public void LastHours_RefusesLessThanOne_WithAMessageTheAgentCanPassOn(int hours)
    {
        var exception = Assert.Throws<McpException>(() => McpTimeWindow.LastHours(hours, _time));

        Assert.Contains("'hours' must be at least 1", exception.Message);
    }

    [Fact]
    public void LastDays_CountsDays()
    {
        Assert.Equal(_now.AddDays(-30), McpTimeWindow.LastDays(30, _time).From);
    }

    [Fact]
    public void Since_StartsAtTheMoment()
    {
        var window = McpTimeWindow.Since(_now.AddHours(-5), _time, TimeSpan.FromDays(1), TimeSpan.FromDays(7));

        Assert.Equal(5, window.Hours);
        Assert.False(window.WasCapped);
    }

    [Fact]
    public void Since_ReadsAMomentWithoutAKindAsUtc()
    {
        var unspecified = DateTime.SpecifyKind(_now.AddHours(-2), DateTimeKind.Unspecified);

        var window = McpTimeWindow.Since(unspecified, _time, TimeSpan.FromDays(1), TimeSpan.FromDays(7));

        Assert.Equal(_now.AddHours(-2), window.From);
        Assert.Equal(DateTimeKind.Utc, window.From.Kind);
    }

    [Fact]
    public void Since_IsCappedAtTheMaximum()
    {
        var window = McpTimeWindow.Since(_now.AddYears(-1), _time, TimeSpan.FromDays(1), TimeSpan.FromDays(7));

        Assert.Equal(_now.AddDays(-7), window.From);
        Assert.True(window.WasCapped);
    }

    [Fact]
    public void Since_DefaultsWithoutAMoment()
    {
        Assert.Equal(_now.AddDays(-1), McpTimeWindow.Since(null, _time, TimeSpan.FromDays(1), TimeSpan.FromDays(7)).From);
    }

    [Fact]
    public void Since_RefusesTheFuture()
    {
        Assert.Throws<McpException>(() => McpTimeWindow.Since(_now.AddHours(1), _time, TimeSpan.FromDays(1), TimeSpan.FromDays(7)));
    }

    [Fact]
    public void Contains_IncludesBothEnds()
    {
        var window = McpTimeWindow.LastHours(1, _time);

        Assert.True(window.Contains(_now));
        Assert.True(window.Contains(_now.AddHours(-1)));
        Assert.False(window.Contains(_now.AddHours(-2)));
    }

    private sealed class FixedTime(DateTime now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(now);
    }
}
