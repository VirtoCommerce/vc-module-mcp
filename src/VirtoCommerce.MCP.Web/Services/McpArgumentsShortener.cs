using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json.Nodes;
using VirtoCommerce.MCP.Core;
using VirtoCommerce.MCP.Core.Extensions;
using VirtoCommerce.MCP.Core.Services;

namespace VirtoCommerce.MCP.Web.Services;

// The arguments of a pending change as the approval tools show them to an agent. Arguments of up to ArgumentsLimit
// characters (16 KB) are shown whole. Longer ones are shortened at any depth, as McpShorteningExtensions shortens data: a list of
// more than 30 items is replaced by what it was (its length, its number of items) and its first 20 items, and a text of
// more than 55 characters shows its first 50 and ends with "...". Objects and shorter lists stay, their contents
// shortened the same way, so every item shown keeps its fields. Items with many fields can still make the arguments
// shown longer than ArgumentsLimit: then the lists show half as many items, and half again, down to 1. Only the lists
// and the texts are bounded: an object is never cut, so a wide object, or one wide item, can still make the arguments
// shown longer than ArgumentsLimit. The preview and the result beside them in the answer are not shortened: the tool
// that made them keeps them short, as a client might not pass a long answer to its model (Claude Code keeps a result
// above 50,000 characters in a file). The stored arguments are never changed: the approved run and the jobs read them
// whole, and an approver sees them whole in Agent approvals. The arguments are measured as the answer writes the JSON,
// with letters as they are (McpSerialization), and a text is cut by its own letters. The numbers above are the
// defaults. A solution replaces it through IMcpArgumentsShortener (MCP.Core). The class itself is not in a package
// (VirtoCommerce.MCP.Web): its limits and steps are virtual for this repository's own modules and tests.
public class McpArgumentsShortener : IMcpArgumentsShortener
{
    public const int MaxArgumentsLength = 16 * 1024;

    // While the arguments shown are too long, each try shows this many times fewer items per list.
    private const int ListItemsDivisor = 2;

    // Arguments of up to this many characters are shown whole.
    protected virtual int ArgumentsLimit => MaxArgumentsLength;

    // A text of more than this and a tenth shows this many characters (McpShorteningExtensions.ShortenText).
    protected virtual int MaxTextLength => McpShorteningExtensions.MaxTextLength;

    // A list of more than this and a half shows this many items (McpShorteningExtensions.ShortenList).
    protected virtual int MaxListItems => McpShorteningExtensions.MaxListItems;

    // The masked arguments to show, and the note that says what was shortened: null when nothing was.
    public virtual (JsonNode Arguments, string Note) Shorten(string maskedArguments)
    {
        var arguments = McpToolResultJson.Parse(maskedArguments);

        if (arguments is not JsonObject parameters)
        {
            return (arguments, null);
        }

        var argumentsLength = Measure(parameters);

        if (argumentsLength <= ArgumentsLimit)
        {
            return (arguments, null);
        }

        // The list rule with MaxListItems; while the arguments shown are longer than ArgumentsLimit, again with half as many
        // items, down to 1.
        for (var listItems = MaxListItems; ; listItems /= ListItemsDivisor)
        {
            var shown = parameters.DeepClone().AsObject();
            var shortened = new ShortenedParts { ListItems = listItems };
            ShortenMembers(shown, path: null, shortened);

            if (listItems <= 1 || Measure(shown) <= ArgumentsLimit)
            {
                return (shown, shortened.Lists.Count == 0 && !shortened.HasTexts ? null : GetNote(argumentsLength, shortened));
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

    // "The arguments are 96,757 characters, ...": what was shortened and how, and who sees the arguments whole, and where.
    protected virtual string GetNote(int argumentsLength, ShortenedParts shortened)
    {
        var parts = new List<string>();

        if (shortened.Lists.Count > 0)
        {
            var fewer = shortened.ListItems < MaxListItems
                ? string.Create(CultureInfo.InvariantCulture, $" ({MaxListItems} would show more than {ArgumentsLimit:N0} characters)")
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

        return string.Create(CultureInfo.InvariantCulture,
            $"The arguments are {argumentsLength:N0} characters, more than the {ArgumentsLimit:N0} shown whole, so they are " +
            $"shortened. {string.Join(" ", parts)} The approved run uses the stored arguments whole, and an approver sees them " +
            $"whole in {McpAdminShellLinks.ApprovalsScreen}.");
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
