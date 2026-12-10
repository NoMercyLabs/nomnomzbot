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
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Chat.Services;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Infrastructure.Chat;
using NomNomzBot.Infrastructure.Tests.Identity;

namespace NomNomzBot.Infrastructure.Tests.Chat;

/// <summary>The relay-account list: stored per channel, read back after a restart, and scoped to one platform.</summary>
public sealed class ChatRelayAccountServiceTests
{
    private static readonly Guid Channel = Guid.CreateVersion7();
    private static readonly Guid OtherChannel = Guid.CreateVersion7();

    private static (ChatRelayAccountService Service, AuthDbContext Db) Build(
        AuthDbContext? db = null
    )
    {
        AuthDbContext context = db ?? AuthTestBuilder.NewContext();
        ServiceCollection services = new();
        services.AddSingleton<IApplicationDbContext>(context);
        ServiceProvider provider = services.BuildServiceProvider();
        return (new(provider.GetRequiredService<IServiceScopeFactory>()), context);
    }

    [Fact]
    public async Task A_marked_account_is_a_relay_on_its_own_platform_and_channel_only()
    {
        (ChatRelayAccountService service, _) = Build();

        await service.SetAsync(Channel, new("youtube", "UCrelay", " Relay Bot "), isRelay: true);

        (await service.IsRelayAsync(Channel, "youtube", "UCrelay")).Should().BeTrue();
        (await service.IsRelayAsync(Channel, "twitch", "UCrelay")).Should().BeFalse();
        (await service.IsRelayAsync(OtherChannel, "youtube", "UCrelay")).Should().BeFalse();
        (await service.IsRelayAsync(Channel, "youtube", "UCviewer")).Should().BeFalse();
    }

    [Fact]
    public async Task A_mark_on_the_main_channel_covers_the_owners_youtube_line_too()
    {
        (ChatRelayAccountService service, AuthDbContext db) = Build();
        Guid owner = Guid.CreateVersion7();
        Guid youTubeTenant = Guid.CreateVersion7();
        db.Channels.AddRange(
            PlatformChannel(Channel, owner, AuthEnums.Platform.Twitch, "tw-1"),
            PlatformChannel(youTubeTenant, owner, AuthEnums.Platform.YouTube, "UCstreamer")
        );
        await db.SaveChangesAsync();

        // The dashboard marks from the main channel; the YouTube poller asks with its own tenant row.
        await service.SetAsync(Channel, new("youtube", "UCrelay", "Relay Bot"), isRelay: true);

        (await service.IsRelayAsync(youTubeTenant, "youtube", "UCrelay")).Should().BeTrue();
        (await service.ListAsync(youTubeTenant)).Should().ContainSingle();
    }

    private static Channel PlatformChannel(Guid id, Guid owner, string provider, string external) =>
        new()
        {
            Id = id,
            OwnerUserId = owner,
            Provider = provider,
            ExternalChannelId = external,
            Name = external,
            NameNormalized = external,
            IsOnboarded = true,
            DeploymentMode = AuthEnums.DeploymentMode.Saas,
            BillingTierKey = "free",
        };

    [Fact]
    public async Task The_list_is_stored_and_read_back_by_a_fresh_instance()
    {
        (ChatRelayAccountService first, AuthDbContext db) = Build();
        await first.SetAsync(Channel, new("twitch", "777", " RestreamBot "), isRelay: true);

        (ChatRelayAccountService restarted, _) = Build(db);

        IReadOnlyList<ChatRelayAccountDto> accounts = await restarted.ListAsync(Channel);
        accounts.Should().Equal([new ChatRelayAccountDto("twitch", "777", "RestreamBot")]);
        (await db.Configurations.CountAsync(c => c.BroadcasterId == Channel)).Should().Be(1);
    }

    [Fact]
    public async Task Unmarking_removes_the_account_and_marking_twice_keeps_one_entry()
    {
        (ChatRelayAccountService service, _) = Build();
        await service.SetAsync(Channel, new("kick", "k-1", "Bot"), isRelay: true);
        await service.SetAsync(Channel, new("kick", "k-1", "Bot renamed"), isRelay: true);

        (await service.ListAsync(Channel))
            .Should()
            .Equal([new ChatRelayAccountDto("kick", "k-1", "Bot renamed")]);

        Result<IReadOnlyList<ChatRelayAccountDto>> result = await service.SetAsync(
            Channel,
            new("kick", "k-1", "Bot renamed"),
            isRelay: false
        );

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().BeEmpty();
        (await service.IsRelayAsync(Channel, "kick", "k-1")).Should().BeFalse();
    }

    [Fact]
    public async Task An_account_without_a_platform_or_id_is_refused()
    {
        (ChatRelayAccountService service, _) = Build();

        Result<IReadOnlyList<ChatRelayAccountDto>> result = await service.SetAsync(
            Channel,
            new("youtube", " ", "Nobody"),
            isRelay: true
        );

        result.IsFailure.Should().BeTrue();
        (await service.ListAsync(Channel)).Should().BeEmpty();
    }
}
