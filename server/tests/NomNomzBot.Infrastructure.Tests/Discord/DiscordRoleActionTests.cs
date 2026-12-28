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
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Discord;
using NomNomzBot.Infrastructure.Discord.PipelineActions;
using NomNomzBot.Infrastructure.Tests.Identity;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Discord;

/// <summary>A chat command must never hand out a Discord role that the streamer did not put on the Discord page.</summary>
public sealed class DiscordRoleActionTests
{
    [Theory]
    [InlineData("role-viewers", true)]
    [InlineData("role-moderators", false)]
    public async Task Only_a_role_from_the_discord_page_is_given(string discordRoleId, bool given)
    {
        using DiscordSqliteTestDatabase database = DiscordSqliteTestDatabase.Open();
        Guid channel = await DiscordTestHarness.SeedChannelAsync(database);
        Guid connectionId = await DiscordTestHarness.SeedActiveConnectionAsync(database, channel);
        await using DiscordTestDbContext db = database.NewContext();
        db.DiscordNotificationRoles.Add(
            new()
            {
                Id = Guid.CreateVersion7(),
                BroadcasterId = channel,
                GuildConnectionId = connectionId,
                DiscordRoleId = "role-viewers",
                RoleName = "Viewers",
                SelfAssignEnabled = true,
            }
        );
        await db.SaveChangesAsync();
        RecordingGateway gateway = new();
        DiscordRoleAction step = new(
            Substitute.For<IChannelRegistry>(),
            new DiscordNotificationRoleService(
                db,
                new DiscordTestUnitOfWork(db),
                gateway,
                new RecordingEventBus(),
                TimeProvider.System,
                new StubInteractionVerifier()
            )
        );

        ActionResult result = await step.ExecuteAsync(
            new()
            {
                BroadcasterId = channel,
                TriggeredByUserId = "u1",
                TriggeredByDisplayName = "Viewer",
                MessageId = "msg-1",
                RawMessage = "!role",
            },
            new()
            {
                Type = "discord_role",
                Parameters = new Dictionary<string, JsonElement>
                {
                    ["change"] = JsonSerializer.SerializeToElement("give"),
                    ["server"] = JsonSerializer.SerializeToElement("guild-1"),
                    ["role"] = JsonSerializer.SerializeToElement(discordRoleId),
                    ["member"] = JsonSerializer.SerializeToElement("member-1"),
                },
            }
        );

        result.Succeeded.Should().Be(given, result.ErrorMessage);
        gateway.RoleAdds.Should().HaveCount(given ? 1 : 0);
        (await db.DiscordMemberOptIns.CountAsync()).Should().Be(given ? 1 : 0);
    }
}
