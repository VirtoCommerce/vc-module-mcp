using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace VirtoCommerce.MCP.Testing;

/// <summary>
/// The README.md of a toolset module, which writes down the permissions of its role in a ```json list under a heading. A
/// test compares the list with the code, so the two cannot drift. A '#' inside a code block starts no heading.
/// </summary>
/// <example>
/// <code>
/// [Fact]
/// public void TheReadme_ListsThePermissionsStoreDeclares() =>
///     McpReadme.Find().VerifyPermissions("### The role", StoreAdministratorRoleDeclaration.Create().Permissions.Select(x => x.Name));
/// </code>
/// </example>
public sealed class McpReadme
{
    private const string Fence = "```";
    private const string JsonFence = Fence + "json";

    private readonly List<(string Text, bool InCode)> _lines = [];

    public McpReadme(string markdown)
    {
        ArgumentNullException.ThrowIfNull(markdown);

        var inCode = false;
        foreach (var line in markdown.ReplaceLineEndings("\n").Split('\n'))
        {
            var text = line.Trim();
            var isFence = text.StartsWith(Fence, StringComparison.Ordinal);
            _lines.Add((text, inCode || isFence));
            inCode ^= isFence;
        }
    }

    // README.md beside the first solution at or above the folder, the test's by default: the README of the repository under
    // test.
    public static McpReadme Find(string folder = null)
    {
        var start = folder ?? AppContext.BaseDirectory;

        for (var directory = new DirectoryInfo(start); directory != null; directory = directory.Parent)
        {
            if (directory.EnumerateFiles("*.sln").Any() || directory.EnumerateFiles("*.slnx").Any())
            {
                return new McpReadme(File.ReadAllText(Path.Combine(directory.FullName, "README.md")));
            }
        }

        throw new InvalidOperationException($"No folder at or above '{start}' holds a solution.");
    }

    // The section under the first such heading, after the parent heading and within its section when one is given: the
    // text up to the section's first ```json block, and the permissions the block lists. A section ends at the next heading
    // of its level or above.
    public McpReadmeSection GetSection(string heading, string parentHeading = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(heading);

        var from = 0;
        var to = _lines.Count;
        var under = string.Empty;

        if (parentHeading != null)
        {
            var parent = FindHeading(parentHeading, from, to);
            if (parent < 0)
            {
                throw new InvalidOperationException($"README.md has no '{parentHeading}' heading.");
            }

            from = parent + 1;
            to = GetSectionEnd(parent);
            under = $" under '{parentHeading}'";
        }

        var start = FindHeading(heading, from, to);
        if (start < 0)
        {
            throw new InvalidOperationException($"README.md has no '{heading}' heading{under}.");
        }

        var (open, close) = FindJsonBlock(start + 1, GetSectionEnd(start));
        if (open < 0)
        {
            throw new InvalidOperationException($"README.md has no closed ```json block under '{heading}'{under}.");
        }

        var json = string.Join('\n', _lines.Skip(open + 1).Take(close - open - 1).Select(x => x.Text));

        return new McpReadmeSection
        {
            Heading = heading,
            Text = string.Join(' ', _lines.Skip(start + 1).Take(open - start - 1).Select(x => x.Text).Where(x => x.Length > 0)),
            Permissions = JsonSerializer.Deserialize<List<string>>(json),
        };
    }

    // Throws unless the json block under the heading lists exactly these permissions, each once, as written and in any
    // order: the message names what the README lists that the code does not, the other way round, and what it lists twice.
    public void VerifyPermissions(string heading, IEnumerable<string> permissions, string parentHeading = null)
    {
        ArgumentNullException.ThrowIfNull(permissions);

        var expected = permissions.ToList();
        var listed = GetSection(heading, parentHeading).Permissions;
        var notInCode = listed.Except(expected, StringComparer.Ordinal).ToList();
        var notListed = expected.Except(listed, StringComparer.Ordinal).ToList();
        var listedTwice = listed.GroupBy(x => x, StringComparer.Ordinal).Where(x => x.Count() > 1).Select(x => x.Key).ToList();

        if (notInCode.Count > 0 || notListed.Count > 0 || listedTwice.Count > 0)
        {
            throw new InvalidOperationException(
                $"The json block under '{heading}' in README.md differs from the code. In README.md, not in the code: [{string.Join(", ", notInCode)}]. " +
                $"In the code, not in README.md: [{string.Join(", ", notListed)}]. Listed more than once in README.md: [{string.Join(", ", listedTwice)}].");
        }
    }

    private int FindHeading(string heading, int from, int to)
    {
        var text = heading.Trim();

        for (var i = from; i < to; i++)
        {
            if (!_lines[i].InCode && _lines[i].Text == text)
            {
                return i;
            }
        }

        return -1;
    }

    private int GetSectionEnd(int heading)
    {
        var level = GetHeadingLevel(_lines[heading].Text);

        for (var i = heading + 1; i < _lines.Count; i++)
        {
            var lineLevel = _lines[i].InCode ? 0 : GetHeadingLevel(_lines[i].Text);
            if (lineLevel > 0 && lineLevel <= level)
            {
                return i;
            }
        }

        return _lines.Count;
    }

    // The first ```json block between the lines: the line that opens it and the one that closes it. A section starts outside
    // code, so a fence there opens a block and the next fence closes it.
    private (int Open, int Close) FindJsonBlock(int from, int to)
    {
        for (var i = from; i < to; i++)
        {
            if (!_lines[i].Text.StartsWith(Fence, StringComparison.Ordinal))
            {
                continue;
            }

            var close = i + 1;
            while (close < to && !_lines[close].Text.StartsWith(Fence, StringComparison.Ordinal))
            {
                close++;
            }

            if (close >= to)
            {
                break;
            }

            if (_lines[i].Text == JsonFence)
            {
                return (i, close);
            }

            i = close;
        }

        return (-1, -1);
    }

    // "### The role" is a heading of level 3; a line that does not start with '#' and a space after them is none (0).
    private static int GetHeadingLevel(string text)
    {
        var level = text.TakeWhile(x => x == '#').Count();

        return level > 0 && text.Length > level && text[level] == ' ' ? level : 0;
    }
}
