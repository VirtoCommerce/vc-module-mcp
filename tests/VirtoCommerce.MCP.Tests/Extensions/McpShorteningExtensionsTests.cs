using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using VirtoCommerce.MCP.Core.Extensions;
using Xunit;

namespace VirtoCommerce.MCP.Tests.Extensions;

// The one way data is shortened: a text of more than 55 characters shows its first 50 and "...", a list of more than 30
// items shows 20, and the examples of a long list are picked by a hash of their keys. The expected examples were computed
// apart from this code, by a script of the same hash.
[Trait("Category", "Unit")]
public class McpShorteningExtensionsTests
{
    // The items ShortenList shows, separated by commas, and how many it leaves out, in thousands as a count is written: a
    // list of up to 4 and a half (6) items is joined whole.
    [Theory]
    [InlineData(3, "1, 2, 3")]
    [InlineData(6, "1, 2, 3, 4, 5, 6")]
    [InlineData(7, "1, 2, 3, 4 and 3 more")]
    [InlineData(2001, "1, 2, 3, 4 and 1,997 more")]
    public void JoinShortened_Should_JoinTheItemsShown_AndCountTheOthers(int count, string expected)
    {
        // Arrange
        var items = Enumerable.Range(1, count).Select(x => x.ToString(CultureInfo.InvariantCulture)).ToList();

        // Act
        var result = items.JoinShortened(4);

        // Assert
        Assert.Equal(expected, result);
    }

    // Without a limit of its own, the list rule: more than 30 items show their first 20.
    [Theory]
    [InlineData(30, 30)]
    [InlineData(31, 20)]
    public void JoinShortened_Should_ShowTheFirst20_OfAListOfMoreThan30(int count, int shown)
    {
        // Arrange
        var items = Enumerable.Range(1, count).Select(x => $"v{x}").ToList();

        // Act
        var result = items.JoinShortened();

        // Assert
        Assert.Equal(string.Join(", ", items.Take(shown)) + (shown < count ? $" and {count - shown} more" : string.Empty), result);
    }

    [Theory]
    [InlineData(50, false)]
    [InlineData(55, false)]
    [InlineData(56, true)]
    public void ShortenText_Should_CutATextOfMoreThan55Characters_ToItsFirst50(int length, bool cut)
    {
        // Arrange
        var text = string.Concat(Enumerable.Range(0, length).Select(x => (char)('a' + (x % 26))));

        // Act
        var result = McpShorteningExtensions.ShortenText(text);

        // Assert
        Assert.Equal(cut ? $"{text[..50]}..." : text, result);
    }

    // A cut inside a character of two UTF-16 units, such as an emoji, leaves the whole character out.
    [Fact]
    public void ShortenText_Should_NotSplitACharacterOfTwoUnits()
    {
        // Arrange: an emoji at the 50th and 51st units
        var text = $"{new string('a', 49)}\U0001F600{new string('b', 10)}";

        // Act
        var result = McpShorteningExtensions.ShortenText(text);

        // Assert
        Assert.Equal($"{new string('a', 49)}...", result);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void ShortenText_Should_KeepNoText(string text)
    {
        // Act
        var result = McpShorteningExtensions.ShortenText(text);

        // Assert
        Assert.Equal(text, result);
    }

    // A caller with a limit of its own: 10 characters, so up to 11 whole.
    [Theory]
    [InlineData(11, "abcdefghijk")]
    [InlineData(12, "abcdefghij...")]
    public void ShortenText_Should_CutByTheGivenLength_AndItsTenth(int length, string expected)
    {
        // Act
        var result = McpShorteningExtensions.ShortenText("abcdefghijklmnopqrstuvwxyz"[..length], 10);

        // Assert
        Assert.Equal(expected, result);
    }

    [Theory]
    [InlineData(20, 20)]
    [InlineData(30, 30)]
    [InlineData(31, 20)]
    [InlineData(300, 20)]
    public void ShortenList_Should_ShowTheFirst20Items_OfAListOfMoreThan30(int count, int shown)
    {
        // Arrange
        var items = Enumerable.Range(1, count).ToList();

        // Act
        var result = McpShorteningExtensions.ShortenList(items);

        // Assert
        Assert.Equal(Enumerable.Range(1, shown), result);
    }

    // A caller with a limit of its own: 4 items, so up to 6 whole.
    [Theory]
    [InlineData(6, 6)]
    [InlineData(7, 4)]
    public void ShortenList_Should_ShowTheGivenNumberOfItems_OfAListOfMoreThanItAndAHalf(int count, int shown)
    {
        // Act
        var result = McpShorteningExtensions.ShortenList(Enumerable.Range(1, count).ToList(), 4);

        // Assert
        Assert.Equal(Enumerable.Range(1, shown), result);
    }

    // Up to 30 items are all examples, in the list's order.
    [Theory]
    [InlineData(20)]
    [InlineData(30)]
    public void PickExamples_Should_TakeEveryItem_OfAListOfUpTo30(int count)
    {
        // Arrange
        var skus = GetJackets(count).AsEnumerable().Reverse().ToList();

        // Act
        var result = McpShorteningExtensions.PickExamples(skus, x => x, x => null);

        // Assert
        Assert.Equal(skus, result);
    }

    // A fixed set gives the examples written out here, in every process: a hash that changed between runs, as
    // string.GetHashCode does, would fail this test.
    [Theory]
    [InlineData(31, "OD-JKT-V002 OD-JKT-V003 OD-JKT-V004 OD-JKT-V005 OD-JKT-V006 OD-JKT-V007 OD-JKT-V008 OD-JKT-V009 OD-JKT-V011 " +
        "OD-JKT-V012 OD-JKT-V013 OD-JKT-V014 OD-JKT-V020 OD-JKT-V023 OD-JKT-V024 OD-JKT-V025 OD-JKT-V026 OD-JKT-V028 OD-JKT-V030 OD-JKT-V031")]
    [InlineData(40, "OD-JKT-V003 OD-JKT-V004 OD-JKT-V005 OD-JKT-V006 OD-JKT-V007 OD-JKT-V008 OD-JKT-V009 OD-JKT-V011 OD-JKT-V012 " +
        "OD-JKT-V013 OD-JKT-V023 OD-JKT-V024 OD-JKT-V025 OD-JKT-V030 OD-JKT-V031 OD-JKT-V032 OD-JKT-V034 OD-JKT-V035 OD-JKT-V036 OD-JKT-V038")]
    public void PickExamples_Should_Pick20ByTheHashOfTheirKeys_InTheListsOrder(int count, string expected)
    {
        // Act
        var result = McpShorteningExtensions.PickExamples(GetJackets(count), x => x, x => null);

        // Assert
        Assert.Equal(expected.Split(' '), result);
    }

    // The same items in another order, or with keys in another case, give the same examples, shown in the list's order.
    [Fact]
    public void PickExamples_Should_PickTheSameItems_WhateverTheirOrderAndCase()
    {
        // Arrange
        var skus = GetJackets(40);
        var reversed = skus.AsEnumerable().Reverse().ToList();
        var lowerCase = skus.Select(x => x.ToLowerInvariant()).ToList();

        // Act
        var picked = McpShorteningExtensions.PickExamples(skus, x => x, x => null);
        var pickedReversed = McpShorteningExtensions.PickExamples(reversed, x => x, x => null);
        var pickedLowerCase = McpShorteningExtensions.PickExamples(lowerCase, x => x, x => null);

        // Assert
        Assert.Equal(picked.Reverse(), pickedReversed);
        Assert.Equal(picked.Select(x => x.ToLowerInvariant()), pickedLowerCase);
    }

    // Of two items with one key, as two products of two catalogs with one SKU, the tie-break decides, not the list's
    // order: T-002 is the 20th of the keys, so only one of its two items is an example.
    [Fact]
    public void PickExamples_Should_BreakATieOfOneKey_ByTheTieBreak()
    {
        // Arrange
        var items = Enumerable.Range(1, 31).Select(x => (Sku: $"T-{x:000}", Id: $"p-T-{x:000}")).Append((Sku: "T-002", Id: "p-0")).ToList();

        // Act
        var picked = McpShorteningExtensions.PickExamples(items, x => x.Sku, x => x.Id);
        var pickedReversed = McpShorteningExtensions.PickExamples(items.AsEnumerable().Reverse().ToList(), x => x.Sku, x => x.Id);

        // Assert
        Assert.Contains(("T-002", "p-0"), picked);
        Assert.DoesNotContain(("T-002", "p-T-002"), picked);
        Assert.Equal(picked.Reverse(), pickedReversed);
    }

    private static List<string> GetJackets(int count)
    {
        return Enumerable.Range(1, count).Select(x => $"OD-JKT-V{x:000}").ToList();
    }
}
