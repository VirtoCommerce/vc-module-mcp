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

// The JSON of an answer that can be long: the arguments of a pending change in the approval tools, and the result of a job
// in get_job_status. JSON of up to Limit characters (16 KB) is shown whole. Longer JSON is shortened at any depth, as
// McpShorteningExtensions shortens data: a list of more than 30 items is replaced by what it was (its length, its number
// of items) and its first 20 items, and a text of more than 55 characters shows its first 50 and ends with "...". Objects
// and shorter lists stay, their contents shortened the same way, so every item shown keeps its fields. Items with many
// fields can still make the JSON shown longer than Limit: then the lists show half as many items, and half again, down to
// 1. Only the lists and the texts are bounded: an object is never cut, so a wide object, or one wide item, can still make
// the JSON shown longer than Limit. The preview and the result of a pending change, beside its arguments, are not
// shortened: the tool that made them keeps them short, as a client might not pass a long answer to its model (Claude Code
// keeps a result above 50,000 characters in a file). What is stored is never changed: the approved run and the jobs read
// the arguments whole, an approver sees them whole in Agent approvals, and the job keeps its whole result; the note of the
// arguments says where they are whole, by the change's status and its reader. The JSON is measured as the answer writes
// it, with letters as they are (McpSerialization), and a text is cut by its own letters. The numbers above are the
// defaults. A solution replaces it through IMcpJsonShortener (MCP.Core). The class itself is not in a package
// (VirtoCommerce.MCP.Web): its limits and steps are virtual for this repository's own modules and tests.
public class McpJsonShortener(TimeProvider timeProvider) : IMcpJsonShortener
{
    public const int MaxLength = 16 * 1024;

    // While the JSON shown is too long, each try shows this many times fewer items per list.
    private const int ListItemsDivisor = 2;

    // What the answers call the JSON: the note's words, and the name of a list at the top of a result.
    private const string ArgumentsName = "arguments";
    private const string ResultName = "result";

    // JSON of up to this many characters is shown whole.
    protected virtual int Limit => MaxLength;

    // A text of more than this and a tenth shows this many characters (McpShorteningExtensions.ShortenText).
    protected virtual int MaxTextLength => McpShorteningExtensions.MaxTextLength;

    // A list of more than this and a half shows this many items (McpShorteningExtensions.ShortenList).
    protected virtual int MaxListItems => McpShorteningExtensions.MaxListItems;

    // The masked arguments of the change to show, and the note that says what was shortened, then where the arguments are
    // whole: null when nothing was shortened.
    public virtual (JsonNode Arguments, string Note) ShortenArguments(McpPendingChange change, bool isApprover)
    {
        var (arguments, length, shortened) = Shorten(McpToolResultJson.Parse(change.GetMaskedArguments()), ArgumentsName);

        if (shortened == null)
        {
            return (arguments, null);
        }

        return (arguments, $"{GetNote(ArgumentsName, isPlural: true, length, shortened)} {GetWholeArgumentsSentence(change, isApprover)}");
    }

    // The result the job recorded, to show, and the note that says what was shortened: null when nothing was. The job keeps
    // its whole result, which no tool or screen shows, so the note says only what was shortened.
    public virtual (JsonNode Result, string Note) ShortenResult(McpJob job)
    {
        var (result, length, shortened) = Shorten(McpToolResultJson.Parse(job.Result), ResultName);

        return (result, shortened == null ? null : GetNote(ResultName, isPlural: false, length, shortened));
    }

    // The value to show, the characters the whole value takes, and what was cut from it: the value as it is when it takes
    // no more than Limit, else a shortened copy; null parts when nothing in it could be cut. A list at the top is named as
    // the answer names the value (name); the members of an object at the top by their own names.
    protected virtual (JsonNode Value, int Length, ShortenedParts Shortened) Shorten(JsonNode value, string name)
    {
        var length = Measure(value);

        if (length <= Limit)
        {
            return (value, length, null);
        }

        // The list rule with MaxListItems; while the JSON shown is longer than Limit, again with half as many items, down
        // to 1.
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

    // The characters a value takes in the answer; a null value is written "null".
    protected virtual int Measure(JsonNode value)
    {
        return (value?.ToJsonString(McpSerialization.Options) ?? "null").Length;
    }

    // "The arguments are 96,757 characters, more than the 16,384 shown whole, so they are shortened. Lists ... Texts ...":
    // the facts of a shortening, the same for every answer: how long the whole value is, and what was shortened and how.
    // Each answer adds what it says about the whole value.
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

    // Where the arguments are whole, by the change's status: the run of a pending change uses them, the run of an approved,
    // applied or failed one used them, and a rejected or expired change keeps them. Only an approver who may review the
    // change (isApprover) is told to read them in Agent approvals: any other reader, such as a requester without the
    // approval permission, cannot open it there.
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

    // One pass of the shortening: the items a long list shows in it, then what it cut: the paths of the truncated lists,
    // as "rows" or "rows[].images", and whether a text was cut.
    protected class ShortenedParts
    {
        public int ListItems { get; init; }

        public IList<string> Lists { get; } = [];

        public bool HasTexts { get; set; }
    }
}
