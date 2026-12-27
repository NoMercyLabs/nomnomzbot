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
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Moderation.Dtos;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Moderation.SpamDefense;
using NomNomzBot.Infrastructure.Platform.Persistence;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Moderation;

/// <summary>
/// While a lockdown window is open the channel's alerts, TTS and overlay chat are silenced, on every
/// platform's output, and they come back as soon as the window ends — by hand or on its timer.
/// </summary>
public partial class LockdownServiceTests
{
    private static readonly LockdownOutput[] AllOutputs =
    [
        LockdownOutput.Alerts,
        LockdownOutput.Tts,
        LockdownOutput.OverlayChat,
    ];

    private async Task<List<LockdownOutput>> SilencedOutputsAsync(Guid broadcasterId)
    {
        List<LockdownOutput> silenced = [];
        foreach (LockdownOutput output in AllOutputs)
            if (await RunAsync(s => s.IsOutputSilencedAsync(broadcasterId, output)))
                silenced.Add(output);
        return silenced;
    }

    [Fact]
    public async Task Output_is_silenced_while_locked_down_and_returns_when_ended_by_hand()
    {
        (await SilencedOutputsAsync(Channel)).Should().BeEmpty();

        Result<LockdownWindowStatus> engaged = await EngageAsync(
            "twitch",
            LockdownControl.SlowMode
        );
        engaged.IsSuccess.Should().BeTrue();
        (await SilencedOutputsAsync(Channel)).Should().BeEquivalentTo(AllOutputs);
        (await SilencedOutputsAsync(Guid.NewGuid())).Should().BeEmpty();

        _time.Advance(TimeSpan.FromMinutes(1));
        Result<LockdownWindowStatus> ended = await RunAsync(s => s.EndAsync(Channel, "twitch"));
        ended.IsSuccess.Should().BeTrue();

        (await SilencedOutputsAsync(Channel)).Should().BeEmpty();
    }

    [Fact]
    public async Task Output_returns_when_the_window_runs_out_even_before_the_room_is_restored()
    {
        await EngageAsync("twitch", LockdownControl.SlowMode);
        (await SilencedOutputsAsync(Channel)).Should().BeEquivalentTo(AllOutputs);

        _time.Advance(TimeSpan.FromMinutes(_policy.LockdownMinutes));

        Windows().Single().RestoredAt.Should().BeNull();
        (await SilencedOutputsAsync(Channel)).Should().BeEmpty();
    }

    [Fact]
    public async Task The_open_pages_are_cleared_before_twitch_is_asked_to_tighten_the_room()
    {
        List<bool> slowModeAtClear = [];
        _stream
            .ClearAsync(Channel, Arg.Any<CancellationToken>())
            .Returns(_ =>
            {
                slowModeAtClear.Add(_room.SlowMode);
                return Task.CompletedTask;
            });

        await EngageAsync("twitch", LockdownControl.SlowMode);

        slowModeAtClear.Should().Equal(false);
        _room.SlowMode.Should().BeTrue();
    }

    [Fact]
    public async Task The_output_is_given_back_before_twitch_is_asked_to_restore_the_room()
    {
        await EngageAsync("twitch", LockdownControl.SlowMode);
        List<bool> slowModeAtRefresh = [];
        _stream
            .RefreshAsync(Channel, Arg.Any<CancellationToken>())
            .Returns(_ =>
            {
                slowModeAtRefresh.Add(_room.SlowMode);
                return Task.CompletedTask;
            });

        await RunAsync(s => s.EndAsync(Channel, "twitch"));

        slowModeAtRefresh.Should().Equal(true);
        _room.SlowMode.Should().BeFalse();
    }

    [Fact]
    public async Task A_lockdown_on_a_linked_chat_holds_the_owner_channels_overlays_at_once()
    {
        Guid youTube = Guid.Parse("0199c000-0000-7000-8000-0000000000b3");
        AddLinkedChannels(youTube);
        // Asked first, so "no lockdown" is already cached for the owner channel.
        (await SilencedOutputsAsync(Channel))
            .Should()
            .BeEmpty();

        await RunAsync(s => s.EngageAsync(youTube, "youtube", "raid", [LockdownControl.SlowMode]));

        (await SilencedOutputsAsync(Channel)).Should().BeEquivalentTo(AllOutputs);
        (await SilencedOutputsAsync(Guid.NewGuid())).Should().BeEmpty();

        await RunAsync(s => s.EndAsync(youTube, "youtube"));

        (await SilencedOutputsAsync(Channel)).Should().BeEmpty();
    }

    private void AddLinkedChannels(Guid youTube)
    {
        Guid owner = Guid.Parse("0199c000-0000-7000-8000-0000000000a1");
        using AppDbContext db = NewDbContext();
        db.Channels.Add(
            new()
            {
                Id = Channel,
                OwnerUserId = owner,
                Provider = AuthEnums.Platform.Twitch,
                TwitchChannelId = "tw123",
                ExternalChannelId = "tw123",
                Name = "streamer",
                NameNormalized = "streamer",
                IsOnboarded = true,
                DeploymentMode = AuthEnums.DeploymentMode.Saas,
                BillingTierKey = "free",
            }
        );
        db.Channels.Add(
            new()
            {
                Id = youTube,
                OwnerUserId = owner,
                Provider = AuthEnums.Platform.YouTube,
                ExternalChannelId = "UCstreamer",
                Name = "Streamer YT",
                NameNormalized = "streamer yt",
                IsOnboarded = true,
                DeploymentMode = AuthEnums.DeploymentMode.Saas,
                BillingTierKey = "free",
            }
        );
        db.SaveChanges();
    }
}
