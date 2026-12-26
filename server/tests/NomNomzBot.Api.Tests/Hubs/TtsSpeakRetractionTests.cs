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
using Microsoft.Extensions.Logging.Abstractions;
using NomNomzBot.Api.Hubs;
using NomNomzBot.Api.Hubs.Broadcasters;
using NomNomzBot.Api.Hubs.Dtos;
using NomNomzBot.Application.Widgets.Services;
using NomNomzBot.Domain.Chat.Entities;
using NomNomzBot.Domain.Music.Interfaces;
using NomNomzBot.Domain.Tts.Events;
using NomNomzBot.Infrastructure.Sound;
using NSubstitute;

namespace NomNomzBot.Api.Tests.Hubs;

// Stoney, 2026-12-04: "deleting a message that triggered a tts did not stop the tts playback, this is a user
// safety issue". The audio page stops a line by its message id, so the push must carry it; and a message deleted
// while its line was still being synthesized must never play at all.
public sealed class TtsSpeakRetractionTests
{
    private static readonly DateTime Now = new(2026, 12, 4, 23, 0, 0, DateTimeKind.Utc);

    private static ChatMessage Message(string id, Guid broadcasterId, DateTime? deletedAt) =>
        new()
        {
            Id = id,
            BroadcasterId = broadcasterId,
            UserId = "viewer-1",
            Username = "viewer",
            DisplayName = "Viewer",
            UserType = "viewer",
            Message = "say this",
            Fragments = [new() { Type = "text", Text = "say this" }],
            Badges = [],
            CreatedAt = Now,
            DeletedAt = deletedAt,
        };

    private static TtsUtteranceDispatchedEvent Line(Guid broadcasterId, string messageId) =>
        new()
        {
            BroadcasterId = broadcasterId,
            Text = "say this",
            VoiceId = "en-US-AvaNeural",
            Provider = "edge",
            CharacterCount = 8,
            DurationMs = 1500,
            RequestedByTwitchUserId = "viewer-1",
            RequesterPlatform = "kick",
            DispatchMode = "self_host",
            AudioUrl = "data:audio/mpeg;base64,AQIDBA==",
            SourceMessageId = messageId,
        };

    private static TtsSpeakBroadcastHandler Handler(
        WidgetTestDbContext db,
        IWidgetNotifier notifier
    ) =>
        new(
            db,
            notifier,
            Substitute.For<IOverlayPresenceRegistry>(),
            new ChannelAudioMixService(db),
            Substitute.For<IMusicDuckScheduler>(),
            new OverlayAudioLane(TimeProvider.System),
            NullLogger<TtsSpeakBroadcastHandler>.Instance
        );

    [Fact]
    public async Task A_line_tells_the_audio_page_which_message_and_viewer_it_reads()
    {
        await using WidgetTestDbContext db = WidgetTestDbContext.New();
        Guid channel = Guid.CreateVersion7();
        db.ChatMessages.Add(Message("msg-1", channel, deletedAt: null));
        await db.SaveChangesAsync();
        IWidgetNotifier notifier = Substitute.For<IWidgetNotifier>();

        await Handler(db, notifier).HandleAsync(Line(channel, "msg-1"));

        await notifier
            .Received(1)
            .TtsSpeakAsync(
                channel.ToString(),
                Arg.Is<TtsSpeakPayload>(p =>
                    p.SourceMessageId == "msg-1"
                    && p.AuthorUserId == "viewer-1"
                    && p.AuthorPlatform == "kick"
                ),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task A_message_deleted_before_its_line_is_ready_never_plays()
    {
        await using WidgetTestDbContext db = WidgetTestDbContext.New();
        Guid channel = Guid.CreateVersion7();
        db.ChatMessages.Add(Message("msg-1", channel, deletedAt: Now));
        await db.SaveChangesAsync();
        IWidgetNotifier notifier = Substitute.For<IWidgetNotifier>();

        await Handler(db, notifier).HandleAsync(Line(channel, "msg-1"));

        notifier
            .ReceivedCalls()
            .Should()
            .BeEmpty("the message was deleted, so nothing plays or captions");
    }
}
