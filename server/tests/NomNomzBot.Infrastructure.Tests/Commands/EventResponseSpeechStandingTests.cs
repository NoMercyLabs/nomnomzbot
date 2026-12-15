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
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Abstractions.Templating;
using NomNomzBot.Application.Commands.Services;
using NomNomzBot.Application.Contracts.Tts;
using NomNomzBot.Domain.Chat.Interfaces;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Infrastructure.Platform.Eventing;
using NomNomzBot.Infrastructure.Platform.Security;
using NomNomzBot.Infrastructure.Tests.Chat;
using NomNomzBot.Infrastructure.Tests.Identity;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Commands;

/// <summary>
/// The standing an event response's spoken line is checked at: a plain viewer's follow is spoken as a viewer,
/// a subscriber's as a subscriber, and the channel owner's own event (or one with no viewer) as the broadcaster.
/// </summary>
public sealed class EventResponseSpeechStandingTests
{
    private const string Follow = "channel.follow";
    private static readonly Guid ChannelId = Guid.Parse("0199f300-0000-7000-8000-00000000d001");
    private static readonly Guid ViewerId = Guid.Parse("0199f300-0000-7000-8000-00000000d002");

    private static async Task<string?> SpokenStandingAsync(
        string? eventUserId,
        CommunityStanding? viewerStanding
    )
    {
        AuthDbContext db = AuthTestBuilder.NewContext();
        db.Users.AddRange(
            NewUser(ChannelId, "owner", "owner-tw"),
            NewUser(ViewerId, "viewer", "viewer-tw")
        );
        db.Channels.Add(
            new()
            {
                Id = ChannelId,
                OwnerUserId = ChannelId,
                Provider = AuthEnums.Platform.Twitch,
                ExternalChannelId = "owner-ext",
                Name = "owner",
                NameNormalized = "owner",
                Status = AuthEnums.ChannelStatus.Active,
            }
        );
        db.EventResponses.Add(
            new()
            {
                BroadcasterId = ChannelId,
                EventType = Follow,
                IsEnabled = true,
                FollowsPlatformDefault = false,
                ResponseType = "chat_message",
                Message = "Welcome {user}",
                SpeakWithTts = true,
            }
        );
        if (viewerStanding is { } standing)
            db.ChannelCommunityStandings.Add(
                new()
                {
                    BroadcasterId = ChannelId,
                    UserId = ViewerId,
                    Standing = standing,
                }
            );
        await db.SaveChangesAsync();

        ITemplateResolver templates = Substitute.For<ITemplateResolver>();
        templates
            .ResolveAsync(
                Arg.Any<string>(),
                Arg.Any<IDictionary<string, string>>(),
                Arg.Any<Guid?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(call => call.ArgAt<string>(0));
        IChatProvider chat = Substitute.For<IChatProvider>();
        chat.SendMessageAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(true));
        ITtsDispatchService tts = Substitute.For<ITtsDispatchService>();
        EventResponseExecutor executor = new(
            db,
            Substitute.For<IPipelineEngine>(),
            templates,
            TestReplyDispatcher.OverProvider(chat),
            new OutboundSanctionAccessor(),
            Substitute.For<IEventResponseOverlayNotifier>(),
            tts,
            Substitute.For<ICommandInvoker>(),
            NullLogger<EventResponseExecutor>.Instance
        );

        await executor.ExecuteAsync(
            ChannelId,
            Follow,
            eventUserId,
            "viewer",
            new() { ["user"] = "viewer" }
        );

        return tts.ReceivedCalls()
            .Where(c => c.GetMethodInfo().Name == nameof(ITtsDispatchService.RequestSpeakAsync))
            .Select(c => ((TtsSpeakRequest)c.GetArguments()[0]!).CommunityStanding)
            .SingleOrDefault();
    }

    private static User NewUser(Guid id, string name, string twitchId) =>
        new()
        {
            Id = id,
            TwitchUserId = twitchId,
            Username = name,
            UsernameNormalized = name,
            DisplayName = name,
        };

    [Fact]
    public async Task A_follow_from_a_plain_viewer_is_spoken_with_viewer_standing()
    {
        (await SpokenStandingAsync("viewer-tw", null)).Should().Be("viewer");
    }

    [Fact]
    public async Task A_follow_from_a_subscriber_is_spoken_with_subscriber_standing()
    {
        (await SpokenStandingAsync("viewer-tw", CommunityStanding.Subscriber))
            .Should()
            .Be("subscriber");
    }

    [Fact]
    public async Task An_event_of_the_channel_owner_keeps_broadcaster_standing()
    {
        (await SpokenStandingAsync("owner-tw", null)).Should().Be("broadcaster");
    }

    [Fact]
    public async Task An_event_with_no_viewer_behind_it_keeps_broadcaster_standing()
    {
        (await SpokenStandingAsync(null, null)).Should().Be("broadcaster");
    }
}
