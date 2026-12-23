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

using System.Text.Json;
using System.Text.RegularExpressions;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using NomNomzBot.Infrastructure.Content.Identity;

namespace NomNomzBot.Infrastructure.Tests.Identity;

/// <summary>
/// The person who hands out a permission reads what it allows. Every seeded channel action and platform
/// permission has a plain description, and the dashboard has words for it in every language. The keys come
/// from the seeders themselves, so a new key cannot be left out of this test.
/// </summary>
public sealed partial class PermissionWordsTests
{
    [GeneratedRegex("[^a-zA-Z0-9]+")]
    private static partial Regex NonSlugCharacters();

    [Fact]
    public async Task Every_seeded_key_has_a_description()
    {
        Dictionary<string, string?> channel = await ChannelDescriptionsAsync();
        Dictionary<string, string?> platform = await PlatformDescriptionsAsync();

        channel
            .Concat(platform)
            .Where(entry => string.IsNullOrWhiteSpace(entry.Value))
            .Select(entry => entry.Key)
            .Should()
            .BeEmpty();
    }

    [Fact]
    public async Task The_english_words_on_the_dashboard_are_the_seeded_descriptions()
    {
        using JsonDocument permissions = PermissionsWords("en");
        using JsonDocument admin = AdminWords("en");

        Dictionary<string, string?> channel = await ChannelDescriptionsAsync();
        Dictionary<string, string?> platform = await PlatformDescriptionsAsync();

        Shown(permissions, "dashboard.settings.permissions.about", channel).Should().Equal(channel);
        Shown(admin, "dashboard.admin.access.permissionAbout", platform).Should().Equal(platform);
    }

    [Fact]
    public async Task Every_seeded_key_has_a_dutch_text()
    {
        using JsonDocument permissions = PermissionsWords("nl");
        using JsonDocument admin = AdminWords("nl");

        Shown(permissions, "dashboard.settings.permissions.about", await ChannelDescriptionsAsync())
            .Concat(
                Shown(
                    admin,
                    "dashboard.admin.access.permissionAbout",
                    await PlatformDescriptionsAsync()
                )
            )
            .Where(entry => entry.Value is null)
            .Select(entry => entry.Key)
            .Should()
            .BeEmpty();
    }

    private static JsonDocument PermissionsWords(string language) =>
        DashboardWords.Read(
            "views",
            "dashboard",
            "settings",
            "permissions",
            "i18n",
            $"{language}.json"
        );

    private static JsonDocument AdminWords(string language) =>
        DashboardWords.Read("views", "dashboard", "admin", "i18n", $"{language}.json");

    // The dashboard files each sentence under the key with every separator turned into an underscore.
    private static Dictionary<string, string?> Shown(
        JsonDocument words,
        string block,
        Dictionary<string, string?> seeded
    ) =>
        seeded.Keys.ToDictionary(
            key => key,
            key =>
                DashboardWords.At(
                    words.RootElement,
                    $"{block}.{NonSlugCharacters().Replace(key, "_")}"
                )
        );

    private static async Task<Dictionary<string, string?>> ChannelDescriptionsAsync()
    {
        AuthDbContext db = AuthTestBuilder.NewContext();
        await new ActionDefinitionSeeder(db).SeedAsync();
        await db.SaveChangesAsync();
        return await db.ActionDefinitions.ToDictionaryAsync(
            action => action.ActionKey,
            action => action.Description
        );
    }

    private static async Task<Dictionary<string, string?>> PlatformDescriptionsAsync()
    {
        AuthDbContext db = AuthTestBuilder.NewContext();
        await new IamCatalogSeeder(db).SeedAsync();
        await db.SaveChangesAsync();
        return await db.IamPermissions.ToDictionaryAsync(
            permission => permission.Key,
            permission => permission.Description
        );
    }
}
