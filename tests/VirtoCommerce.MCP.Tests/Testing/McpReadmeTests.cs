using System;
using System.IO;
using VirtoCommerce.MCP.Testing;
using Xunit;

namespace VirtoCommerce.MCP.Tests.Testing;

// The README check of a toolset module's tests: the ```json block of permissions under a heading, compared with the code.
[Trait("Category", "Unit")]
public class McpReadmeTests
{
    private const string Readme = """
        # A module

        ```text
        ### The role
        ```

        ## Agents

        ### The role

        Holds the store's permissions.

        ```json
        ["store:read", "store:update"]
        ```

        ### Without a block

        Text only.

        ### Other

        ```text
        ["not", "these"]
        ```

        ```json
        ["other:read"]
        ```

        #### Content author

        ```json
        ["content:early"]
        ```

        ### Production setup

        #### Content author

        Writes the pages.

        ```json
        ["content:read"]
        ```
        """;

    // The heading in the code block above is an example, not the section; a code block of another language is passed over.
    [Fact]
    public void GetSection_Should_ReadTheTextAndTheJsonBlock_UnderTheHeading()
    {
        // Arrange
        var readme = new McpReadme(Readme);

        // Act
        var section = readme.GetSection("### The role");
        var other = readme.GetSection("### Other");

        // Assert
        Assert.Equal("Holds the store's permissions.", section.Text);
        Assert.Equal(["store:read", "store:update"], section.Permissions);
        Assert.Equal(["other:read"], other.Permissions);
    }

    // The block under the next heading belongs to that section.
    [Fact]
    public void GetSection_Should_Throw_WhenItsSectionHasNoJsonBlock()
    {
        // Act
        var exception = Assert.Throws<InvalidOperationException>(() => new McpReadme(Readme).GetSection("### Without a block"));

        // Assert
        Assert.Contains("'### Without a block'", exception.Message);
    }

    // The first such heading after the parent heading, within the parent's section.
    [Fact]
    public void GetSection_Should_FindTheHeading_UnderItsParent()
    {
        // Arrange
        var readme = new McpReadme(Readme);

        // Act
        var first = readme.GetSection("#### Content author");
        var underParent = readme.GetSection("#### Content author", parentHeading: "### Production setup");

        // Assert
        Assert.Equal(["content:early"], first.Permissions);
        Assert.Equal(("Writes the pages.", "content:read"), (underParent.Text, Assert.Single(underParent.Permissions)));
        Assert.Throws<InvalidOperationException>(() => readme.GetSection("#### Content author", parentHeading: "### Without a block"));
    }

    [Fact]
    public void VerifyPermissions_Should_Pass_WhenTheBlockListsThePermissions_InAnyOrder()
    {
        // Act & Assert
        new McpReadme(Readme).VerifyPermissions("### The role", ["store:update", "store:read"]);
    }

    // Either way: what the README lists that the code does not, or what the code gives that the README lacks.
    [Fact]
    public void VerifyPermissions_Should_Throw_WhenEitherListHasOneTheOtherLacks()
    {
        // Arrange
        var readme = new McpReadme(Readme);

        // Act & Assert
        Assert.Throws<InvalidOperationException>(() => readme.VerifyPermissions("### The role", ["store:read"]));
        Assert.Throws<InvalidOperationException>(() => readme.VerifyPermissions("### The role", ["store:read", "store:update", "store:delete"]));
    }

    // As written: a permission in another case differs too.
    [Fact]
    public void VerifyPermissions_Should_NameWhatTheReadmeAndTheCodeList_OneWithoutTheOther()
    {
        // Act
        var exception = Assert.Throws<InvalidOperationException>(() => new McpReadme(Readme).VerifyPermissions("### The role", ["STORE:READ", "store:update"]));

        // Assert
        Assert.Contains("In README.md, not in the code: [store:read]", exception.Message);
        Assert.Contains("In the code, not in README.md: [STORE:READ]", exception.Message);
    }

    // Each once: a README that lists a permission twice differs from the role, which holds it once.
    [Fact]
    public void VerifyPermissions_Should_Throw_WhenTheBlockListsAPermissionTwice()
    {
        // Arrange
        var readme = new McpReadme("""
            ### The role

            ```json
            ["store:read", "store:update", "store:read"]
            ```
            """);

        // Act
        var exception = Assert.Throws<InvalidOperationException>(() => readme.VerifyPermissions("### The role", ["store:read", "store:update"]));

        // Assert
        Assert.Contains("Listed more than once in README.md: [store:read]", exception.Message);
    }

    // The README of the repository: beside the first solution at or above the test's folder.
    [Fact]
    public void Find_Should_ReadTheReadme_BesideTheSolutionAboveTheFolder()
    {
        // Arrange
        var root = Directory.CreateTempSubdirectory("mcp-readme-");
        try
        {
            File.WriteAllText(Path.Combine(root.FullName, "Module.sln"), string.Empty);
            File.WriteAllText(Path.Combine(root.FullName, "README.md"), "### The role\n\n```json\n[\"items:read\"]\n```\n");
            var testFolder = root.CreateSubdirectory(Path.Combine("tests", "bin"));

            // Act
            var section = McpReadme.Find(testFolder.FullName).GetSection("### The role");

            // Assert
            Assert.Equal(["items:read"], section.Permissions);
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }
}
