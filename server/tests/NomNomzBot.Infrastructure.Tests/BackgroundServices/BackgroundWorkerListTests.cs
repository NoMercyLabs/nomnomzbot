// -----------------------------------------------------------------------------
//  Copyright (c) NoMercy Labs.
//
//  This file is part of NomNomzBot. You may use, change and share it for free,
//  for any noncommercial purpose, under the PolyForm Noncommercial License
//  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
//  See LICENSE for details, and TRADEMARKS.md for the name and logo.
//
//  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
// -----------------------------------------------------------------------------

using System.Text.RegularExpressions;
using FluentAssertions;

namespace NomNomzBot.Infrastructure.Tests.BackgroundServices;

/// <summary>
/// Every background worker is on the list in <c>.claude/docs/design/background-workers-run-once.md</c> and is
/// marked guarded, safe or list only. A new worker that is not on the list fails here, so nobody adds a job that
/// runs twice during a blue/green deploy without looking at it (WP-XTR-57).
/// </summary>
public sealed partial class BackgroundWorkerListTests
{
    private const string ListPath = ".claude/docs/design/background-workers-run-once.md";

    private static readonly string[] Marks = ["Guarded", "Safe", "List only"];

    [GeneratedRegex(
        @"\bclass\s+\w+\b[^{;]*?[:,]\s*(?:BackgroundService|IHostedService)\b",
        RegexOptions.None,
        matchTimeoutMilliseconds: 5000
    )]
    private static partial Regex WorkerDeclaration();

    [GeneratedRegex(
        @"^## (?<mark>Guarded|Safe|List only) \((?<count>\d+)\)\s*$",
        RegexOptions.None,
        matchTimeoutMilliseconds: 1000
    )]
    private static partial Regex MarkHeading();

    [GeneratedRegex(@"^- (?<path>[\w/]+\.cs)\b", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex WorkerLine();

    [Fact]
    public void Every_worker_in_the_source_is_on_the_list_with_one_mark()
    {
        List<string> listed = ReadList().SelectMany(section => section.Value).ToList();
        List<string> found = FindWorkerFiles();

        found.Should().NotBeEmpty();
        found
            .Except(listed)
            .Should()
            .BeEmpty("a worker that is not on the list was never checked for a deploy overlap");
        listed
            .Except(found)
            .Should()
            .BeEmpty("a listed file that is not a worker any more is stale");
        listed.Should().OnlyHaveUniqueItems("a worker has one mark");
    }

    [Fact]
    public void The_list_has_no_worker_left_to_do_and_its_counts_are_true()
    {
        string text = File.ReadAllText(Path.Combine(RepositoryRoot(), ListPath));
        text.Should().NotContain("## To do");

        Dictionary<string, List<string>> sections = ReadList();
        sections.Keys.Should().BeEquivalentTo(Marks);
    }

    [Fact]
    public void A_listed_guarded_worker_takes_the_gate_or_the_lease()
    {
        string sourceRoot = Path.Combine(RepositoryRoot(), "server", "src");
        List<string> withoutGate = ReadList()["Guarded"]
            .Where(path =>
                !File.ReadAllText(PathOf(sourceRoot, path))
                    .Contains("IActiveInstanceGate", StringComparison.Ordinal)
                && !File.ReadAllText(PathOf(sourceRoot, path))
                    .Contains("IRunOnceGuard", StringComparison.Ordinal)
            )
            .ToList();

        withoutGate
            .Should()
            .BeEmpty("a worker marked guarded must stand down through the gate or take the lease");
    }

    private static Dictionary<string, List<string>> ReadList()
    {
        string[] lines = File.ReadAllLines(Path.Combine(RepositoryRoot(), ListPath));
        Dictionary<string, List<string>> sections = [];
        string? current = null;
        foreach (string line in lines)
        {
            Match heading = MarkHeading().Match(line);
            if (heading.Success)
            {
                current = heading.Groups["mark"].Value;
                sections[current] = [];
                continue;
            }

            if (line.StartsWith("## ", StringComparison.Ordinal))
                current = null;

            Match worker = WorkerLine().Match(line);
            if (current is not null && worker.Success)
                sections[current].Add(worker.Groups["path"].Value);
        }

        foreach (string line in lines)
        {
            Match heading = MarkHeading().Match(line);
            if (heading.Success)
                sections[heading.Groups["mark"].Value]
                    .Count.Should()
                    .Be(int.Parse(heading.Groups["count"].Value), $"the count in '{line}'");
        }

        return sections;
    }

    private static List<string> FindWorkerFiles()
    {
        string sourceRoot = Path.Combine(RepositoryRoot(), "server", "src");
        return Directory
            .EnumerateFiles(sourceRoot, "*.cs", SearchOption.AllDirectories)
            .Where(file => !IsBuildOutput(file))
            .Where(file => WorkerDeclaration().IsMatch(File.ReadAllText(file)))
            .Select(file => ListedPath(sourceRoot, file))
            .Order(StringComparer.Ordinal)
            .ToList();
    }

    private static bool IsBuildOutput(string file) =>
        file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
        || file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}");

    // The list names a file as "Infrastructure/Music/X.cs": the project folder without its "NomNomzBot." prefix.
    private static string ListedPath(string sourceRoot, string file)
    {
        string relative = Path.GetRelativePath(sourceRoot, file).Replace('\\', '/');
        return relative["NomNomzBot.".Length..];
    }

    private static string PathOf(string sourceRoot, string listed) =>
        Path.Combine(sourceRoot, "NomNomzBot." + listed);

    private static string RepositoryRoot()
    {
        DirectoryInfo? directory = new(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, ListPath)))
            directory = directory.Parent;

        return directory?.FullName
            ?? throw new DirectoryNotFoundException($"{ListPath} was not found above the test.");
    }
}
