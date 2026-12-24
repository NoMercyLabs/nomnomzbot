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
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Domain.Chat.Interfaces;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Twitch.Events;
using NomNomzBot.Infrastructure.Identity;
using NomNomzBot.Infrastructure.Identity.EventHandlers;

namespace NomNomzBot.Infrastructure.Tests.Identity;

/// <summary>
/// Proves a missing permission is recorded for the dashboard inbox and never written to public chat. The handler
/// is built from a container that offers a chat sender, so a handler that asks for one again gets the spy.
/// </summary>
public sealed class MissingScopeRecordingHandlerTests
{
    private static readonly Guid Tenant = Guid.Parse("0192a000-0000-7000-8000-0000000000d1");
    private const string MissingScope = "moderator:read:shield_mode";

    [Fact]
    public async Task A_missing_permission_is_recorded_and_nothing_is_sent_to_chat()
    {
        AuthDbContext db = AuthTestBuilder.NewContext();
        SpyChatProvider chat = new();
        await using ServiceProvider provider = new ServiceCollection()
            .AddLogging()
            .AddSingleton<IChatProvider>(chat)
            .AddSingleton<IApplicationDbContext>(db)
            .AddSingleton<TimeProvider>(new FakeTimeProvider())
            .AddSingleton<TwitchScopeRegistry>()
            .AddSingleton<IScopeNotificationService, ScopeNotificationService>()
            .BuildServiceProvider();
        MissingScopeRecordingHandler handler =
            ActivatorUtilities.CreateInstance<MissingScopeRecordingHandler>(provider);
        // A connection that does NOT hold the missing scope, so the gap is real.
        db.IntegrationConnections.Add(
            new()
            {
                BroadcasterId = Tenant,
                Provider = AuthEnums.IntegrationProvider.Twitch,
                Status = AuthEnums.IntegrationStatus.Connected,
                Scopes = ["moderator:read:followers"],
            }
        );
        await db.SaveChangesAsync();

        await handler.HandleAsync(
            new TwitchHelixReauthRequiredEvent
            {
                BroadcasterId = Tenant,
                Provider = "twitch",
                ServiceName = "twitch",
                Reason = "missing_scope",
                MissingScope = MissingScope,
            }
        );

        ChannelMissingScope row = await db.ChannelMissingScopes.SingleAsync();
        row.Scope.Should().Be(MissingScope);
        chat.Sent.Should().BeEmpty();
    }
}
