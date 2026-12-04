using System;
using System.Runtime.Loader;
using System.Text.Json;
using System.Text.Json.Serialization;
using VirtoCommerce.MCP.Core;
using Xunit;

namespace VirtoCommerce.MCP.Tests;

// How a tool reads an object an agent sends: with the names the agent sees, and a field the object does not have refused,
// with the field's name told from the refusal in one place.
[Trait("Category", "Unit")]
public class McpSerializationTests
{
    [Fact]
    public void StrictOptions_Should_ReadTheNamesTheAgentSees()
    {
        // Act
        var center = JsonSerializer.Deserialize<CenterInput>("""{"display_name":"Main","postal_code":"10115"}""", McpSerialization.StrictOptions);

        // Assert
        Assert.Equal(("Main", "10115"), (center.DisplayName, center.PostalCode));
    }

    // A misspelled field is refused, not ignored, and the refusal names it.
    [Fact]
    public void StrictOptions_Should_RefuseAFieldTheObjectDoesNotHave()
    {
        // Act
        var exception = Assert.Throws<JsonException>(() =>
            JsonSerializer.Deserialize<CenterInput>("""{"display_name":"Main","colour":"red"}""", McpSerialization.StrictOptions));

        // Assert
        Assert.True(McpSerialization.TryGetUnmappedMember(exception, out var name));
        Assert.Equal("colour", name);
    }

    // The answers' options still skip such a field: only reading what an agent sends is strict.
    [Fact]
    public void Options_Should_StillSkipAFieldTheObjectDoesNotHave()
    {
        // Act
        var center = JsonSerializer.Deserialize<CenterInput>("""{"display_name":"Main","colour":"red"}""", McpSerialization.Options);

        // Assert
        Assert.Equal("Main", center.DisplayName);
    }

    // A module cannot change them for the others, even before their first use, which locks options too: so they are read
    // in a fresh copy of the assembly, which nothing has used yet.
    [Fact]
    public void StrictOptions_Should_BeReadOnly_BeforeTheirFirstUse()
    {
        // Arrange
        var context = new AssemblyLoadContext(nameof(StrictOptions_Should_BeReadOnly_BeforeTheirFirstUse), isCollectible: true);

        try
        {
            var serialization = context.LoadFromAssemblyPath(typeof(McpSerialization).Assembly.Location).GetType(typeof(McpSerialization).FullName!)!;

            // Act
            var options = (JsonSerializerOptions)serialization.GetProperty(nameof(McpSerialization.StrictOptions))!.GetValue(null)!;

            // Assert
            Assert.True(options.IsReadOnly);
            Assert.Throws<InvalidOperationException>(() => options.UnmappedMemberHandling = JsonUnmappedMemberHandling.Skip);
        }
        finally
        {
            context.Unload();
        }
    }

    // The field of a nested object is named as well, and so is a field whose name holds a quote.
    [Theory]
    [InlineData("""{"address":{"line1":"Main St","colour":"red"}}""", "colour")]
    [InlineData("""{"it's":1}""", "it's")]
    public void TryGetUnmappedMember_Should_TellTheNameOfTheRefusedField(string json, string expected)
    {
        // Arrange
        var exception = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<CenterInput>(json, McpSerialization.StrictOptions));

        // Act
        var refused = McpSerialization.TryGetUnmappedMember(exception, out var name);

        // Assert
        Assert.True(refused);
        Assert.Equal(expected, name);
    }

    // A value of the wrong kind is another error, which names no field.
    [Fact]
    public void TryGetUnmappedMember_Should_BeFalse_For_AValueOfTheWrongKind()
    {
        // Arrange
        var exception = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<CenterInput>("""{"capacity":"large"}""", McpSerialization.StrictOptions));

        // Act
        var refused = McpSerialization.TryGetUnmappedMember(exception, out var name);

        // Assert
        Assert.False(refused);
        Assert.Null(name);
    }

    private sealed class CenterInput
    {
        public string DisplayName { get; set; }

        public string PostalCode { get; set; }

        public int? Capacity { get; set; }

        public AddressInput Address { get; set; }
    }

    private sealed class AddressInput
    {
        public string Line1 { get; set; }
    }
}
