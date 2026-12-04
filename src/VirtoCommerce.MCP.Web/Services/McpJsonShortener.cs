using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json.Nodes;
using VirtoCommerce.MCP.Core;
using VirtoCommerce.MCP.Core.Extensions;
using VirtoCommerce.MCP.Core.Models;
using VirtoCommerce.MCP.Core.Services;

namespace VirtoCommerce.MCP.Web.Services;

// Limit is no hard cap: an object is never cut, so a wide one can stay longer. Not in a package (MCP.Web), its members
// are virtual for this repository's modules and tests; a solution replaces IMcpJsonShortener.
public class McpJsonShortener(TimeProvider timeProvider) : IMcpJsonShortener
{
    public const int MaxLength = 16 * 1024;

    private const int ListItemsDivisor = 2;

    private const string ArgumentsName = "arguments";
    private const string ResultName = "result";

    protected virtual int Limit => MaxLength;

    protected virtual int MaxTextLength => McpShorteningExtensions.MaxTextLength;

    protected virtual int MaxListItems => McpShorteningExtensions.MaxListItems;

    public virtual (JsonNode Arguments, string Note) ShortenArguments(McpPendingChange change, bool isApprover)
    {
        var (arguments, length, shortened) = Shorten(McpToolResultJson.Parse(change.GetMaskedArguments()), ArgumentsName);

        if (shortened == null)
        {
            return (arguments, null);
        }

        return (arguments, $"{GetNote(ArgumentsName, isPlural: true, length, shortened)} {GetWholeArgumentsSentence(change, isApprover)}");
    }

    // The note does not say where the result is whole: no tool or screen shows a job's whole result.
    public virtual (JsonNode Result, string Note) ShortenResult(McpJob job)
    {
        var (result, length, shortened) = Shorten(McpToolResultJson.Parse(job.Result), ResultName);

        return (result, shortened == null ? null : GetNote(ResultName, isPlural: false, length, shortened));
    }

    // name: the path of a list at the top; the members of an object at the top go by their own names.
    protected virtual (JsonNode Value, int Length, ShortenedParts Shortened) Shorten(JsonNode value, string name)
    {
        var length = Measure(value);

        if (length <= Limit)
        {
            return (value, length, null);
        }

        for (var listItems = MaxListItems; ; listItems /= ListItemsDivisor)
        {
            var shortened = new ShortenedParts { ListItems = listItems };
            var shown = ShortenValue(value.DeepClone(), value is JsonObject ? null : name, shortened);

            if (listItems <= 1 || Measure(shown) <= Limit)
            {
                return (shown, length, shortened.Lists.Count == 0 && !shortened.HasTexts ? null : shortened);
            }
        }
    }

    // The value to show: a new node when it was shortened, else the same node, whose contents may have been.
    protected virtual JsonNode ShortenValue(JsonNode value, string path, ShortenedParts shortened)
    {
        switch (value)
        {
            case JsonObject members:
                ShortenMembers(members, path, shortened);
                return members;

            case JsonArray list:
                var items = list.ShortenList(shortened.ListItems);
                var itemPath = $"{path}[]";
                if (items.Count == list.Count)
                {
                    for (var i = 0; i < list.Count; i++)
                    {
                        Replace(list, i, ShortenValue(list[i], itemPath, shortened));
                    }

                    return list;
                }

                if (!shortened.Lists.Contains(path))
                {
                    shortened.Lists.Add(path);
                }

                return new JsonObject
                {
                    ["truncated"] = true,
                    ["length"] = Measure(list),
                    ["items"] = list.Count,
                    ["first"] = new JsonArray(items.Select(x => ShortenValue(x?.DeepClone(), itemPath, shortened)).ToArray()),
                };

            case JsonValue text when text.TryGetValue<string>(out var textValue):
                var shownText = textValue.ShortenText(MaxTextLength);
                if (shownText == textValue)
                {
                    return text;
                }

                shortened.HasTexts = true;
                return JsonValue.Create(shownText);

            default:
                return value;
        }
    }

    protected virtual void ShortenMembers(JsonObject members, string path, ShortenedParts shortened)
    {
        foreach (var name in members.Select(x => x.Key).ToList())
        {
            var value = members[name];
            var shown = ShortenValue(value, path == null ? name : $"{path}.{name}", shortened);

            // A node has one parent: the same node stays where it is.
            if (!ReferenceEquals(shown, value))
            {
                members[name] = shown;
            }
        }
    }

    protected virtual int Measure(JsonNode value)
    {
        return (value?.ToJsonString(McpSerialization.Options) ?? "null").Length;
    }

    protected virtual string GetNote(string name, bool isPlural, int length, ShortenedParts shortened)
    {
        var parts = new List<string>
        {
            string.Create(CultureInfo.InvariantCulture,
                $"The {name} {(isPlural ? "are" : "is")} {length:N0} characters, more than the {Limit:N0} shown whole, so " +
                $"{(isPlural ? "they are" : "it is")} shortened."),
        };

        if (shortened.Lists.Count > 0)
        {
            var fewer = shortened.ListItems < MaxListItems
                ? string.Create(CultureInfo.InvariantCulture, $" ({MaxListItems} would show more than {Limit:N0} characters)")
                : string.Empty;
            parts.Add(string.Create(CultureInfo.InvariantCulture,
                $"Lists of more than {McpShorteningExtensions.GetMaxWholeListItems(shortened.ListItems)} items are replaced by their first {shortened.ListItems}{fewer}, " +
                $"with \"truncated\": true and the list's length and number of items: {string.Join(", ", shortened.Lists)}."));
        }

        if (shortened.HasTexts)
        {
            parts.Add(string.Create(CultureInfo.InvariantCulture,
                $"Texts of more than {McpShorteningExtensions.GetMaxWholeTextLength(MaxTextLength)} characters show their first {MaxTextLength} " +
                $"and end with \"...\"."));
        }

        return string.Join(" ", parts);
    }

    // Only an approver who may review the change is sent to Agent approvals: no other reader can open it there.
    protected virtual string GetWholeArgumentsSentence(McpPendingChange change, bool isApprover)
    {
        var status = change.IsExpired(timeProvider.GetUtcNow().UtcDateTime) ? McpPendingChangeStatus.Expired : change.Status;
        var whole = status switch
        {
            McpPendingChangeStatus.Pending => "The approved run uses the stored arguments whole",
            McpPendingChangeStatus.Approved or McpPendingChangeStatus.Applied or McpPendingChangeStatus.Failed => "The approved run used the stored arguments whole",
            _ => "The stored arguments are kept whole",
        };

        return isApprover ? $"{whole}; you see them whole in {McpAdminShellLinks.ApprovalsScreen}." : $"{whole}.";
    }

    private static void Replace(JsonArray list, int index, JsonNode shown)
    {
        // A node has one parent: the same node stays where it is.
        if (!ReferenceEquals(shown, list[index]))
        {
            list[index] = shown;
        }
    }

    protected class ShortenedParts
    {
        public int ListItems { get; init; }

        public IList<string> Lists { get; } = [];

        public bool HasTexts { get; set; }
    }
}
