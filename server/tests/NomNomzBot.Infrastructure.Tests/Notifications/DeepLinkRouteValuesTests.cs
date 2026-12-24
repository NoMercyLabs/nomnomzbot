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

namespace NomNomzBot.Infrastructure.Tests.Notifications;

/// <summary>
/// Every deep link an attention item can carry comes from <c>DeepLinkRoutes</c>. The dashboard test reads
/// that one file and fails when its router has no page for an address, so no producer may write its own.
/// </summary>
public sealed class DeepLinkRouteValuesTests
{
    // The bot sign-in notices are rebuilt on their own branch; their addresses are in DeepLinkRoutes.
    private static readonly string[] OwnedElsewhere =
    [
        "BotNotModeratorSource.cs",
        "BotSendRefusedSource.cs",
        "DeadIntegrationTokenSource.cs",
    ];

    [Fact]
    public void NoProducerWritesItsOwnDeepLink()
    {
        string[] files = Directory.GetFiles(
            NotificationsDirectory(),
            "*.cs",
            SearchOption.AllDirectories
        );

        List<string> assignments =
        [
            .. files
                .Where(file => !OwnedElsewhere.Contains(Path.GetFileName(file)))
                .SelectMany(file =>
                    Regex
                        .Matches(File.ReadAllText(file), @"DeepLinkRoute:\s*([^,]*),")
                        .Select(match => match.Groups[1].Value)
                ),
        ];

        assignments
            .Should()
            .NotBeEmpty("the producers must be found for this check to mean anything");
        assignments.Where(assignment => assignment.Contains('"')).Should().BeEmpty();
    }

    // A positional address would slip past the check above, so every producer names the argument.
    [Fact]
    public void EveryProducerNamesItsDeepLink()
    {
        string[] sources = Directory.GetFiles(
            Path.Combine(NotificationsDirectory(), "Sources"),
            "*Source.cs"
        );

        List<string?> unnamed =
        [
            .. sources
                .Where(file => !File.ReadAllText(file).Contains("DeepLinkRoute:"))
                .Select(Path.GetFileName),
        ];

        sources.Should().NotBeEmpty("the producers must be found for this check to mean anything");
        unnamed.Should().BeEmpty();
    }

    private static string NotificationsDirectory()
    {
        DirectoryInfo? directory = new(AppContext.BaseDirectory);
        while (directory is not null)
        {
            string source = Path.Combine(directory.FullName, "server", "src");
            if (Directory.Exists(source))
                return Path.Combine(source, "NomNomzBot.Infrastructure", "Notifications");
            directory = directory.Parent;
        }

        throw new InvalidOperationException(
            $"Could not locate the repository root from {AppContext.BaseDirectory}."
        );
    }
}
