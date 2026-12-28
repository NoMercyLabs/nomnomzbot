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
using NomNomzBot.Api.Hubs;
using NomNomzBot.Api.Hubs.Broadcasters;
using NomNomzBot.Api.Hubs.Dtos;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Domain.Moderation.SpamDefense;
using NomNomzBot.Infrastructure.Platform.Persistence;
using NomNomzBot.Infrastructure.Tests.Platform;
using NomNomzBot.Infrastructure.Tests.Sound;
using NSubstitute;

namespace NomNomzBot.Api.Tests.Hubs;

/// <summary>
/// The sound of a redemption alert on the linked YouTube channel: the alert and the clip are the main
/// channel's, so it plays there. A lockdown of the chat it came from keeps it quiet.
/// </summary>
public sealed class LinkedChannelRedemptionSoundTests : IDisposable
{
    private readonly LinkedChannelsDatabase _database = new();
    private readonly IWidgetNotifier _overlays = Substitute.For<IWidgetNotifier>();
    private readonly ILockdownService _lockdown = Substitute.For<ILockdownService>();

    public void Dispose() => _database.Dispose();

    [Fact]
    public async Task A_redemption_on_a_linked_channel_plays_the_sound_of_the_main_channel_there()
    {
        await RedeemOnYouTubeAsync();

        PlayedSounds().Should().Equal((LinkedChannelsDatabase.Twitch.ToString(), 40));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_lockdown_of_either_channel_keeps_the_sound_quiet(bool onLinkedChannel)
    {
        Guid lockedDown = onLinkedChannel switch
        {
            true => LinkedChannelsDatabase.YouTube,
            false => LinkedChannelsDatabase.Twitch,
        };
        _lockdown
            .IsOutputSilencedAsync(
                lockedDown,
                Arg.Any<LockdownOutput>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(true);

        await RedeemOnYouTubeAsync();

        PlayedSounds().Should().BeEmpty();
    }

    private async Task RedeemOnYouTubeAsync()
    {
        await LinkedChannelSounds.SaveClipAsync(_database, LinkedChannelsDatabase.Twitch);
        await using AppDbContext db = _database.NewContext();
        db.Widgets.Add(
            new()
            {
                Id = Guid.CreateVersion7(),
                BroadcasterId = LinkedChannelsDatabase.Twitch,
                Name = "Redemption alert",
                IsEnabled = true,
                EventSubscriptions = ["reward_redeemed"],
                Settings = new() { ["soundClipId"] = LinkedChannelSounds.ClipName },
            }
        );
        await db.SaveChangesAsync();

        await RedemptionAlertSoundDispatch.PlayConfiguredSoundAsync(
            db,
            LinkedChannelSounds.Service(db),
            new LockdownGatedWidgetNotifier(_overlays, _lockdown),
            LinkedChannelsDatabase.YouTube,
            CancellationToken.None
        );
    }

    private IEnumerable<(string Channel, int Volume)> PlayedSounds() =>
        _overlays
            .ReceivedCalls()
            .Where(call => call.GetMethodInfo().Name == nameof(IWidgetNotifier.PlaySoundAsync))
            .Select(call =>
                (
                    (string)call.GetArguments()[0]!,
                    call.GetArguments().OfType<PlaySoundPayload>().Single().Volume
                )
            );
}
