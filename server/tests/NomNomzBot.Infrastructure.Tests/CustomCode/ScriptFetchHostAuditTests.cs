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
using NomNomzBot.Infrastructure.CustomCode;
using NomNomzBot.Infrastructure.Tests.Identity;

namespace NomNomzBot.Infrastructure.Tests.CustomCode;

/// <summary>
/// WP-XTR-06, the read-only count: before script web calls obey a channel's allowed-hosts list, this names every
/// saved script whose live version calls a literal https host that is not on its own channel's enabled list. It
/// changes nothing in the database.
/// </summary>
public sealed class ScriptFetchHostAuditTests
{
    internal static readonly Guid ChannelA = Guid.Parse("019f4b00-0000-7000-8000-00000000a001");
    internal static readonly Guid ChannelB = Guid.Parse("019f4b00-0000-7000-8000-00000000b001");

    // Shared with the backfill and inbox-notice tests: weather (A) and jokes (B) call unlisted hosts.
    internal static async Task<AuthDbContext> SeedAsync()
    {
        AuthDbContext db = AuthTestBuilder.NewContext();
        AddScript(
            db,
            ChannelA,
            "weather",
            "const r = await fetch('https://api.weather.example/today?city=x');"
                + " await fetch(\"https://listed.example/a\");"
        );
        AddScript(db, ChannelA, "local", "const r = await fetch(url);");
        AddScript(
            db,
            ChannelB,
            "jokes",
            "await NomNomz.api.http('https://jokes.example/random'); await fetch('https://API.Weather.example/x');"
        );
        db.HttpEgressAllowlists.Add(
            new()
            {
                BroadcasterId = ChannelA,
                Fqdn = "listed.example",
                IsEnabled = true,
            }
        );
        db.HttpEgressAllowlists.Add(
            new()
            {
                BroadcasterId = ChannelB,
                Fqdn = "jokes.example",
                IsEnabled = false,
            }
        );
        await db.SaveChangesAsync();
        return db;
    }

    internal static void AddScript(AuthDbContext db, Guid channel, string name, string source)
    {
        Guid scriptId = Guid.CreateVersion7();
        Guid versionId = Guid.CreateVersion7();
        db.CodeScripts.Add(
            new()
            {
                Id = scriptId,
                BroadcasterId = channel,
                Name = name,
                CurrentVersionId = versionId,
            }
        );
        db.CodeScriptVersions.Add(
            new()
            {
                Id = versionId,
                CodeScriptId = scriptId,
                BroadcasterId = channel,
                Version = 1,
                SourceCode = source,
            }
        );
    }

    [Fact]
    public async Task Names_each_script_and_host_that_is_not_on_its_own_channels_enabled_list()
    {
        AuthDbContext db = await SeedAsync();

        IReadOnlyList<UnlistedScriptHost> unlisted = await new ScriptFetchHostAudit(
            db
        ).FindUnlistedAsync(CancellationToken.None);

        unlisted
            .Select(found => (found.BroadcasterId, found.ScriptName, found.Host))
            .Should()
            .BeEquivalentTo([
                (ChannelA, "weather", "api.weather.example"),
                (ChannelB, "jokes", "jokes.example"),
                (ChannelB, "jokes", "api.weather.example"),
            ]);
    }

    [Fact]
    public async Task The_count_changes_nothing()
    {
        AuthDbContext db = await SeedAsync();
        int rowsBefore = await db.HttpEgressAllowlists.CountAsync();

        await new ScriptFetchHostAudit(db).FindUnlistedAsync(CancellationToken.None);

        (await db.HttpEgressAllowlists.CountAsync()).Should().Be(rowsBefore);
        db.ChangeTracker.HasChanges().Should().BeFalse();
    }
}
