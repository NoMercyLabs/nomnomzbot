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
using NomNomzBot.Application.Contracts.Tts;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Tts.Entities;
using NomNomzBot.Domain.Tts.Events;
using NomNomzBot.Infrastructure.Platform.Auth;
using NomNomzBot.Infrastructure.Platform.Persistence;
using NomNomzBot.Infrastructure.Tests.Platform;
using NomNomzBot.Infrastructure.Tts;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Tts;

/// <summary>A line from a linked YouTube chat is spoken by the main channel and keeps the chat it came from.</summary>
public sealed partial class TtsDispatchServiceTests
{
    private sealed record LinkedSpeech(
        MainChannelTtsDispatchService Service,
        AppDbContext Db,
        Harness Harness,
        CurrentTenantService Tenant
    )
    {
        public TtsUtteranceDispatchedEvent Spoken =>
            Harness
                .Bus.ReceivedCalls()
                .SelectMany(call => call.GetArguments())
                .OfType<TtsUtteranceDispatchedEvent>()
                .Single();
    }

    private static LinkedSpeech SpeechOver(
        LinkedChannelsDatabase database,
        bool isRequestForYouTube,
        bool modApprovalRequired = false
    )
    {
        CurrentTenantService tenant = new();
        if (isRequestForYouTube)
            tenant.SetTenant(LinkedChannelsDatabase.YouTube);
        AppDbContext db = database.NewRequestContext(tenant);
        Harness harness = Build(modApprovalRequired: modApprovalRequired, linkedChannels: db);
        return new(
            new(harness.Service, LinkedChannelsDatabase.RegistryInMemory(), db, tenant),
            db,
            harness,
            tenant
        );
    }

    private static TtsSpeakRequest YouTubeLine(Guid channelId) =>
        SpeakAsViewer("hello") with
        {
            BroadcasterId = channelId,
            RequestedByTwitchUserId = "UC-1",
            RequesterPlatform = AuthEnums.Platform.YouTube,
            SourceMessageId = "yt-message-1",
        };

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_line_from_a_linked_chat_is_spoken_by_the_main_channel_and_names_its_chat(
        bool isRequestForYouTube
    )
    {
        using LinkedChannelsDatabase database = new();
        LinkedSpeech speech = SpeechOver(database, isRequestForYouTube);
        Guid? tenantBefore = speech.Tenant.BroadcasterId;

        Result<TtsDispatchOutcome> result = await speech.Service.RequestSpeakAsync(
            YouTubeLine(LinkedChannelsDatabase.YouTube)
        );

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        speech.Spoken.BroadcasterId.Should().Be(LinkedChannelsDatabase.Twitch);
        speech.Spoken.OriginChannelId.Should().Be(LinkedChannelsDatabase.YouTube);
        speech.Spoken.SourceMessageId.Should().Be("yt-message-1");
        speech.Tenant.BroadcasterId.Should().Be(tenantBefore);
        await using AppDbContext saved = database.NewContext();
        (await saved.TtsUsageRecords.SingleAsync())
            .BroadcasterId.Should()
            .Be(LinkedChannelsDatabase.Twitch);
    }

    [Fact]
    public async Task A_line_from_another_streamer_stays_on_their_own_channel()
    {
        using LinkedChannelsDatabase database = new();
        LinkedSpeech speech = SpeechOver(database, isRequestForYouTube: false);

        Result<TtsDispatchOutcome> result = await speech.Service.RequestSpeakAsync(
            YouTubeLine(LinkedChannelsDatabase.UnlinkedYouTube)
        );

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        speech.Spoken.BroadcasterId.Should().Be(LinkedChannelsDatabase.UnlinkedYouTube);
    }

    [Fact]
    public async Task An_approved_line_still_names_the_linked_chat_and_message_it_came_from()
    {
        using LinkedChannelsDatabase database = new();
        LinkedSpeech speech = SpeechOver(
            database,
            isRequestForYouTube: false,
            modApprovalRequired: true
        );
        (await speech.Service.RequestSpeakAsync(YouTubeLine(LinkedChannelsDatabase.YouTube)))
            .Value.Disposition.Should()
            .Be(TtsDispatchDisposition.Queued);
        TtsApprovalQueueEntry held = await speech.Db.TtsApprovalQueueEntries.SingleAsync();
        held.BroadcasterId.Should().Be(LinkedChannelsDatabase.Twitch);

        Result approved = await speech.Service.ApproveAsync(
            LinkedChannelsDatabase.Twitch,
            held.Id,
            Guid.CreateVersion7()
        );

        approved.IsSuccess.Should().BeTrue(approved.ErrorMessage);
        speech.Spoken.OriginChannelId.Should().Be(LinkedChannelsDatabase.YouTube);
        speech.Spoken.SourceMessageId.Should().Be("yt-message-1");
    }

    [Fact]
    public async Task A_voice_saved_on_the_linked_channel_still_speaks_for_its_viewer()
    {
        using LinkedChannelsDatabase database = new();
        LinkedSpeech speech = SpeechOver(database, isRequestForYouTube: true);
        await using AppDbContext seed = database.NewContext();
        seed.UserTtsVoices.AddRange(
            Voice(LinkedChannelsDatabase.YouTube, "own-voice"),
            Voice(LinkedChannelsDatabase.UnlinkedYouTube, "voice-with-another-streamer")
        );
        await seed.SaveChangesAsync();

        Result<TtsDispatchOutcome> result = await speech.Service.RequestSpeakAsync(
            YouTubeLine(LinkedChannelsDatabase.YouTube)
        );

        result.Value.VoiceId.Should().Be("own-voice");

        static UserTtsVoice Voice(Guid channelId, string voiceId) =>
            new()
            {
                BroadcasterId = channelId,
                UserId = "UC-1",
                Provider = AuthEnums.Platform.YouTube,
                VoiceId = voiceId,
            };
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public async Task A_line_is_made_ahead_only_when_no_other_channel_is_open(
        bool isRequestForYouTube,
        bool isMadeAhead
    )
    {
        using LinkedChannelsDatabase database = new();
        LinkedSpeech speech = SpeechOver(database, isRequestForYouTube);

        TtsPreparation preparation = await speech.Service.PrepareSpeakAsync(
            YouTubeLine(LinkedChannelsDatabase.YouTube)
        );

        Result<TtsPreparedClip?> clip = await preparation.Clip;
        (clip.Value?.BroadcasterId == LinkedChannelsDatabase.Twitch).Should().Be(isMadeAhead);
    }
}
