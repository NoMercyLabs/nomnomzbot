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

using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using NomNomzBot.Domain.Identity;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Infrastructure.Content.Identity;
using NomNomzBot.Infrastructure.Music;

namespace NomNomzBot.Infrastructure.Tests.Identity;

/// <summary>
/// A seeded permission shows on the Permissions screen, so a broadcaster can set its level and hand it to a
/// person. A key that no route or service reads would change nothing: every seeded key must have a reader.
/// </summary>
public sealed class ActionKeyHasAJobTests
{
    // These files list keys, they do not check them.
    private static readonly string[] CatalogueFiles =
    [
        "ActionDefinitionSeeder.cs",
        "BotManagerBundle.cs",
        "ModeratorViewActions.cs",
    ];

    [Fact]
    public async Task Every_seeded_action_key_is_read_by_the_server()
    {
        AuthDbContext db = AuthTestBuilder.NewContext();
        await new ActionDefinitionSeeder(db).SeedAsync();
        await db.SaveChangesAsync();
        List<string> seeded = await db
            .ActionDefinitions.Select(action => action.ActionKey)
            .ToListAsync();

        List<string> sources =
        [
            .. Directory
                .EnumerateFiles(ServerSourceTree.Root(), "*.cs", SearchOption.AllDirectories)
                .Where(path => !path.Contains("Migrations", StringComparison.Ordinal))
                .Where(path => !CatalogueFiles.Contains(Path.GetFileName(path)))
                .Select(File.ReadAllText),
        ];
        // Read through a constant or a built string, so no source file holds the quoted key.
        string[] readWithoutLiteral =
        [
            BotManagerBundle.Key,
            SongRequestSourceAccess.ActionKeyFor(AuthEnums.IntegrationProvider.Spotify),
            SongRequestSourceAccess.ActionKeyFor(AuthEnums.IntegrationProvider.YouTube),
        ];

        List<string> unread =
        [
            .. seeded
                .Except(readWithoutLiteral)
                .Where(key =>
                    !sources.Any(source => source.Contains($"\"{key}\"", StringComparison.Ordinal))
                ),
        ];

        unread.Should().BeEmpty("a permission no code reads must leave the catalogue");
    }
}
