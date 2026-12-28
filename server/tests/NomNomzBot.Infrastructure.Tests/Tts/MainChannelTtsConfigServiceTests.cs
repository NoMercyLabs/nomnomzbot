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
using NomNomzBot.Application.Abstractions.Auth;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Tts.Dtos;
using NomNomzBot.Application.Tts.Services;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Tts.Entities;
using NomNomzBot.Infrastructure.Tests.Integrations;

namespace NomNomzBot.Infrastructure.Tests.Tts;

/// <summary>
/// A viewer has one voice with a streamer, also when an older one is still saved on the linked YouTube channel.
/// Runs the production registrations, inside a request for that YouTube channel.
/// </summary>
public sealed class MainChannelTtsConfigServiceTests
{
    private const string Viewer = "UC-1";

    [Fact]
    public async Task The_voice_saved_on_the_main_channel_wins_from_the_one_on_the_linked_channel()
    {
        await using ChannelAccessHarness harness = await ChannelAccessHarness.StartAsync();
        Guid main = await harness.AddChannelAsync("streamer");
        Guid linked = await harness.AddLinkedYouTubeAsync(main);
        await SaveVoicesAsync(harness, Voice(linked, "older-voice"), Voice(main, "newer-voice"));

        Result<UserTtsVoiceDto> found = await InRequestForAsync(
            harness,
            linked,
            speech => speech.GetUserVoiceAsync(linked, AuthEnums.Platform.YouTube, Viewer)
        );

        ChannelAccessHarness.Ok(found).VoiceId.Should().Be("newer-voice");
    }

    [Fact]
    public async Task Clearing_a_voice_removes_it_from_both_channels_and_not_from_another_streamer()
    {
        await using ChannelAccessHarness harness = await ChannelAccessHarness.StartAsync();
        Guid main = await harness.AddChannelAsync("streamer");
        Guid linked = await harness.AddLinkedYouTubeAsync(main);
        Guid stranger = await harness.AddChannelAsync("stranger");
        await SaveVoicesAsync(
            harness,
            Voice(linked, "older-voice"),
            Voice(main, "newer-voice"),
            Voice(stranger, "voice-with-another-streamer")
        );

        Result cleared = await InRequestForAsync(
            harness,
            linked,
            speech => speech.ClearUserVoiceAsync(linked, AuthEnums.Platform.YouTube, Viewer)
        );

        cleared.IsSuccess.Should().BeTrue(cleared.ErrorMessage);
        List<Guid> channelsWithVoice = await harness.InScopeAsync<
            IApplicationDbContext,
            List<Guid>
        >(database => database.UserTtsVoices.Select(voice => voice.BroadcasterId).ToListAsync());
        channelsWithVoice.Should().Equal(stranger);
    }

    private static Task<TResult> InRequestForAsync<TResult>(
        ChannelAccessHarness harness,
        Guid channelId,
        Func<ITtsConfigService, Task<TResult>> ask
    ) =>
        harness.InScopeAsync<IServiceProvider, TResult>(services =>
        {
            services.GetRequiredService<ICurrentTenantService>().SetTenant(channelId);
            return ask(services.GetRequiredService<ITtsConfigService>());
        });

    private static Task SaveVoicesAsync(
        ChannelAccessHarness harness,
        params UserTtsVoice[] voices
    ) =>
        harness.InScopeAsync<IApplicationDbContext>(async database =>
        {
            database.UserTtsVoices.AddRange(voices);
            await database.SaveChangesAsync();
        });

    private static UserTtsVoice Voice(Guid channelId, string voiceId) =>
        new()
        {
            BroadcasterId = channelId,
            UserId = Viewer,
            Provider = AuthEnums.Platform.YouTube,
            VoiceId = voiceId,
        };
}
