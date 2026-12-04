using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace VirtoCommerce.MCP.Core.Extensions;

// One way to shorten the data a tool answers or an approver reads, the same in every module: a text of more than
// MaxTextLength and a tenth (55 characters) shows its first MaxTextLength (50) and ends with "...", and a list of more
// than MaxListItems and a half (30 items) shows MaxListItems (20). A value only a little longer stays whole: cutting 21
// items to 20, or 52 letters to 50, hides something and saves nothing. Only data is shortened, such as names,
// descriptions, values and the items of a list; a tool's own messages, warnings and summaries are written whole.
public static class McpShorteningExtensions
{
    public const int MaxTextLength = 50;
    public const int MaxListItems = 20;

    // A value only a little longer than its limit stays whole: a text up to a tenth longer, a list up to a half longer.
    private const int TextMarginDivisor = 10;
    private const int ListMarginDivisor = 2;

    private const string Ellipsis = "...";

    public static string ShortenText(this string text)
    {
        return text.ShortenText(MaxTextLength);
    }

    // A text of more than maxLength and a tenth: its first maxLength characters and "..."; a shorter one as it is. A cut
    // inside a character of two UTF-16 units, such as an emoji, leaves the whole character out.
    public static string ShortenText(this string text, int maxLength)
    {
        if (text == null || text.Length <= GetMaxWholeTextLength(maxLength))
        {
            return text;
        }

        var length = char.IsHighSurrogate(text[maxLength - 1]) ? maxLength - 1 : maxLength;

        return string.Concat(text.AsSpan(0, length), Ellipsis);
    }

    // The longest text ShortenText keeps whole: maxLength and a tenth.
    public static int GetMaxWholeTextLength(int maxLength)
    {
        return maxLength + maxLength / TextMarginDivisor;
    }

    public static IList<T> ShortenList<T>(this IList<T> items)
    {
        return items.ShortenList(MaxListItems);
    }

    // The items of a list to show: the first maxItems of a list of more than maxItems and a half, else all of them.
    public static IList<T> ShortenList<T>(this IList<T> items, int maxItems)
    {
        return items.Take(items.Count > GetMaxWholeListItems(maxItems) ? maxItems : items.Count).ToList();
    }

    // The most items ShortenList keeps: maxItems and a half.
    public static int GetMaxWholeListItems(int maxItems)
    {
        return maxItems + maxItems / ListMarginDivisor;
    }

    public static string JoinShortened(this IList<string> items)
    {
        return items.JoinShortened(MaxListItems);
    }

    // The items ShortenList shows, separated by commas, and how many it leaves out: "Red, Green and 12 more", "and 1,997 more".
    public static string JoinShortened(this IList<string> items, int maxItems)
    {
        var shown = items.ShortenList(maxItems);
        var text = string.Join(", ", shown);

        return shown.Count < items.Count ? string.Create(CultureInfo.InvariantCulture, $"{text} and {items.Count - shown.Count:N0} more") : text;
    }

    // The examples of a list: all of its items when ShortenList would show all, else MaxListItems of them, picked by a
    // hash of each item's key and returned in the list's order. The pick looks random, and it depends on the keys only:
    // the same items give the same examples whatever their order, and in every process, unlike string.GetHashCode. The
    // hash is SHA-256 of the key's UTF-8 bytes in lower case, so keys that differ in case only hash alike; items of one key
    // are ordered by the tie-break, then by their order in the list.
    public static IList<T> PickExamples<T>(this IList<T> items, Func<T, string> getKey, Func<T, string> getTieBreak)
    {
        if (items.Count <= GetMaxWholeListItems(MaxListItems))
        {
            return items.ToList();
        }

        return items
            .Select((item, index) => (Item: item, Index: index, Hash: GetHash(getKey(item))))
            .OrderBy(x => x.Hash)
            .ThenBy(x => getTieBreak(x.Item), StringComparer.Ordinal)
            .Take(MaxListItems)
            .OrderBy(x => x.Index)
            .Select(x => x.Item)
            .ToList();
    }

    // The first 16 bytes of the SHA-256 hash, as a number: SHA-256 orders keys that differ in their last characters only, as
    // sequential SKUs do, as randomly as any other keys (FNV-1a orders them almost as they sort), and it is available where
    // MD5 is not, such as on a host in FIPS mode.
    private static UInt128 GetHash(string key)
    {
        return BinaryPrimitives.ReadUInt128BigEndian(SHA256.HashData(Encoding.UTF8.GetBytes((key ?? string.Empty).ToLowerInvariant())));
    }
}
