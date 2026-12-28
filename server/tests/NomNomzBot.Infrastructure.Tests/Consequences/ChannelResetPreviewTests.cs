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

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Time.Testing;
using NomNomzBot.Application.Common.Consequences;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Billing;
using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Domain.Commands.Entities;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Platform.Entities;
using NomNomzBot.Infrastructure.Identity;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Consequences;

/// <summary>
/// The channel reset preview and the reset itself read ONE scope (<see cref="ChannelResetScope"/>). These tests
/// run both over real SQL and prove the preview lists exactly the rows the reset then removes, per area, and
/// that nothing outside the scope (another channel, global rows, other tables) is touched.
/// </summary>
public class ChannelResetPreviewTests
{
    private static readonly Guid Channel = Guid.Parse("55555555-5555-5555-5555-555555555555");
    private static readonly Guid OtherChannel = Guid.Parse("66666666-6666-6666-6666-666666666666");

    private static readonly string[] SettingKeys =
    [
        "moderation.purge_content_on_timeout",
        "music.request.titleBlocklist",
        "music:config",
        "music:player-buttons",
        "obs:scene-sound-delays",
        "overlay.themeColor",
        "raids:scoring-rules",
    ];

    // Not settings: people, app credentials, and the mark that stops a second payout of the same history.
    private static readonly string[] KeptKeys =
    [
        "ban:123",
        "chat:relay-accounts",
        "economy:earning-history:v1",
        "something.unknown",
        "spotify.client_id",
        "spotify.client_secret",
        "trust:123",
    ];

    private static Channel NewChannel(Guid id, string name) =>
        new()
        {
            Id = id,
            OwnerUserId = Guid.CreateVersion7(),
            TwitchChannelId = id.ToString(),
            Name = name,
            NameNormalized = name,
            OverlayToken = name + "-token",
        };

    private static Configuration NewConfig(Guid? broadcaster, string key) =>
        new()
        {
            BroadcasterId = broadcaster,
            Key = key,
            Value = "v",
        };

    private static ChannelDeletePreviewService NewService(BlastRadiusTestDbContext db) =>
        new(
            db,
            new FakeTimeProvider(DateTimeOffset.UnixEpoch),
            Substitute.For<IDeletedChannelPlanService>(),
            []
        );

    private static async Task SeedAsync(BlastRadiusSqliteTestDatabase database)
    {
        await using BlastRadiusTestDbContext db = database.NewContext();
        db.Channels.AddRange(NewChannel(Channel, "mine"), NewChannel(OtherChannel, "theirs"));
        foreach (string key in SettingKeys.Concat(KeptKeys))
            db.Configurations.AddRange(NewConfig(Channel, key), NewConfig(OtherChannel, key));
        db.Configurations.Add(NewConfig(null, "platform:support_contact_url"));
        db.Commands.Add(
            new Command
            {
                Id = Guid.CreateVersion7(),
                BroadcasterId = Channel,
                Name = "hug",
                NameNormalized = "hug",
            }
        );
        await db.SaveChangesAsync();
    }

    [Fact]
    public async Task Preview_CountsEachAreaFromTheChannelsOwnConfigurationRows_AndNothingElse()
    {
        using BlastRadiusSqliteTestDatabase database = BlastRadiusSqliteTestDatabase.Open();
        await SeedAsync(database);

        await using BlastRadiusTestDbContext read = database.NewContext();
        Result<ChannelResetPreviewDto> result = await NewService(read)
            .PreviewResetAsync(Channel.ToString());

        Assert.True(result.IsSuccess);
        Assert.Equal("mine", result.Value.ChannelName);
        Assert.False(result.Value.BlastRadius.IsMinimum);
        Assert.Equal(
            [
                (BlastRadiusCategoryKeys.ResetModeration, 1),
                (BlastRadiusCategoryKeys.ResetMusic, 3),
                (BlastRadiusCategoryKeys.ResetRaids, 1),
                (BlastRadiusCategoryKeys.ResetObs, 1),
                (BlastRadiusCategoryKeys.ResetOverlays, 1),
            ],
            result.Value.BlastRadius.Categories.Select(c => (c.CategoryKey, c.Count)).ToList()
        );
        Assert.Equal(SettingKeys.Length, result.Value.BlastRadius.TotalReferences);
    }

    [Fact]
    public async Task Reset_RemovesExactlyWhatThePreviewListed_AndLeavesEverythingElse()
    {
        using BlastRadiusSqliteTestDatabase database = BlastRadiusSqliteTestDatabase.Open();
        await SeedAsync(database);

        await using (BlastRadiusTestDbContext write = database.NewContext())
        {
            Result<ChannelResetPreviewDto> preview = await NewService(write)
                .PreviewResetAsync(Channel.ToString());
            int removed = await ChannelResetScope.RemoveAsync(
                write,
                Channel,
                CancellationToken.None
            );

            Assert.Equal(preview.Value.BlastRadius.TotalReferences, removed);
        }

        await using BlastRadiusTestDbContext after = database.NewContext();
        Assert.Equal(KeptKeys, await KeysOfAsync(after, Channel));
        Assert.Equal(
            SettingKeys.Concat(KeptKeys).Order(StringComparer.Ordinal),
            await KeysOfAsync(after, OtherChannel)
        );
        Assert.Equal(1, await after.Configurations.CountAsync(c => c.BroadcasterId == null));
        Assert.Equal(1, await after.Commands.CountAsync(c => c.BroadcasterId == Channel));
    }

    [Fact]
    public async Task Preview_OfAChannelWithNoConfiguration_IsAnEmptyListNotAFailure()
    {
        using BlastRadiusSqliteTestDatabase database = BlastRadiusSqliteTestDatabase.Open();
        await using (BlastRadiusTestDbContext db = database.NewContext())
        {
            db.Channels.Add(NewChannel(Channel, "mine"));
            await db.SaveChangesAsync();
        }

        await using BlastRadiusTestDbContext read = database.NewContext();
        Result<ChannelResetPreviewDto> result = await NewService(read)
            .PreviewResetAsync(Channel.ToString());

        Assert.True(result.IsSuccess);
        Assert.Empty(result.Value.BlastRadius.Categories);
    }

    [Fact]
    public async Task Preview_OfAnUnknownChannel_FailsInsteadOfReportingZero()
    {
        using BlastRadiusSqliteTestDatabase database = BlastRadiusSqliteTestDatabase.Open();
        await using BlastRadiusTestDbContext read = database.NewContext();

        Result<ChannelResetPreviewDto> result = await NewService(read)
            .PreviewResetAsync(Guid.NewGuid().ToString());

        Assert.True(result.IsFailure);
    }

    private static async Task<List<string>> KeysOfAsync(BlastRadiusTestDbContext db, Guid channel)
    {
        List<string> keys = await db
            .Configurations.Where(c => c.BroadcasterId == channel)
            .Select(c => c.Key)
            .ToListAsync();
        return [.. keys.Order(StringComparer.Ordinal)];
    }
}
