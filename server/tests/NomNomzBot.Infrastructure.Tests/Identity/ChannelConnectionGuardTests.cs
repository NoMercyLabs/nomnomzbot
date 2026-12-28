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
using NomNomzBot.Infrastructure.Platform.Persistence.Interceptors;

namespace NomNomzBot.Infrastructure.Tests.Identity;

/// <summary>
/// <see cref="PlatformConnectionInterceptor"/> sees only what goes through <c>SaveChangesAsync</c>. These tests
/// keep the two other ways to write a channel out of the source.
/// </summary>
public sealed partial class ChannelConnectionGuardTests
{
    [GeneratedRegex(@"SetProperty\(\s*\w+\s*=>\s*\w+\.(\w+)", RegexOptions.None, 1000)]
    private static partial Regex SetColumn();

    [GeneratedRegex(@"\bChannels\b|Set<Channel>", RegexOptions.None, 1000)]
    private static partial Regex ChannelTable();

    private static IEnumerable<(string File, string Text)> Sources() =>
        Directory
            .EnumerateFiles(ServerSourceTree.Root(), "*.cs", SearchOption.AllDirectories)
            .Where(path => !path.Contains("Migrations", StringComparison.Ordinal))
            .Select(path => (Path.GetFileName(path), File.ReadAllText(path)));

    [Fact]
    public void No_direct_update_of_a_channel_sets_a_column_its_connection_copies()
    {
        List<(string File, string Column)> direct =
        [
            .. from source in Sources()
            from statement in source.Text.Split(';')
            where
                statement.Contains("ExecuteUpdate", StringComparison.Ordinal)
                && ChannelTable().IsMatch(statement)
            from Match set in SetColumn().Matches(statement)
            select (source.File, set.Groups[1].Value),
        ];

        direct.Should().Contain(("ChannelPurgeService.cs", "Enabled"), "the scan finds updates");
        direct
            .Where(update => PlatformConnectionInterceptor.Watched.Contains(update.Column))
            .Should()
            .BeEmpty();
    }

    [Fact]
    public void Nothing_saves_without_the_async_call_the_interceptor_listens_to() =>
        Sources()
            .Where(source => source.Text.Contains(".SaveChanges(", StringComparison.Ordinal))
            .Select(source => source.File)
            .Should()
            .BeEmpty();
}
