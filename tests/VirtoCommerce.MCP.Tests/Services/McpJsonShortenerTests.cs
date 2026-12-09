using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json.Nodes;
using VirtoCommerce.MCP.Core.Models;
using VirtoCommerce.MCP.Web.Services;
using Xunit;

namespace VirtoCommerce.MCP.Tests.Services;

// The arguments the approval tools show and the job result get_job_status shows: whole up to 16 KB; over it, at any
// depth, a list of more than 30 items shows its first 20 and a text of more than 55 characters its first 50 with "...",
// and a note says so. Lengths are counted as the answer writes them.
[Trait("Category", "Unit")]
public class McpJsonShortenerTests
{
    private const string AgentApprovals = McpAdminShellLinks.ApprovalsScreen;
    private const string ListsSentence = "Lists of more than 30 items are replaced by their first 20, with \"truncated\": true and the list's length and number of items: ";
    private const string TextsSentence = "Texts of more than 55 characters show their first 50 and end with \"...\".";

    // A text that alone makes the arguments longer than 16 KB.
    private static readonly string _longComment = new('x', 20000);

    [Theory]
    [InlineData(McpJsonShortener.MaxLength, false)]
    [InlineData(McpJsonShortener.MaxLength + 1, true)]
    public void ShortenArguments_Should_ShowTheArgumentsWhole_When_TheyAreNoLongerThan16Kb(int length, bool shortened)
    {
        // Arrange: a text parameter that makes the arguments exactly as long as asked
        var comment = new string('x', length - "{\"comment\":\"\"}".Length);
        var arguments = $"{{\"comment\":\"{comment}\"}}";

        // Act
        var (result, note) = Shorten(arguments);

        // Assert
        Assert.Equal(length, arguments.Length);
        Assert.Equal(shortened, note != null);
        Assert.Equal(shortened ? $"{comment[..50]}..." : comment, result["comment"]!.GetValue<string>());
    }

    // A list of more than 30 items is replaced by its length, its number of items and its first 20; the other parameters
    // stay as they are.
    [Fact]
    public void ShortenArguments_Should_TruncateALongList_ToItsFirst20Items()
    {
        // Arrange
        var ids = GetPromotionIds(2000);
        var arguments = new JsonObject { ["store_id"] = "s1", ["promotion_ids"] = ToList(ids), ["count"] = 2000 }.ToJsonString();

        // Act
        var (result, note) = Shorten(arguments);

        // Assert
        var list = Assert.IsType<JsonObject>(result["promotion_ids"]);
        Assert.Equal((true, ToList(ids).ToJsonString().Length, 2000), (list["truncated"]!.GetValue<bool>(), list["length"]!.GetValue<int>(), list["items"]!.GetValue<int>()));
        Assert.Equal(ids.Take(20), list["first"]!.AsArray().Select(x => x!.GetValue<string>()));
        Assert.Equal(("s1", 2000), (result["store_id"]!.GetValue<string>(), result["count"]!.GetValue<int>()));
        Assert.NotNull(note);
    }

    // A list of up to 30 items stays a list, though the arguments are longer than 16 KB; one of 31 shows its first 20.
    [Theory]
    [InlineData(30, false)]
    [InlineData(31, true)]
    public void ShortenArguments_Should_KeepAListOfUpTo30Items(int count, bool truncated)
    {
        // Arrange: a long comment makes the arguments longer than 16 KB
        var notes = Enumerable.Range(1, count).Select(x => (JsonNode)new JsonObject { ["id"] = $"n{x}" }).ToArray();
        var arguments = new JsonObject { ["notes"] = new JsonArray(notes), ["comment"] = _longComment }.ToJsonString();

        // Act
        var (result, _) = Shorten(arguments);

        // Assert
        var shown = truncated ? result["notes"]!["first"]!.AsArray() : Assert.IsType<JsonArray>(result["notes"]);
        Assert.Equal(Enumerable.Range(1, truncated ? 20 : count).Select(x => $"n{x}"), shown.Select(x => x!["id"]!.GetValue<string>()));
    }

    // A text is cut by its own letters: of more than 55, it shows its first 50 and "...".
    [Theory]
    [InlineData(55, false)]
    [InlineData(56, true)]
    public void ShortenArguments_Should_CutATextOfMoreThan55Characters(int length, bool cut)
    {
        // Arrange: quotes, whose escapes make their JSON twice as long as the text
        var quotes = new string('"', length);
        var arguments = new JsonObject { ["quotes"] = quotes, ["ids"] = ToList(GetPromotionIds(2000)) }.ToJsonString();

        // Act
        var (result, note) = Shorten(arguments);

        // Assert
        Assert.Equal(cut ? $"{quotes[..50]}..." : quotes, result["quotes"]!.GetValue<string>());
        Assert.Equal(cut, note.Contains(TextsSentence));
    }

    // Every item shown keeps its fields, whatever their length: a row with a long description shows its SKU, its name and
    // the start of the description.
    [Fact]
    public void ShortenArguments_Should_ShowEachRow_WithItsLongTextsCut()
    {
        // Arrange: 300 rows with a description of 2,500 characters each
        var description = string.Concat(Enumerable.Repeat("Waterproof shell. ", 140))[..2500];
        var rows = Enumerable.Range(1, 300).Select(x => (JsonNode)new JsonObject
        {
            ["sku"] = $"OD-JKT-{x:000}",
            ["name"] = $"Basecamp Jacket {x:000}",
            ["description"] = description,
        }).ToArray();
        var arguments = new JsonObject { ["store_id"] = "s1", ["products"] = new JsonArray(rows) }.ToJsonString();

        // Act
        var (result, _) = Shorten(arguments);

        // Assert
        var first = result["products"]!["first"]!.AsArray();
        Assert.Equal(20, first.Count);
        Assert.Equal(("OD-JKT-001", "Basecamp Jacket 001", $"{description[..50]}..."),
            (first[0]!["sku"]!.GetValue<string>(), first[0]!["name"]!.GetValue<string>(), first[0]!["description"]!.GetValue<string>()));
    }

    // Objects and lists inside a parameter are shortened the same way: an object keeps its fields, a long list inside an
    // item is truncated, and a short one keeps its items with their texts cut.
    [Fact]
    public void ShortenArguments_Should_ShortenTheContentsOfObjectsAndLists_AtAnyDepth()
    {
        // Arrange
        var longText = new string('d', 100);
        var row = new JsonObject
        {
            ["sku"] = "X-1",
            ["images"] = new JsonArray(Enumerable.Range(1, 40).Select(x => (JsonNode)$"img-{x}.png").ToArray()),
            ["tags"] = new JsonArray("short", longText),
            ["price"] = new JsonObject { ["list"] = 10, ["note"] = longText },
        };
        var arguments = new JsonObject
        {
            ["setup"] = new JsonObject { ["description"] = longText, ["rows"] = new JsonArray(row) },
            ["comment"] = _longComment,
        }.ToJsonString();

        // Act
        var (result, note) = Shorten(arguments);

        // Assert
        var shownRow = result["setup"]!["rows"]![0]!;
        var cut = $"{longText[..50]}...";
        Assert.Equal(cut, result["setup"]!["description"]!.GetValue<string>());
        Assert.Equal((40, 20, "img-1.png"), (shownRow["images"]!["items"]!.GetValue<int>(), shownRow["images"]!["first"]!.AsArray().Count, shownRow["images"]!["first"]![0]!.GetValue<string>()));
        Assert.Equal(["short", cut], shownRow["tags"]!.AsArray().Select(x => x!.GetValue<string>()));
        Assert.Equal((10, cut), (shownRow["price"]!["list"]!.GetValue<int>(), shownRow["price"]!["note"]!.GetValue<string>()));
        Assert.Contains($"{ListsSentence}setup.rows[].images.", note);
    }

    // The note names each truncated list once, says that texts are cut when one is, gives the length of the whole
    // arguments, and says who sees them whole, and where.
    [Fact]
    public void ShortenArguments_Should_SayWhatWasShortened_TheFullLength_AndWhereTheArgumentsAreWhole()
    {
        // Arrange: lists inside the items of a long list, and a long text
        var rows = Enumerable.Range(1, 300).Select(x => (JsonNode)new JsonObject { ["images"] = ToList(GetPromotionIds(40)) }).ToArray();
        var arguments = new JsonObject { ["promotion_ids"] = ToList(GetPromotionIds(2000)), ["rows"] = new JsonArray(rows), ["comment"] = _longComment }.ToJsonString();

        // Act
        var (_, note) = Shorten(arguments);

        // Assert
        Assert.Equal(string.Create(CultureInfo.InvariantCulture,
            $"The arguments are {arguments.Length:N0} characters, more than the 16,384 shown whole, so they are shortened. " +
            $"{ListsSentence}promotion_ids, rows, rows[].images. {TextsSentence} The approved run uses the stored arguments " +
            $"whole; you see them whole in {AgentApprovals}."), note);
    }

    // The note ends with where the arguments are whole, by the change's status: the run of a pending change uses them, the
    // run of an executed one used them, a rejected or expired change keeps them. Only an approver who may review the
    // change is sent to Agent approvals: a requester without the approval permission cannot open it there.
    [Theory]
    [InlineData(McpPendingChangeStatus.Pending, false, "The approved run uses the stored arguments whole.")]
    [InlineData(McpPendingChangeStatus.Pending, true, "The approved run uses the stored arguments whole; you see them whole in " + AgentApprovals + ".")]
    [InlineData(McpPendingChangeStatus.Approved, false, "The approved run used the stored arguments whole.")]
    [InlineData(McpPendingChangeStatus.Applied, true, "The approved run used the stored arguments whole; you see them whole in " + AgentApprovals + ".")]
    [InlineData(McpPendingChangeStatus.Failed, false, "The approved run used the stored arguments whole.")]
    [InlineData(McpPendingChangeStatus.Rejected, true, "The stored arguments are kept whole; you see them whole in " + AgentApprovals + ".")]
    [InlineData(McpPendingChangeStatus.Rejected, false, "The stored arguments are kept whole.")]
    [InlineData(McpPendingChangeStatus.Expired, false, "The stored arguments are kept whole.")]
    public void ShortenArguments_Should_SayWhereTheArgumentsAreWhole_ByTheStatusAndTheReader(string status, bool isApprover, string sentence)
    {
        // Arrange
        var change = CreateChange(new JsonObject { ["promotion_ids"] = ToList(GetPromotionIds(2000)) }.ToJsonString(), status);

        // Act
        var (_, note) = CreateShortener().ShortenArguments(change, isApprover);

        // Assert
        Assert.EndsWith($"{ListsSentence}promotion_ids. {sentence}", note);
        Assert.Equal(isApprover, note.Contains("Agent approvals"));
    }

    // A pending change past its expiration date is expired, as the answers show its status.
    [Fact]
    public void ShortenArguments_Should_SayTheArgumentsAreKept_When_APendingChangeHasExpired()
    {
        // Arrange
        var change = CreateChange(new JsonObject { ["promotion_ids"] = ToList(GetPromotionIds(2000)) }.ToJsonString());
        change.ExpirationDate = new DateTime(2025, 12, 31, 0, 0, 0, DateTimeKind.Utc);

        // Act
        var (_, note) = CreateShortener().ShortenArguments(change, isApprover: false);

        // Assert
        Assert.EndsWith(" The stored arguments are kept whole.", note);
    }

    // A note says only what was shortened: lists without texts, or texts without lists.
    [Fact]
    public void ShortenArguments_Should_SayOnlyWhatWasShortened()
    {
        // Arrange
        var listsOnly = new JsonObject { ["promotion_ids"] = ToList(GetPromotionIds(2000)) }.ToJsonString();
        var textsOnly = new JsonObject { ["comment"] = _longComment }.ToJsonString();

        // Act
        var (_, listsNote) = Shorten(listsOnly);
        var (_, textsNote) = Shorten(textsOnly);

        // Assert
        Assert.Contains($"{ListsSentence}promotion_ids.", listsNote);
        Assert.DoesNotContain("Texts of", listsNote);
        Assert.Contains(TextsSentence, textsNote);
        Assert.DoesNotContain("Lists of", textsNote);
    }

    // Arguments longer than 16 KB in which nothing can be cut come whole, without a note: here an object of 400 members
    // whose texts are 55 characters long.
    [Fact]
    public void ShortenArguments_Should_ShowTheArgumentsWhole_When_NothingInThemCanBeCut()
    {
        // Arrange
        var arguments = new JsonObject { ["setup"] = new JsonObject(Enumerable.Range(1, 400).Select(x =>
            new KeyValuePair<string, JsonNode>($"field{x}", new string('a', 55)))) }.ToJsonString();

        // Act
        var (result, note) = Shorten(arguments);

        // Assert
        Assert.True(arguments.Length > McpJsonShortener.MaxLength);
        Assert.Equal(arguments, result!.ToJsonString());
        Assert.Null(note);
    }

    // Items with many fields can make 20 of them longer than 16 KB: the lists then show half as many items, and half
    // again, and the note says so.
    [Theory]
    [InlineData(60, 10, "Lists of more than 15 items are replaced by their first 10 (20 would show more than 16,384 characters), ")]
    [InlineData(200, 2, "Lists of more than 3 items are replaced by their first 2 (20 would show more than 16,384 characters), ")]
    [InlineData(1200, 1, "Lists of more than 1 items are replaced by their first 1 (20 would show more than 16,384 characters), ")]
    public void ShortenArguments_Should_ShowFewerItems_When_20AreLongerThan16Kb(int fields, int shown, string sentence)
    {
        // Arrange: 300 rows of short fields
        var rows = Enumerable.Range(1, 300).Select(x => (JsonNode)new JsonObject(Enumerable.Range(1, fields).Select(y =>
            new KeyValuePair<string, JsonNode>($"p{y:0000}", $"value-{y:0000}")))).ToArray();
        var arguments = new JsonObject { ["rows"] = new JsonArray(rows) }.ToJsonString();

        // Act
        var (result, note) = Shorten(arguments);

        // Assert
        Assert.Equal((300, shown), (result["rows"]!["items"]!.GetValue<int>(), result["rows"]!["first"]!.AsArray().Count));
        Assert.Contains(sentence, note);
    }

    // So can a list of up to 30 items: it is cut too, then.
    [Fact]
    public void ShortenArguments_Should_CutAListOfUpTo30Items_When_ItIsLongerThan16Kb()
    {
        // Arrange: 25 rows of 60 fields, about 1,000 characters each
        var rows = Enumerable.Range(1, 25).Select(x => (JsonNode)new JsonObject(Enumerable.Range(1, 60).Select(y =>
            new KeyValuePair<string, JsonNode>($"p{y:00}", $"value-{y:00}")))).ToArray();
        var arguments = new JsonObject { ["rows"] = new JsonArray(rows) }.ToJsonString();

        // Act
        var (result, _) = Shorten(arguments);

        // Assert
        Assert.Equal(10, result["rows"]!["first"]!.AsArray().Count);
        Assert.True(result.ToJsonString().Length <= McpJsonShortener.MaxLength);
    }

    // Masking comes first: a masked value in the items shown stays masked.
    [Fact]
    public void ShortenArguments_Should_KeepTheMaskedValuesOfTheItemsShown()
    {
        // Arrange
        var contacts = Enumerable.Range(1, 1000).Select(x => (JsonNode)new JsonObject { ["id"] = $"c{x}", ["email"] = $"user{x}@example.com" }).ToArray();
        var change = new McpPendingChange
        {
            Arguments = new JsonObject { ["contacts"] = new JsonArray(contacts) }.ToJsonString(),
            SensitiveArgumentPaths = ["contacts[].email"],
        };

        // Act
        var (result, _) = CreateShortener().ShortenArguments(change, isApprover: true);

        // Assert
        var first = result["contacts"]!["first"]!.AsArray();
        Assert.Equal(20, first.Count);
        Assert.All(first, x => Assert.Equal("***", x!["email"]!.GetValue<string>()));
        Assert.DoesNotContain("@example.com", result.ToJsonString());
    }

    // The arguments are counted as the answer writes them, with letters as they are: 3,000 Cyrillic letters are 18,000
    // characters as \u escapes, but 3,011 in the answer.
    [Fact]
    public void ShortenArguments_Should_CountTheArguments_AsTheAnswerWritesThem()
    {
        // Arrange
        var name = new string('ж', 3000);
        var arguments = new JsonObject { ["name"] = name }.ToJsonString();

        // Act
        var (result, note) = Shorten(arguments);

        // Assert
        Assert.True(arguments.Length > McpJsonShortener.MaxLength);
        Assert.Equal(name, result["name"]!.GetValue<string>());
        Assert.Null(note);
    }

    // A subclass sets its own limits, and the note names them.
    [Fact]
    public void ShortenArguments_Should_UseTheLimitsOfASubclass()
    {
        // Arrange
        var arguments = new JsonObject { ["ids"] = new JsonArray("a1", "a2", "a3", "a4", "a5", "a6", "a7"), ["comment"] = new string('c', 100) }.ToJsonString();

        // Act
        var (result, note) = new SmallLimitsShortener().ShortenArguments(CreateChange(arguments), isApprover: true);

        // Assert: 7 ids are more than 4 and a half, and 100 letters more than 10 and a tenth
        Assert.Equal(["a1", "a2", "a3", "a4"], result["ids"]!["first"]!.AsArray().Select(x => x!.GetValue<string>()));
        Assert.Equal("cccccccccc...", result["comment"]!.GetValue<string>());
        Assert.StartsWith(string.Create(CultureInfo.InvariantCulture,
            $"The arguments are {arguments.Length} characters, more than the 120 shown whole, so they are shortened. Lists of more " +
            $"than 6 items are replaced by their first 4, "), note);
        Assert.Contains("Texts of more than 11 characters show their first 10 and end with \"...\".", note);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void ShortenArguments_Should_ShowNothing_When_ThereAreNoArguments(string arguments)
    {
        // Act
        var (result, note) = Shorten(arguments);

        // Assert
        Assert.Null(result);
        Assert.Null(note);
    }

    // A job's result is shown whole up to 16 KB too, and shortened over it.
    [Theory]
    [InlineData(McpJsonShortener.MaxLength, false)]
    [InlineData(McpJsonShortener.MaxLength + 1, true)]
    public void ShortenResult_Should_ShowTheResultWhole_When_ItIsNoLongerThan16Kb(int length, bool shortened)
    {
        // Arrange: a message that makes the result exactly as long as asked
        var message = new string('m', length - "{\"message\":\"\"}".Length);
        var job = new McpJob { Result = $"{{\"message\":\"{message}\"}}" };

        // Act
        var (result, note) = CreateShortener().ShortenResult(job);

        // Assert
        Assert.Equal(length, job.Result.Length);
        Assert.Equal(shortened, note != null);
        Assert.Equal(shortened ? $"{message[..50]}..." : message, result["message"]!.GetValue<string>());
    }

    // The result of a bulk job that refused 2,000 rows: its counts stay, the refused rows show the first 20 of them, and the
    // note says so, by the rules of the arguments, with nothing about where the result is whole: no tool or screen shows it.
    [Fact]
    public void ShortenResult_Should_TruncateTheLongListsOfTheResult_AndSayWhatWasShortened()
    {
        // Arrange
        var refused = Enumerable.Range(1, 2000).Select(x => (JsonNode)new JsonObject
        {
            ["row"] = x,
            ["sku"] = $"SKU-{x:0000}",
            ["reason"] = "The category Outdoor Jackets was not found.",
        }).ToArray();
        var job = new McpJob { Result = new JsonObject { ["row_count"] = 2500, ["created"] = 500, ["refused"] = new JsonArray(refused) }.ToJsonString() };

        // Act
        var (result, note) = CreateShortener().ShortenResult(job);

        // Assert
        Assert.Equal((2500, 500), (result["row_count"]!.GetValue<int>(), result["created"]!.GetValue<int>()));
        Assert.Equal((2000, 20, "SKU-0001"), (result["refused"]!["items"]!.GetValue<int>(), result["refused"]!["first"]!.AsArray().Count,
            result["refused"]!["first"]![0]!["sku"]!.GetValue<string>()));
        Assert.Equal(string.Create(CultureInfo.InvariantCulture,
            $"The result is {job.Result.Length:N0} characters, more than the 16,384 shown whole, so it is shortened. {ListsSentence}refused."), note);
    }

    // A result that is a list is shortened as a list, and the note names it as the answer does: result.
    [Fact]
    public void ShortenResult_Should_NameAListAtTheTop_AsTheResult()
    {
        // Arrange
        var job = new McpJob { Result = ToList(GetPromotionIds(2000)).ToJsonString() };

        // Act
        var (result, note) = CreateShortener().ShortenResult(job);

        // Assert
        Assert.Equal((2000, 20), (result["items"]!.GetValue<int>(), result["first"]!.AsArray().Count));
        Assert.EndsWith($"{ListsSentence}result.", note);
    }

    [Fact]
    public void ShortenResult_Should_ShowNothing_When_TheJobRecordedNoResult()
    {
        // Act
        var (result, note) = CreateShortener().ShortenResult(new McpJob());

        // Assert
        Assert.Null(result);
        Assert.Null(note);
    }

    private static (JsonNode Arguments, string Note) Shorten(string arguments)
    {
        return CreateShortener().ShortenArguments(CreateChange(arguments), isApprover: true);
    }

    // The shortener at the tests' time, 2026-01-01
    private static McpJsonShortener CreateShortener()
    {
        return new McpJsonShortener(new TestTimeProvider());
    }

    // A pending change that expires a day after the tests' time
    private static McpPendingChange CreateChange(string arguments, string status = McpPendingChangeStatus.Pending)
    {
        return new McpPendingChange { Arguments = arguments, Status = status, ExpirationDate = new DateTime(2026, 1, 2, 0, 0, 0, DateTimeKind.Utc) };
    }

    private static string[] GetPromotionIds(int count)
    {
        return Enumerable.Range(1, count).Select(x => $"promotion-{x:0000}").ToArray();
    }

    private static JsonArray ToList(string[] values)
    {
        return new JsonArray(values.Select(x => (JsonNode)x).ToArray());
    }

    // A solution's limits: JSON of up to 120 characters whole, a list of up to 6 items, a text of up to 11 characters.
    private sealed class SmallLimitsShortener() : McpJsonShortener(new TestTimeProvider())
    {
        protected override int Limit => 120;

        protected override int MaxListItems => 4;

        protected override int MaxTextLength => 10;
    }
}
