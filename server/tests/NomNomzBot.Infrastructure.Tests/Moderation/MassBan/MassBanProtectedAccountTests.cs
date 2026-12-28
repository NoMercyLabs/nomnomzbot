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
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Moderation.Entities;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Moderation.MassBan;

/// <summary>
/// WP-DOC-221: a shared ban list never restricts the streamer of the channel it reaches, or the bot. That also holds
/// in a channel the bot does not serve.
/// </summary>
public sealed class MassBanProtectedAccountTests
{
    private const string ServedStreamer = "5001";
    private const string UnservedStreamer = "5002";
    private const string Bot = "7001";
    private const string Viewer = "1001";

    [Fact]
    public async Task A_list_restricts_the_viewer_but_never_the_streamer_or_the_bot()
    {
        MassBanTestWorld world = new();
        world.OwnChannel("9001", "stoney");
        world.ServedChannel(ServedStreamer, "served");
        world.UnservedChannel(UnservedStreamer, "unserved");
        world.ModeratorOptIn(UnservedStreamer, "unserved");
        world.Db.BotAccounts.Add(
            new BotAccount
            {
                IdentityType = AuthEnums.BotIdentityType.Shared,
                Platform = AuthEnums.Platform.Twitch,
                BotUserId = Bot,
                BotUsername = "nomnomzbot",
            }
        );
        await world.Db.SaveChangesAsync();

        await world
            .Consent()
            .RequestAsync(
                MassBanTestWorld.Operator,
                "Stoney",
                [
                    new(ServedStreamer, "storm"),
                    new(UnservedStreamer, "storm"),
                    new(Bot, "storm"),
                    new(Viewer, "storm"),
                ],
                new([], [])
            );
        for (int pass = 0; pass < 3; pass++)
            await world.Executor().RunAsync(maxBans: 50);

        List<MassBanBatch> restricts = await world
            .Db.MassBanBatches.Include(batch => batch.Targets)
            .Where(batch => batch.Action == MassBanAction.Restrict)
            .ToListAsync();
        restricts.Should().HaveCount(2);
        foreach (MassBanBatch batch in restricts)
        {
            Dictionary<string, MassBanBatchTarget> targets = batch.Targets.ToDictionary(target =>
                target.TwitchUserId
            );
            targets[Viewer].Banned.Should().BeTrue();
            targets[Bot].Banned.Should().BeFalse();
            targets[Bot].Error.Should().Contain("The bot can't be restricted");
            targets[batch.ChannelTwitchId].Banned.Should().BeFalse();
            targets[batch.ChannelTwitchId]
                .Error.Should()
                .Contain("The broadcaster can't be restricted");
            await world
                .Moderation.DidNotReceive()
                .AddSuspiciousStatusAsOperatorAsync(
                    Arg.Any<Guid>(),
                    batch.ChannelTwitchId,
                    Arg.Is<string>(id => id == Bot || id == batch.ChannelTwitchId),
                    Arg.Any<string>(),
                    Arg.Any<CancellationToken>()
                );
        }
    }
}
