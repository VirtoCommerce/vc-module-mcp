using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace VirtoCommerce.MCP.Core.Extensions;

// Only data is shortened, such as names, values and list items; a tool's own messages and warnings stay whole.
public static class McpShorteningExtensions
{
    public const int MaxTextLength = 50;
    public const int MaxListItems = 20;

    // A value only a little over its limit stays whole: cutting 21 items to 20 hides something and saves nothing.
    private const int TextMarginDivisor = 10;
    private const int ListMarginDivisor = 2;

    private const string Ellipsis = "...";

    public static string ShortenText(this string text)
    {
        return text.ShortenText(MaxTextLength);
    }

    // A cut never splits a character of two UTF-16 units, such as an emoji.
    public static string ShortenText(this string text, int maxLength)
    {
        if (text == null || text.Length <= GetMaxWholeTextLength(maxLength))
        {
            return text;
        }

        var length = char.IsHighSurrogate(text[maxLength - 1]) ? maxLength - 1 : maxLength;

        return string.Concat(text.AsSpan(0, length), Ellipsis);
    }

    public static int GetMaxWholeTextLength(int maxLength)
    {
        return maxLength + maxLength / TextMarginDivisor;
    }

    public static IList<T> ShortenList<T>(this IList<T> items)
    {
        return items.ShortenList(MaxListItems);
    }

    public static IList<T> ShortenList<T>(this IList<T> items, int maxItems)
    {
        return items.Take(items.Count > GetMaxWholeListItems(maxItems) ? maxItems : items.Count).ToList();
    }

    public static int GetMaxWholeListItems(int maxItems)
    {
        return maxItems + maxItems / ListMarginDivisor;
    }

    public static string JoinShortened(this IList<string> items)
    {
        return items.JoinShortened(MaxListItems);
    }

    public static string JoinShortened(this IList<string> items, int maxItems)
    {
        var shown = items.ShortenList(maxItems);
        var text = string.Join(", ", shown);

        return shown.Count < items.Count ? string.Create(CultureInfo.InvariantCulture, $"{text} and {items.Count - shown.Count:N0} more") : text;
    }

    // The pick looks random but depends on the keys only: the same items give the same examples whatever their order,
    // and in every process, unlike string.GetHashCode.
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

    // SHA-256, not FNV-1a, which orders sequential SKUs almost as they sort, nor MD5, which a host in FIPS mode lacks.
    private static UInt128 GetHash(string key)
    {
        return BinaryPrimitives.ReadUInt128BigEndian(SHA256.HashData(Encoding.UTF8.GetBytes((key ?? string.Empty).ToLowerInvariant())));
    }
}
