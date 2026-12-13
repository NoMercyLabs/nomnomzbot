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
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Rewards.Services;
using NomNomzBot.Domain.Rewards.Entities;
using NomNomzBot.Infrastructure.Moderation.ViewerContentPurge;
using NomNomzBot.Infrastructure.Tests.Identity;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Moderation.ViewerContentPurge;

/// <summary>A ban cancels the banned viewer's redemptions that still wait in the queue, so their points come back.</summary>
public sealed class RedemptionPurgeTests
{
    private static readonly Guid Channel = Guid.Parse("0192d000-0000-7000-8000-00000000d001");

    private static Redemption Row(string id, string userId, string status) =>
        new()
        {
            BroadcasterId = Channel,
            RedemptionId = id,
            RewardId = "reward-1",
            RewardTitle = "Made-up reward",
            UserId = userId,
            UserDisplayName = userId,
            Cost = 100,
            Status = status,
            RedeemedAt = new(2026, 12, 13, 11, 0, 0, DateTimeKind.Utc),
            UpdatedAt = new(2026, 12, 13, 11, 0, 0, DateTimeKind.Utc),
        };

    [Fact]
    public async Task A_ban_cancels_the_unfulfilled_redemptions_of_that_viewer_only()
    {
        AuthDbContext db = AuthTestBuilder.NewContext();
        db.Redemptions.AddRange(
            Row("r-1", "troll-1", "unfulfilled"),
            Row("r-2", "troll-1", "unfulfilled"),
            Row("r-3", "troll-1", "fulfilled"),
            Row("r-4", "friend-1", "unfulfilled")
        );
        await db.SaveChangesAsync();
        IRewardService rewards = Substitute.For<IRewardService>();
        rewards
            .SetRedemptionStatusAsync(
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(call =>
            {
                string redemptionId = call.ArgAt<string>(1);
                db.Redemptions.Single(r => r.RedemptionId == redemptionId).Status = "canceled";
                db.SaveChanges();
                return Result.Success();
            });
        RedemptionPurge sut = new(db, rewards);

        int removed = await sut.PurgeAsync(
            new(Channel, "twitch", "troll-1", "Troll", "troll", "mod-1")
        );

        removed.Should().Be(2);
        Dictionary<string, string> status = await db.Redemptions.ToDictionaryAsync(
            r => r.RedemptionId,
            r => r.Status
        );
        status["r-1"].Should().Be("canceled");
        status["r-2"].Should().Be("canceled");
        status["r-3"].Should().Be("fulfilled");
        status["r-4"].Should().Be("unfulfilled");
    }
}
