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
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NomNomzBot.Api.Controllers.V1;
using NomNomzBot.Api.Hubs;
using NomNomzBot.Api.Hubs.Dtos;
using NomNomzBot.Api.Models;
using NomNomzBot.Api.Tests.Hubs;
using NomNomzBot.Application.Abstractions.Auth;
using NomNomzBot.Application.Chat.Decoration;
using NomNomzBot.Application.Chat.Services;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Authorization;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Domain.Chat.Entities;
using NomNomzBot.Domain.Chat.Enums;
using NomNomzBot.Domain.Chat.Events;
using NomNomzBot.Domain.Chat.Interfaces;
using NomNomzBot.Domain.Chat.ValueObjects;
using NomNomzBot.Domain.Commands.ValueObjects;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Infrastructure.Chat;
using NSubstitute;

namespace NomNomzBot.Api.Tests.Controllers;

/// <summary>
/// Proves <see cref="ChatController.GetMessages"/> runs the SAME <see cref="IChatMessageDecorator"/> pipeline
/// the live <c>DashboardHub</c> broadcast uses over the persisted (raw, un-enriched) chat page, and maps the
/// result through the shared <see cref="ChatFragmentMapper"/> — closing the audited P0 bug where the REST endpoint
/// returned the raw persisted <c>ChatMessageFragment</c>/<c>ChatBadge</c> shape untouched.
/// </summary>
public sealed class ChatControllerTests
{
    private static readonly Guid Broadcaster = Guid.CreateVersion7();
    private static readonly Guid OperatorUserId = Guid.CreateVersion7();

    private static ICurrentUserService StubCurrentUser(Guid? userId)
    {
        ICurrentUserService currentUser = Substitute.For<ICurrentUserService>();
        currentUser.UserId.Returns(userId?.ToString());
        return currentUser;
    }

    private static ChatController Build(
        ChatControllerTestDbContext db,
        IChatMessageDecorator decorator,
        IChatProvider? chat = null,
        IOperatorChatSender? operatorSender = null,
        IOperatorMessageDeleter? operatorDeleter = null,
        ICurrentUserService? currentUser = null,
        IChatEmoteCatalogue? emoteCatalogue = null,
        IHubUserEnricher? enricher = null,
        IChatSearchService? search = null,
        IActionAuthorizationService? authorization = null,
        IChatSenderPolicy? senderPolicy = null
    ) =>
        new(
            db,
            chat ?? Substitute.For<IChatProvider>(),
            Substitute.For<ITwitchChatApi>(),
            decorator,
            currentUser ?? StubCurrentUser(OperatorUserId),
            operatorSender ?? Substitute.For<IOperatorChatSender>(),
            operatorDeleter ?? Substitute.For<IOperatorMessageDeleter>(),
            emoteCatalogue ?? Substitute.For<IChatEmoteCatalogue>(),
            enricher ?? Substitute.For<IHubUserEnricher>(),
            search ?? Substitute.For<IChatSearchService>(),
            new ChatThreadService(db),
            new ChatHintService(db),
            authorization ?? Substitute.For<IActionAuthorizationService>(),
            senderPolicy ?? PolicyAllowingBot(),
            TestChatEventHistory.On(db)
        );

    private static IChatSenderPolicy PolicyAllowingBot() => Policy(allowed: true);

    private static IChatSenderPolicy Policy(bool allowed)
    {
        IChatSenderPolicy policy = Substitute.For<IChatSenderPolicy>();
        policy
            .CanSendAsBotAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(
                allowed switch
                {
                    true => Result.Success(),
                    false => Result.Failure(
                        "Only the broadcaster can send as the bot, and only with the channel's own bot account.",
                        "bot_sender_not_allowed"
                    ),
                }
            );
        return policy;
    }

    [Theory]
    [InlineData("sub_gift")]
    [InlineData("gift_paid_upgrade")]
    [InlineData("prime_paid_upgrade")]
    [InlineData("pay_it_forward")]
    [InlineData("unraid")]
    [InlineData("bits_badge_tier")]
    [InlineData("charity_donation")]
    [InlineData("watch_streak")]
    [InlineData("modiversary")]
    [InlineData("gifted_drops_summary")]
    public async Task GetMessages_gives_back_an_event_only_the_chat_tells(string noticeType)
    {
        ChatControllerTestDbContext db = ChatControllerTestDbContext.New();
        db.ChatMessages.Add(
            new()
            {
                Id = "notice:1",
                BroadcasterId = Broadcaster,
                UserId = "u1",
                Username = "viewer",
                DisplayName = "Viewer",
                UserType = "viewer",
                Kind = "notice",
                NoticeType = noticeType,
                SystemText = "A Twitch notice",
                Message = string.Empty,
                CreatedAt = DateTime.UtcNow,
            }
        );
        await db.SaveChangesAsync();
        ChatController controller = Build(db, Substitute.For<IChatMessageDecorator>());

        List<DashboardChatMessageDto> lines = Data(
            await controller.GetMessages(Broadcaster.ToString())
        );

        DashboardChatMessageDto line = lines.Should().ContainSingle().Subject;
        line.Kind.Should().Be("notice");
        line.NoticeType.Should().Be(noticeType);
        line.SystemText.Should().Be("A Twitch notice");
        line.DisplayName.Should().Be("Viewer");
    }

    [Theory]
    [InlineData(false, 1)]
    [InlineData(true, 2)]
    public async Task GetMessages_exposes_held_line_only_with_moderation_permission(
        bool canModerate,
        int expectedCount
    )
    {
        ChatControllerTestDbContext db = ChatControllerTestDbContext.New();
        db.ChatMessages.AddRange(
            new ChatMessage
            {
                Id = "notice:1",
                BroadcasterId = Broadcaster,
                UserId = "u1",
                Username = "viewer",
                DisplayName = "Viewer",
                UserType = "viewer",
                Kind = "notice",
                NoticeType = "announcement",
                AnnouncementColor = "PURPLE",
                SystemText = "Announcement",
                Message = "Welcome",
                CreatedAt = DateTime.UtcNow,
            },
            new ChatMessage
            {
                Id = "held:1",
                BroadcasterId = Broadcaster,
                UserId = "u2",
                Username = "another",
                DisplayName = "Another",
                UserType = "viewer",
                Kind = "held",
                HeldStatus = "held",
                Message = "private",
                CreatedAt = DateTime.UtcNow,
            }
        );
        await db.SaveChangesAsync();
        IActionAuthorizationService authorization = Substitute.For<IActionAuthorizationService>();
        authorization
            .AuthorizeActionAsync(
                OperatorUserId,
                Broadcaster,
                "moderation:read",
                Arg.Any<CancellationToken>()
            )
            .Returns(Result<bool>.Success(canModerate));
        IChatMessageDecorator decorator = Substitute.For<IChatMessageDecorator>();
        ChatController controller = Build(db, decorator, authorization: authorization);

        List<DashboardChatMessageDto> lines = Data(
            await controller.GetMessages(Broadcaster.ToString())
        );

        lines.Should().HaveCount(expectedCount);
        lines.Should().ContainSingle(m => m.Kind == "notice" && m.AnnouncementColor == "PURPLE");
        if (canModerate)
            lines.Should().ContainSingle(m => m.Kind == "held" && m.Message == "private");
        else
            lines.Should().NotContain(m => m.Kind == "held");
    }

    [Fact]
    public async Task GetMessages_returns_deleted_line_marked_for_strike_through()
    {
        ChatControllerTestDbContext db = ChatControllerTestDbContext.New();
        db.ChatMessages.Add(
            new ChatMessage
            {
                Id = "deleted-1",
                BroadcasterId = Broadcaster,
                UserId = "u1",
                Username = "viewer",
                DisplayName = "Viewer",
                UserType = "viewer",
                Message = "removed text",
                CreatedAt = DateTime.UtcNow,
                DeletedAt = DateTime.UtcNow,
            }
        );
        await db.SaveChangesAsync();
        IChatMessageDecorator decorator = Substitute.For<IChatMessageDecorator>();
        decorator
            .DecorateAsync(Arg.Any<ChatMessageReceivedEvent>(), Arg.Any<CancellationToken>())
            .Returns(new DecoratedChatMessage { Fragments = [], Badges = [] });
        ChatController controller = Build(db, decorator);

        List<DashboardChatMessageDto> lines = Data(
            await controller.GetMessages(Broadcaster.ToString())
        );

        lines.Should().ContainSingle(m => m.Id == "deleted-1" && m.Removed == "deleted");
    }

    [Fact]
    public async Task GetThread_returns_decorated_root_and_replies_with_thread_ids_in_order()
    {
        ChatControllerTestDbContext db = ChatControllerTestDbContext.New();
        db.ChatMessages.AddRange(
            new ChatMessage
            {
                Id = "root",
                BroadcasterId = Broadcaster,
                UserId = "u1",
                Username = "alice",
                DisplayName = "Alice",
                UserType = "viewer",
                Message = "first",
                CreatedAt = new DateTime(2026, 11, 4, 12, 0, 0, DateTimeKind.Utc),
            },
            new ChatMessage
            {
                Id = "reply",
                BroadcasterId = Broadcaster,
                UserId = "u2",
                Username = "bob",
                DisplayName = "Bob",
                UserType = "viewer",
                Message = "second",
                ReplyToMessageId = "root",
                ReplyThreadParentMessageId = "root",
                CreatedAt = new DateTime(2026, 11, 4, 12, 1, 0, DateTimeKind.Utc),
            }
        );
        await db.SaveChangesAsync();
        IChatMessageDecorator decorator = Substitute.For<IChatMessageDecorator>();
        decorator
            .DecorateAsync(Arg.Any<ChatMessageReceivedEvent>(), Arg.Any<CancellationToken>())
            .Returns(new DecoratedChatMessage { Fragments = [], Badges = [] });
        ChatController controller = Build(db, decorator);

        List<DashboardChatMessageDto> lines = Data(
            await controller.GetThread(Broadcaster.ToString(), "reply")
        );

        lines.Select(line => line.Id).Should().Equal("root", "reply");
        lines[1].ReplyToMessageId.Should().Be("root");
        lines[1].ReplyThreadParentMessageId.Should().Be("root");
        lines[1].DisplayName.Should().Be("Bob");
    }

    [Fact]
    public async Task GetMessages_returns_the_decorators_output_not_the_raw_persisted_fragment()
    {
        ChatControllerTestDbContext db = ChatControllerTestDbContext.New();
        db.Channels.Add(
            new()
            {
                Id = Broadcaster,
                OwnerUserId = Guid.CreateVersion7(),
                TwitchChannelId = "998877",
                Name = "stoney_eagle",
                NameNormalized = "stoney_eagle",
            }
        );
        db.ChatMessages.Add(
            new()
            {
                Id = "msg-1",
                BroadcasterId = Broadcaster,
                UserId = "u1",
                Username = "stoney_eagle",
                DisplayName = "Stoney_Eagle",
                UserType = "subscriber",
                Message = "PepeLaugh hi",
                // The RAW, un-enriched persisted shape — no Emote, no badge Urls. If GetMessages ever regresses
                // to returning this untouched, the assertions below (which expect the DECORATOR's output) fail.
                Fragments = [new() { Type = "text", Text = "PepeLaugh hi" }],
                Badges = [new("subscriber", "6")],
                CreatedAt = new(2026, 7, 1, 12, 0, 0, DateTimeKind.Utc),
            }
        );
        await db.SaveChangesAsync();

        ChatMessageFragment decoratedFragment = new()
        {
            Type = "emote",
            Text = "PepeLaugh",
            Emote = new(
                EmoteProvider.SevenTv,
                "7tv-1",
                "PepeLaugh",
                new Dictionary<string, string> { ["1"] = "https://cdn.7tv/1x" },
                Animated: true,
                ZeroWidth: false
            ),
        };
        ResolvedChatBadge decoratedBadge = new(
            "subscriber",
            "6",
            "6",
            new Dictionary<string, string> { ["4"] = "https://cdn/sub-tier6.png" }
        );
        IChatMessageDecorator decorator = Substitute.For<IChatMessageDecorator>();
        decorator
            .DecorateAsync(Arg.Any<ChatMessageReceivedEvent>(), Arg.Any<CancellationToken>())
            .Returns(
                new DecoratedChatMessage
                {
                    Fragments = [decoratedFragment],
                    Badges = [decoratedBadge],
                }
            );

        ChatController controller = Build(db, decorator);

        IActionResult result = await controller.GetMessages(Broadcaster.ToString());

        List<DashboardChatMessageDto> messages = Data(result);
        messages.Should().ContainSingle();
        DashboardChatMessageDto message = messages[0];

        // Identical shape to what the hub would produce for the SAME decorated fragment/badge — both paths
        // call the exact same ChatFragmentMapper functions.
        message.Fragments.Should().Equal(ChatFragmentMapper.MapFragment(decoratedFragment));
        message.Badges.Should().Equal(ChatFragmentMapper.MapBadge(decoratedBadge));

        // And explicitly NOT the raw persisted shape (no Emote, no badge Urls).
        message.Fragments[0].Emote.Should().NotBeNull();
        message.Badges[0].Urls.Should().NotBeEmpty();
    }

    [Fact]
    public async Task GetMessages_labels_each_row_with_the_platform_it_arrived_on()
    {
        ChatControllerTestDbContext db = ChatControllerTestDbContext.New();
        db.Channels.Add(
            new()
            {
                Id = Broadcaster,
                OwnerUserId = Guid.CreateVersion7(),
                TwitchChannelId = "998877",
                Name = "stoney_eagle",
                NameNormalized = "stoney_eagle",
            }
        );
        db.ChatMessages.AddRange(
            // No Provider set — the entity default (twitch) stands in, exactly as a Twitch-EventSub row persists.
            new ChatMessage
            {
                Id = "m-twitch",
                BroadcasterId = Broadcaster,
                UserId = "u1",
                Username = "viewer1",
                DisplayName = "Viewer1",
                UserType = "viewer",
                Message = "from twitch",
                Fragments = [new() { Type = "text", Text = "from twitch" }],
                Badges = [],
                CreatedAt = new(2026, 7, 1, 12, 0, 0, DateTimeKind.Utc),
            },
            new ChatMessage
            {
                Id = "m-kick",
                BroadcasterId = Broadcaster,
                Provider = AuthEnums.Platform.Kick,
                UserId = "u2",
                Username = "viewer2",
                DisplayName = "Viewer2",
                UserType = "viewer",
                Message = "from kick",
                Fragments = [new() { Type = "text", Text = "from kick" }],
                Badges = [],
                CreatedAt = new(2026, 7, 1, 12, 0, 1, DateTimeKind.Utc),
            }
        );
        await db.SaveChangesAsync();

        IChatMessageDecorator decorator = Substitute.For<IChatMessageDecorator>();
        decorator
            .DecorateAsync(Arg.Any<ChatMessageReceivedEvent>(), Arg.Any<CancellationToken>())
            .Returns(new DecoratedChatMessage { Fragments = [], Badges = [] });

        ChatController controller = Build(db, decorator);

        IActionResult result = await controller.GetMessages(Broadcaster.ToString());

        List<DashboardChatMessageDto> messages = Data(result);
        messages.Should().HaveCount(2);
        messages.Single(m => m.Id == "m-twitch").Provider.Should().Be(AuthEnums.Platform.Twitch);
        messages.Single(m => m.Id == "m-kick").Provider.Should().Be(AuthEnums.Platform.Kick);
    }

    [Fact]
    public async Task GetMessages_decorates_every_row_with_its_own_reconstructed_event_oldest_first()
    {
        ChatControllerTestDbContext db = ChatControllerTestDbContext.New();
        db.Channels.Add(
            new()
            {
                Id = Broadcaster,
                OwnerUserId = Guid.CreateVersion7(),
                TwitchChannelId = "998877",
                Name = "stoney_eagle",
                NameNormalized = "stoney_eagle",
            }
        );
        db.ChatMessages.AddRange(
            new ChatMessage
            {
                Id = "msg-older",
                BroadcasterId = Broadcaster,
                UserId = "u1",
                Username = "viewer1",
                DisplayName = "Viewer1",
                UserType = "viewer",
                Message = "first",
                Fragments = [new() { Type = "text", Text = "first" }],
                Badges = [],
                CreatedAt = new(2026, 7, 1, 12, 0, 0, DateTimeKind.Utc),
            },
            new ChatMessage
            {
                Id = "msg-newer",
                BroadcasterId = Broadcaster,
                UserId = "u2",
                Username = "mod1",
                DisplayName = "Mod1",
                UserType = "moderator",
                Message = "second",
                Fragments = [new() { Type = "text", Text = "second" }],
                Badges = [],
                CreatedAt = new(2026, 7, 1, 12, 0, 1, DateTimeKind.Utc),
            }
        );
        await db.SaveChangesAsync();

        IChatMessageDecorator decorator = Substitute.For<IChatMessageDecorator>();
        decorator
            .DecorateAsync(Arg.Any<ChatMessageReceivedEvent>(), Arg.Any<CancellationToken>())
            .Returns(new DecoratedChatMessage { Fragments = [], Badges = [] });

        ChatController controller = Build(db, decorator);

        IActionResult result = await controller.GetMessages(Broadcaster.ToString());

        List<DashboardChatMessageDto> messages = Data(result);
        messages.Select(m => m.Id).Should().Equal("msg-older", "msg-newer");

        await decorator
            .Received(2)
            .DecorateAsync(Arg.Any<ChatMessageReceivedEvent>(), Arg.Any<CancellationToken>());
        await decorator
            .Received(1)
            .DecorateAsync(
                Arg.Is<ChatMessageReceivedEvent>(e =>
                    e.MessageId == "msg-older"
                    && e.BroadcasterId == Broadcaster
                    && e.TwitchBroadcasterId == "998877"
                    && e.IsModerator == false
                    && e.IsSubscriber == false
                    && e.IsBroadcaster == false
                    && e.Fragments.Count == 1
                    && e.Fragments[0].Text == "first"
                ),
                Arg.Any<CancellationToken>()
            );
        await decorator
            .Received(1)
            .DecorateAsync(
                Arg.Is<ChatMessageReceivedEvent>(e =>
                    e.MessageId == "msg-newer" && e.IsModerator == true && e.IsSubscriber == false
                ),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task GetMessages_falls_back_to_an_empty_twitch_broadcaster_id_when_the_channel_row_is_missing()
    {
        ChatControllerTestDbContext db = ChatControllerTestDbContext.New();
        // No Channel row seeded at all.
        db.ChatMessages.Add(
            new()
            {
                Id = "msg-1",
                BroadcasterId = Broadcaster,
                UserId = "u1",
                Username = "viewer1",
                DisplayName = "Viewer1",
                UserType = "viewer",
                Message = "hi",
                Fragments = [new() { Type = "text", Text = "hi" }],
                Badges = [],
                CreatedAt = DateTime.UtcNow,
            }
        );
        await db.SaveChangesAsync();

        IChatMessageDecorator decorator = Substitute.For<IChatMessageDecorator>();
        decorator
            .DecorateAsync(Arg.Any<ChatMessageReceivedEvent>(), Arg.Any<CancellationToken>())
            .Returns(new DecoratedChatMessage { Fragments = [], Badges = [] });

        ChatController controller = Build(db, decorator);

        await controller.GetMessages(Broadcaster.ToString());

        await decorator
            .Received(1)
            .DecorateAsync(
                Arg.Is<ChatMessageReceivedEvent>(e => e.TwitchBroadcasterId == string.Empty),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task GetMessages_rejects_an_invalid_channel_id_without_ever_calling_the_decorator()
    {
        ChatControllerTestDbContext db = ChatControllerTestDbContext.New();
        IChatMessageDecorator decorator = Substitute.For<IChatMessageDecorator>();
        ChatController controller = Build(db, decorator);

        IActionResult result = await controller.GetMessages("not-a-guid");

        result.Should().BeOfType<BadRequestObjectResult>();
        await decorator
            .DidNotReceive()
            .DecorateAsync(Arg.Any<ChatMessageReceivedEvent>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GetMessages_enriches_history_with_pronouns_avatar_role_and_the_rows_real_timestamp()
    {
        ChatControllerTestDbContext db = ChatControllerTestDbContext.New();
        db.Channels.Add(
            new()
            {
                Id = Broadcaster,
                OwnerUserId = Guid.CreateVersion7(),
                TwitchChannelId = "998877",
                Name = "stoney_eagle",
                NameNormalized = "stoney_eagle",
            }
        );
        DateTime created = new(2026, 7, 2, 9, 30, 15, DateTimeKind.Utc);
        db.ChatMessages.Add(
            new()
            {
                Id = "msg-1",
                BroadcasterId = Broadcaster,
                UserId = "twitch-42",
                Username = "viewer1",
                DisplayName = "Viewer1",
                UserType = "vip",
                Message = "hi",
                Fragments = [new() { Type = "text", Text = "hi" }],
                Badges = [],
                CreatedAt = created,
            }
        );
        await db.SaveChangesAsync();

        IChatMessageDecorator decorator = Substitute.For<IChatMessageDecorator>();
        decorator
            .DecorateAsync(Arg.Any<ChatMessageReceivedEvent>(), Arg.Any<CancellationToken>())
            .Returns(new DecoratedChatMessage { Fragments = [], Badges = [] });

        IHubUserEnricher enricher = Substitute.For<IHubUserEnricher>();
        enricher
            .EnrichAsync(Broadcaster, "twitch", "twitch-42", Arg.Any<CancellationToken>())
            .Returns(new HubUserEnrichment("Viewer1", "https://cdn/avatar.png", "She/Her", "Vip"));

        ChatController controller = Build(db, decorator, enricher: enricher);

        DashboardChatMessageDto message = Data(await controller.GetMessages(Broadcaster.ToString()))
            .Should()
            .ContainSingle()
            .Subject;

        // History carries the SAME enriched shape as the live hub: pronouns + avatar + role flags + real ts.
        message.Pronouns.Should().Be("She/Her");
        message.AvatarUrl.Should().Be("https://cdn/avatar.png");
        message.IsVip.Should().BeTrue();
        message.Timestamp.Should().Be(created.ToString("O"));
    }

    [Fact]
    public async Task GetMessages_history_carries_the_message_effect_name_of_each_stored_row()
    {
        ChatControllerTestDbContext db = ChatControllerTestDbContext.New();
        db.Channels.Add(
            new()
            {
                Id = Broadcaster,
                OwnerUserId = Guid.CreateVersion7(),
                TwitchChannelId = "998877",
                Name = "stoney_eagle",
                NameNormalized = "stoney_eagle",
            }
        );
        DateTime created = new(2026, 7, 2, 9, 30, 15, DateTimeKind.Utc);
        db.ChatMessages.Add(
            new()
            {
                Id = "msg-effect",
                BroadcasterId = Broadcaster,
                UserId = "twitch-42",
                Username = "viewer1",
                DisplayName = "Viewer1",
                UserType = "viewer",
                Message = "boom",
                Fragments = [new() { Type = "text", Text = "boom" }],
                Badges = [],
                MessageType = "power_ups_message_effect",
                AnimationId = "simmer",
                CreatedAt = created,
            }
        );
        db.ChatMessages.Add(
            new()
            {
                Id = "msg-plain",
                BroadcasterId = Broadcaster,
                UserId = "twitch-42",
                Username = "viewer1",
                DisplayName = "Viewer1",
                UserType = "viewer",
                Message = "plain",
                Fragments = [new() { Type = "text", Text = "plain" }],
                Badges = [],
                CreatedAt = created.AddSeconds(1),
            }
        );
        await db.SaveChangesAsync();

        IChatMessageDecorator decorator = Substitute.For<IChatMessageDecorator>();
        decorator
            .DecorateAsync(Arg.Any<ChatMessageReceivedEvent>(), Arg.Any<CancellationToken>())
            .Returns(new DecoratedChatMessage { Fragments = [], Badges = [] });
        ChatController controller = Build(db, decorator);

        List<DashboardChatMessageDto> history = Data(
            await controller.GetMessages(Broadcaster.ToString())
        );

        history.Should().HaveCount(2);
        DashboardChatMessageDto effect = history.Single(m => m.Id == "msg-effect");
        effect.MessageType.Should().Be("power_ups_message_effect");
        effect.AnimationId.Should().Be("simmer");
        DashboardChatMessageDto plain = history.Single(m => m.Id == "msg-plain");
        plain.MessageType.Should().Be("text");
        plain.AnimationId.Should().BeNull();
    }

    [Fact]
    public async Task GetMessages_history_carries_the_bot_reply_kind_and_the_stored_command_run()
    {
        ChatControllerTestDbContext db = ChatControllerTestDbContext.New();
        DateTime created = new(2026, 7, 2, 9, 30, 15, DateTimeKind.Utc);
        StoredCommandRun run = new(
            "sr",
            "daylight",
            true,
            new()
            {
                Effects = [CommandEffects.SongRequest],
                SongRequest = new(
                    true,
                    null,
                    "Daylight",
                    "Kodaline",
                    "spotify",
                    2,
                    "https://open.spotify.com/track/1",
                    "https://i.scdn.co/image/1"
                ),
            }
        );
        db.ChatMessages.Add(
            new()
            {
                Id = "msg-ask",
                BroadcasterId = Broadcaster,
                UserId = "twitch-42",
                Username = "viewer1",
                DisplayName = "Viewer1",
                UserType = "viewer",
                Message = "!sr daylight",
                Fragments = [new() { Type = "text", Text = "!sr daylight" }],
                Badges = [],
                CommandOutcomeJson = run.ToJson(),
                CreatedAt = created,
            }
        );
        db.ChatMessages.Add(
            new()
            {
                Id = "msg-answer",
                BroadcasterId = Broadcaster,
                UserId = "bot-1",
                Username = "nomnomzbot",
                DisplayName = "NomNomzBot",
                UserType = "viewer",
                Message = "Queued Daylight",
                Fragments = [new() { Type = "text", Text = "Queued Daylight" }],
                Badges = [],
                BotReplyKind = BotReplyKinds.Fun,
                AnswersMessageId = "msg-ask",
                CreatedAt = created.AddSeconds(1),
            }
        );
        await db.SaveChangesAsync();
        IChatMessageDecorator decorator = Substitute.For<IChatMessageDecorator>();
        decorator
            .DecorateAsync(Arg.Any<ChatMessageReceivedEvent>(), Arg.Any<CancellationToken>())
            .Returns(new DecoratedChatMessage { Fragments = [], Badges = [] });
        ChatController controller = Build(db, decorator);

        List<DashboardChatMessageDto> history = Data(
            await controller.GetMessages(Broadcaster.ToString())
        );

        DashboardChatMessageDto ask = history.Single(m => m.Id == "msg-ask");
        ask.BotReplyKind.Should().BeNull();
        ask.CommandOutcome.Should()
            .BeEquivalentTo(
                new CommandOutcomeDto(
                    "sr",
                    "daylight",
                    true,
                    [CommandEffects.SongRequest],
                    null,
                    null,
                    new(
                        true,
                        null,
                        "Daylight",
                        "Kodaline",
                        "spotify",
                        2,
                        "https://open.spotify.com/track/1",
                        "https://i.scdn.co/image/1"
                    )
                )
            );
        DashboardChatMessageDto answer = history.Single(m => m.Id == "msg-answer");
        answer.BotReplyKind.Should().Be(BotReplyKinds.Fun);
        answer.AnswersMessageId.Should().Be("msg-ask");
        answer.CommandOutcome.Should().BeNull();
    }

    [Fact]
    public void A_native_history_row_keeps_the_message_effect_name_of_its_stored_row()
    {
        ChatMessage row = new()
        {
            Id = "native-1",
            BroadcasterId = Broadcaster,
            UserId = "twitch-42",
            Username = "viewer1",
            DisplayName = "Viewer1",
            UserType = "viewer",
            Message = "boom",
            Kind = "notice",
            MessageType = "power_ups_message_effect",
            AnimationId = "cosmic-abyss",
            CreatedAt = new(2026, 7, 2, 9, 30, 15, DateTimeKind.Utc),
        };

        DashboardChatMessageDto dto = ChatHistoryMapper.MapNativeRow(row, Broadcaster.ToString());

        dto.MessageType.Should().Be("power_ups_message_effect");
        dto.AnimationId.Should().Be("cosmic-abyss");
    }

    [Fact]
    public async Task SendMessage_as_bot_returns_ok_when_the_bot_delivers_the_message_to_twitch()
    {
        ChatControllerTestDbContext db = ChatControllerTestDbContext.New();
        IChatProvider chat = Substitute.For<IChatProvider>();
        chat.SendMessageAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(true));
        ChatController controller = Build(db, Substitute.For<IChatMessageDecorator>(), chat: chat);

        IActionResult result = await controller.SendMessage(
            Broadcaster.ToString(),
            new("hello chat", SenderIdentity: "bot")
        );

        result.Should().BeOfType<OkObjectResult>();
        await chat.Received(1)
            .SendMessageAsync(Broadcaster, "hello chat", Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SendMessage_as_bot_is_refused_with_403_when_the_policy_refuses_and_nothing_is_sent()
    {
        ChatControllerTestDbContext db = ChatControllerTestDbContext.New();
        IChatProvider chat = Substitute.For<IChatProvider>();
        IOperatorChatSender operatorSender = Substitute.For<IOperatorChatSender>();
        ChatController controller = Build(
            db,
            Substitute.For<IChatMessageDecorator>(),
            chat: chat,
            operatorSender: operatorSender,
            senderPolicy: Policy(allowed: false)
        );

        IActionResult result = await controller.SendMessage(
            Broadcaster.ToString(),
            new("hello chat", SenderIdentity: "bot")
        );

        ObjectResult response = result.Should().BeOfType<ObjectResult>().Subject;
        response.StatusCode.Should().Be(403);
        await chat.DidNotReceive()
            .SendMessageAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
        // No silent fallback to "you".
        await operatorSender
            .DidNotReceive()
            .SendAsUserAsync(
                Arg.Any<Guid>(),
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task SendMessage_as_bot_asks_the_policy_with_the_caller_and_channel()
    {
        ChatControllerTestDbContext db = ChatControllerTestDbContext.New();
        IChatProvider chat = Substitute.For<IChatProvider>();
        chat.SendMessageAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(true));
        IChatSenderPolicy policy = Policy(allowed: true);
        ChatController controller = Build(
            db,
            Substitute.For<IChatMessageDecorator>(),
            chat: chat,
            senderPolicy: policy
        );

        await controller.SendMessage(
            Broadcaster.ToString(),
            new("hello chat", SenderIdentity: "bot")
        );

        await policy
            .Received(1)
            .CanSendAsBotAsync(OperatorUserId, Broadcaster, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GetSenderOptions_reports_whether_the_caller_may_send_as_the_bot()
    {
        ChatControllerTestDbContext db = ChatControllerTestDbContext.New();
        ChatController allowed = Build(
            db,
            Substitute.For<IChatMessageDecorator>(),
            senderPolicy: Policy(allowed: true)
        );
        ChatController refused = Build(
            db,
            Substitute.For<IChatMessageDecorator>(),
            senderPolicy: Policy(allowed: false)
        );

        IActionResult yes = await allowed.GetSenderOptions(Broadcaster.ToString());
        IActionResult no = await refused.GetSenderOptions(Broadcaster.ToString());

        yes.Should()
            .BeOfType<OkObjectResult>()
            .Which.Value.Should()
            .BeOfType<StatusResponseDto<ChatController.ChatSenderOptionsDto>>()
            .Which.Data!.CanSendAsBot.Should()
            .BeTrue();
        no.Should()
            .BeOfType<OkObjectResult>()
            .Which.Value.Should()
            .BeOfType<StatusResponseDto<ChatController.ChatSenderOptionsDto>>()
            .Which.Data!.CanSendAsBot.Should()
            .BeFalse();
    }

    [Fact]
    public async Task SendMessage_as_bot_returns_503_when_the_send_fails_instead_of_reporting_a_false_success()
    {
        ChatControllerTestDbContext db = ChatControllerTestDbContext.New();
        IChatProvider chat = Substitute.For<IChatProvider>();
        // The provider swallowed a Helix rejection (e.g. a dead token) and returned false — the controller must
        // NOT pretend the send worked (the old {data:true} lie); it reports 503 so the chat page shows the failure.
        chat.SendMessageAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(false));
        ChatController controller = Build(db, Substitute.For<IChatMessageDecorator>(), chat: chat);

        IActionResult result = await controller.SendMessage(
            Broadcaster.ToString(),
            new("hello chat", SenderIdentity: "bot")
        );

        ObjectResult response = result.Should().BeOfType<ObjectResult>().Subject;
        response.StatusCode.Should().Be(503);
    }

    [Fact]
    public async Task SendMessage_defaults_to_sending_as_the_logged_in_operator_not_the_bot()
    {
        ChatControllerTestDbContext db = ChatControllerTestDbContext.New();
        IChatProvider bot = Substitute.For<IChatProvider>();
        IOperatorChatSender operatorSender = Substitute.For<IOperatorChatSender>();
        operatorSender
            .SendAsUserAsync(
                Arg.Any<Guid>(),
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success("tw-msg-1"));
        ChatController controller = Build(
            db,
            Substitute.For<IChatMessageDecorator>(),
            chat: bot,
            operatorSender: operatorSender,
            currentUser: StubCurrentUser(OperatorUserId)
        );

        IActionResult result = await controller.SendMessage(
            Broadcaster.ToString(),
            new("hey there", ReplyToMessageId: "parent-99")
        );

        // The receipt carries Twitch's message id, so the chat page can match the live copy to its line.
        result
            .Should()
            .BeOfType<OkObjectResult>()
            .Which.Value.Should()
            .BeOfType<StatusResponseDto<ChatController.ChatSendReceiptDto>>()
            .Which.Data!.MessageId.Should()
            .Be("tw-msg-1");
        // Sent as the OPERATOR (their own account) with the caller's user id + reply parent — never the bot.
        await operatorSender
            .Received(1)
            .SendAsUserAsync(
                OperatorUserId,
                Broadcaster,
                "hey there",
                "parent-99",
                Arg.Any<CancellationToken>()
            );
        await bot.DidNotReceive()
            .SendMessageAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SendMessage_as_operator_surfaces_the_twitch_error_instead_of_a_false_success()
    {
        ChatControllerTestDbContext db = ChatControllerTestDbContext.New();
        IOperatorChatSender operatorSender = Substitute.For<IOperatorChatSender>();
        // The operator's own send was rejected (dead token, or they are banned/timed-out in this channel). The
        // controller must surface that honestly, never a {data:true} that lies the send landed.
        operatorSender
            .SendAsUserAsync(
                Arg.Any<Guid>(),
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(
                Result.Failure<string>(
                    "Your Twitch connection needs reconnecting.",
                    TwitchErrorCodes.NoToken
                )
            );
        ChatController controller = Build(
            db,
            Substitute.For<IChatMessageDecorator>(),
            operatorSender: operatorSender
        );

        IActionResult result = await controller.SendMessage(
            Broadcaster.ToString(),
            new("hey there")
        );

        result.Should().NotBeOfType<OkObjectResult>();
        ObjectResult response = result.Should().BeAssignableTo<ObjectResult>().Subject;
        response.StatusCode.Should().Be(409); // TwitchErrorCodes.NoToken → Conflict
    }

    [Fact]
    public async Task SendMessage_held_by_automod_answers_409_with_the_automod_held_code()
    {
        ChatControllerTestDbContext db = ChatControllerTestDbContext.New();
        IOperatorChatSender operatorSender = Substitute.For<IOperatorChatSender>();
        operatorSender
            .SendAsUserAsync(
                Arg.Any<Guid>(),
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(
                Result.Failure<string>(
                    "AutoMod is holding the message for review.",
                    TwitchErrorCodes.AutoModHeld
                )
            );
        ChatController controller = Build(
            db,
            Substitute.For<IChatMessageDecorator>(),
            operatorSender: operatorSender
        );

        IActionResult result = await controller.SendMessage(
            Broadcaster.ToString(),
            new("held words")
        );

        ObjectResult response = result.Should().BeAssignableTo<ObjectResult>().Subject;
        response.StatusCode.Should().Be(409);
        response
            .Value.Should()
            .BeOfType<StatusResponseDto<object>>()
            .Which.Code.Should()
            .Be(TwitchErrorCodes.AutoModHeld);
    }

    [Fact]
    public async Task SendMessage_as_operator_returns_401_when_there_is_no_authenticated_user()
    {
        ChatControllerTestDbContext db = ChatControllerTestDbContext.New();
        IOperatorChatSender operatorSender = Substitute.For<IOperatorChatSender>();
        ChatController controller = Build(
            db,
            Substitute.For<IChatMessageDecorator>(),
            operatorSender: operatorSender,
            currentUser: StubCurrentUser(null)
        );

        IActionResult result = await controller.SendMessage(
            Broadcaster.ToString(),
            new("hey there")
        );

        ObjectResult response = result.Should().BeAssignableTo<ObjectResult>().Subject;
        response.StatusCode.Should().Be(401);
        await operatorSender
            .DidNotReceive()
            .SendAsUserAsync(
                Arg.Any<Guid>(),
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            );
    }

    private static ITwitchWhispersApi WhispersAnswering(Result answer)
    {
        ITwitchWhispersApi whispers = Substitute.For<ITwitchWhispersApi>();
        whispers
            .SendWhisperAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(answer);
        return whispers;
    }

    [Fact]
    public async Task SendWhisper_whispers_from_the_logged_in_operators_own_account_to_the_target()
    {
        ChatControllerTestDbContext db = ChatControllerTestDbContext.New();
        ITwitchWhispersApi whispers = WhispersAnswering(Result.Success());
        ChatController controller = Build(db, Substitute.For<IChatMessageDecorator>());

        IActionResult result = await controller.SendWhisper(
            Broadcaster.ToString(),
            new("tw-42", "  see you at the raid  "),
            whispers,
            CancellationToken.None
        );

        result.Should().BeOfType<NoContentResult>();
        await whispers
            .Received(1)
            .SendWhisperAsync(
                OperatorUserId,
                "tw-42",
                "see you at the raid",
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task SendWhisper_passes_the_twitch_refusal_on_with_its_reason()
    {
        ChatControllerTestDbContext db = ChatControllerTestDbContext.New();
        ITwitchWhispersApi whispers = WhispersAnswering(
            Result.Failure("Reconnect Twitch to allow whispers.", TwitchErrorCodes.MissingScope)
        );
        ChatController controller = Build(db, Substitute.For<IChatMessageDecorator>());

        IActionResult result = await controller.SendWhisper(
            Broadcaster.ToString(),
            new("tw-42", "hello"),
            whispers,
            CancellationToken.None
        );

        ObjectResult response = result.Should().BeAssignableTo<ObjectResult>().Subject;
        response.StatusCode.Should().Be(403);
        response
            .Value.Should()
            .BeOfType<StatusResponseDto<object>>()
            .Which.Message.Should()
            .Be("Reconnect Twitch to allow whispers.");
    }

    [Theory]
    [InlineData("   ", 400)]
    [InlineData("hello", 401)]
    public async Task SendWhisper_refuses_an_empty_text_or_a_missing_user_and_sends_nothing(
        string message,
        int status
    )
    {
        ChatControllerTestDbContext db = ChatControllerTestDbContext.New();
        ITwitchWhispersApi whispers = WhispersAnswering(Result.Success());
        Guid? caller = status switch
        {
            401 => null,
            _ => OperatorUserId,
        };
        ChatController controller = Build(
            db,
            Substitute.For<IChatMessageDecorator>(),
            currentUser: StubCurrentUser(caller)
        );

        IActionResult result = await controller.SendWhisper(
            Broadcaster.ToString(),
            new("tw-42", message),
            whispers,
            CancellationToken.None
        );

        result.Should().BeAssignableTo<ObjectResult>().Which.StatusCode.Should().Be(status);
        await whispers
            .DidNotReceive()
            .SendWhisperAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task DeleteMessage_deletes_as_the_logged_in_operator_never_via_the_bots_tenant_path()
    {
        ChatControllerTestDbContext db = ChatControllerTestDbContext.New();
        IChatProvider bot = Substitute.For<IChatProvider>();
        IOperatorMessageDeleter deleter = Substitute.For<IOperatorMessageDeleter>();
        deleter
            .DeleteAsUserAsync(
                Arg.Any<Guid>(),
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success());
        ChatController controller = Build(
            db,
            Substitute.For<IChatMessageDecorator>(),
            chat: bot,
            operatorDeleter: deleter,
            currentUser: StubCurrentUser(OperatorUserId)
        );

        IActionResult result = await controller.DeleteMessage(Broadcaster.ToString(), "msg-1");

        result.Should().BeOfType<OkObjectResult>();
        // Routed through the OPERATOR deleter with the caller's user id — so Twitch attributes it to them, not the
        // broadcaster — and the bot's tenant delete path is NEVER touched when acting as the operator succeeds.
        await deleter
            .Received(1)
            .DeleteAsUserAsync(OperatorUserId, Broadcaster, "msg-1", Arg.Any<CancellationToken>());
        await bot.DidNotReceive()
            .DeleteMessageAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task DeleteMessage_falls_back_to_the_tenant_delete_only_when_the_operator_has_no_linked_twitch_identity()
    {
        ChatControllerTestDbContext db = ChatControllerTestDbContext.New();
        IChatProvider bot = Substitute.For<IChatProvider>();
        IOperatorMessageDeleter deleter = Substitute.For<IOperatorMessageDeleter>();
        // The one documented edge case: the operator has no linked Twitch identity to act as (no_token). The
        // controller falls back to the tenant delete rather than failing the moderation outright.
        deleter
            .DeleteAsUserAsync(
                Arg.Any<Guid>(),
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(
                Result.Failure("You have no linked Twitch identity.", TwitchErrorCodes.NoToken)
            );
        bot.DeleteMessageAsync(Broadcaster, "msg-1", Arg.Any<CancellationToken>()).Returns(true);
        ChatController controller = Build(
            db,
            Substitute.For<IChatMessageDecorator>(),
            chat: bot,
            operatorDeleter: deleter
        );

        IActionResult result = await controller.DeleteMessage(Broadcaster.ToString(), "msg-1");

        result.Should().BeOfType<OkObjectResult>();
        await bot.Received(1)
            .DeleteMessageAsync(Broadcaster, "msg-1", Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task DeleteMessage_reports_a_refused_tenant_fallback_instead_of_claiming_success()
    {
        ChatControllerTestDbContext db = ChatControllerTestDbContext.New();
        IChatProvider bot = Substitute.For<IChatProvider>();
        IOperatorMessageDeleter deleter = Substitute.For<IOperatorMessageDeleter>();
        deleter
            .DeleteAsUserAsync(
                Arg.Any<Guid>(),
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(
                Result.Failure("You have no linked Twitch identity.", TwitchErrorCodes.NoToken)
            );
        // The tenant delete answers false when the platform refused, the channel has no usable token, or the
        // platform is not connected. The message is still in chat; the moderator must not be told it is gone.
        bot.DeleteMessageAsync(Broadcaster, "msg-1", Arg.Any<CancellationToken>()).Returns(false);
        ChatController controller = Build(
            db,
            Substitute.For<IChatMessageDecorator>(),
            chat: bot,
            operatorDeleter: deleter
        );

        IActionResult result = await controller.DeleteMessage(Broadcaster.ToString(), "msg-1");

        ObjectResult response = result.Should().BeAssignableTo<ObjectResult>().Subject;
        response.StatusCode.Should().Be(409);
    }

    [Fact]
    public async Task DeleteMessage_surfaces_a_twitch_rejection_and_never_silently_retries_as_the_broadcaster()
    {
        ChatControllerTestDbContext db = ChatControllerTestDbContext.New();
        IChatProvider bot = Substitute.For<IChatProvider>();
        IOperatorMessageDeleter deleter = Substitute.For<IOperatorMessageDeleter>();
        // Twitch rejected the operator's own delete (e.g. rate-limited, or they are not actually a mod there). This is
        // NOT the no-token edge case, so the controller must surface it honestly — never fall back to a broadcaster-
        // attributed retry that would both mis-attribute AND lie {data:true}.
        deleter
            .DeleteAsUserAsync(
                Arg.Any<Guid>(),
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Failure("Slow down.", TwitchErrorCodes.RateLimited));
        ChatController controller = Build(
            db,
            Substitute.For<IChatMessageDecorator>(),
            chat: bot,
            operatorDeleter: deleter
        );

        IActionResult result = await controller.DeleteMessage(Broadcaster.ToString(), "msg-1");

        ObjectResult response = result.Should().BeAssignableTo<ObjectResult>().Subject;
        response.StatusCode.Should().Be(429); // TwitchErrorCodes.RateLimited → Too Many Requests
        await bot.DidNotReceive()
            .DeleteMessageAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task DeleteMessage_returns_401_and_deletes_nothing_when_there_is_no_authenticated_user()
    {
        ChatControllerTestDbContext db = ChatControllerTestDbContext.New();
        IChatProvider bot = Substitute.For<IChatProvider>();
        IOperatorMessageDeleter deleter = Substitute.For<IOperatorMessageDeleter>();
        ChatController controller = Build(
            db,
            Substitute.For<IChatMessageDecorator>(),
            chat: bot,
            operatorDeleter: deleter,
            currentUser: StubCurrentUser(null)
        );

        IActionResult result = await controller.DeleteMessage(Broadcaster.ToString(), "msg-1");

        ObjectResult response = result.Should().BeAssignableTo<ObjectResult>().Subject;
        response.StatusCode.Should().Be(401);
        await deleter
            .DidNotReceive()
            .DeleteAsUserAsync(
                Arg.Any<Guid>(),
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            );
        await bot.DidNotReceive()
            .DeleteMessageAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task DeleteMessage_rejects_an_invalid_channel_id_without_deleting()
    {
        ChatControllerTestDbContext db = ChatControllerTestDbContext.New();
        IOperatorMessageDeleter deleter = Substitute.For<IOperatorMessageDeleter>();
        ChatController controller = Build(
            db,
            Substitute.For<IChatMessageDecorator>(),
            operatorDeleter: deleter
        );

        IActionResult result = await controller.DeleteMessage("not-a-guid", "msg-1");

        result.Should().BeOfType<BadRequestObjectResult>();
        await deleter
            .DidNotReceive()
            .DeleteAsUserAsync(
                Arg.Any<Guid>(),
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task GetEmotes_returns_the_channel_catalogue_flattened_for_the_composer()
    {
        ChatControllerTestDbContext db = ChatControllerTestDbContext.New();
        IChatEmoteCatalogue catalogue = Substitute.For<IChatEmoteCatalogue>();
        catalogue
            .GetForChannelAsync(
                Broadcaster,
                OperatorUserId,
                ChatEmoteSender.Operator,
                Arg.Any<CancellationToken>()
            )
            .Returns(
                Result.Success<IReadOnlyList<ChatEmote>>([
                    new(
                        EmoteProvider.SevenTv,
                        "7tv-1",
                        "catJAM",
                        new Dictionary<string, string> { ["1"] = "https://7tv/catJAM" },
                        Animated: true,
                        ZeroWidth: false,
                        StaticUrls: new Dictionary<string, string>
                        {
                            ["1"] = "https://7tv/catJAM_static",
                        }
                    ),
                ])
            );
        ChatController controller = Build(
            db,
            Substitute.For<IChatMessageDecorator>(),
            emoteCatalogue: catalogue
        );

        IActionResult result = await controller.GetEmotes(Broadcaster.ToString());

        OkObjectResult ok = result.Should().BeOfType<OkObjectResult>().Subject;
        StatusResponseDto<IReadOnlyList<ChatController.ChatEmoteCatalogueDto>> body =
            (StatusResponseDto<IReadOnlyList<ChatController.ChatEmoteCatalogueDto>>)ok.Value!;
        ChatController.ChatEmoteCatalogueDto emote = body.Data!.Should().ContainSingle().Subject;
        emote.Code.Should().Be("catJAM");
        emote.Provider.Should().Be("SevenTv");
        emote.Animated.Should().BeTrue();
        emote.Urls["1"].Should().Be("https://7tv/catJAM");
        emote.StaticUrls!["1"].Should().Be("https://7tv/catJAM_static");
    }

    [Fact]
    public async Task GetEmotes_json_says_whose_each_emote_is_and_where_it_comes_from()
    {
        ChatControllerTestDbContext db = ChatControllerTestDbContext.New();
        IChatEmoteCatalogue catalogue = Substitute.For<IChatEmoteCatalogue>();
        catalogue
            .GetForChannelAsync(
                Broadcaster,
                OperatorUserId,
                ChatEmoteSender.Operator,
                Arg.Any<CancellationToken>()
            )
            .Returns(
                Result.Success<IReadOnlyList<ChatEmote>>([
                    new(
                        EmoteProvider.Twitch,
                        "emote-42",
                        "thirdSub",
                        new Dictionary<string, string> { ["1"] = "https://cdn/42" },
                        Animated: false,
                        ZeroWidth: false,
                        SetId: "8",
                        OwnerId: "999",
                        Type: "subscriptions",
                        Tier: 2,
                        Origin: ChatEmoteOrigin.Other,
                        OwnerChannel: new ChatEmoteOwner(
                            "999",
                            "thirdchan",
                            "ThirdChan",
                            null,
                            "https://img/thirdchan.png"
                        )
                    ),
                    new(
                        EmoteProvider.SevenTv,
                        "7tv-1",
                        "peepo",
                        new Dictionary<string, string> { ["1"] = "https://7tv/peepo" },
                        Animated: false,
                        ZeroWidth: false,
                        Origin: ChatEmoteOrigin.Global
                    ),
                ])
            );
        ChatController controller = Build(
            db,
            Substitute.For<IChatMessageDecorator>(),
            emoteCatalogue: catalogue
        );

        IActionResult result = await controller.GetEmotes(Broadcaster.ToString());

        OkObjectResult ok = result.Should().BeOfType<OkObjectResult>().Subject;
        StatusResponseDto<IReadOnlyList<ChatController.ChatEmoteCatalogueDto>> body =
            (StatusResponseDto<IReadOnlyList<ChatController.ChatEmoteCatalogueDto>>)ok.Value!;
        JsonSerializerOptions wire = new()
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            DefaultIgnoreCondition = System
                .Text
                .Json
                .Serialization
                .JsonIgnoreCondition
                .WhenWritingNull,
        };
        JsonElement sub = JsonSerializer.SerializeToElement(body.Data![0], wire);
        sub.GetProperty("id").GetString().Should().Be("emote-42");
        sub.GetProperty("code").GetString().Should().Be("thirdSub");
        sub.GetProperty("type").GetString().Should().Be("subscriptions");
        sub.GetProperty("tier").GetInt32().Should().Be(2);
        sub.GetProperty("origin").GetString().Should().Be("other");
        sub.GetProperty("ownerId").GetString().Should().Be("999");
        sub.GetProperty("ownerLogin").GetString().Should().Be("thirdchan");
        sub.GetProperty("ownerName").GetString().Should().Be("ThirdChan");
        sub.GetProperty("ownerAvatarUrl").GetString().Should().Be("https://img/thirdchan.png");

        JsonElement global = JsonSerializer.SerializeToElement(body.Data![1], wire);
        global.GetProperty("origin").GetString().Should().Be("global");
        global.TryGetProperty("ownerId", out JsonElement _).Should().BeFalse();
    }

    [Fact]
    public async Task GetEmotes_rejects_an_invalid_channel_id()
    {
        ChatControllerTestDbContext db = ChatControllerTestDbContext.New();
        ChatController controller = Build(db, Substitute.For<IChatMessageDecorator>());

        IActionResult result = await controller.GetEmotes("not-a-guid");

        result.Should().BeOfType<BadRequestObjectResult>();
    }

    [Fact]
    public async Task GetEmotes_returns_401_when_no_operator_is_authenticated()
    {
        // The catalogue's user-emotes source is the operator's OWN emotes, so an unresolved operator can't build
        // one — reject before touching the catalogue rather than silently keying it to the wrong actor.
        ChatControllerTestDbContext db = ChatControllerTestDbContext.New();
        IChatEmoteCatalogue catalogue = Substitute.For<IChatEmoteCatalogue>();
        ChatController controller = Build(
            db,
            Substitute.For<IChatMessageDecorator>(),
            currentUser: StubCurrentUser(null),
            emoteCatalogue: catalogue
        );

        IActionResult result = await controller.GetEmotes(Broadcaster.ToString());

        ObjectResult response = result.Should().BeAssignableTo<ObjectResult>().Subject;
        response.StatusCode.Should().Be(401);
        await catalogue
            .DidNotReceive()
            .GetForChannelAsync(
                Arg.Any<Guid>(),
                Arg.Any<Guid>(),
                Arg.Any<ChatEmoteSender>(),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task GetEmotes_scopes_the_catalogue_to_the_bot_when_senderIdentity_is_bot()
    {
        // The composer's You/Bot toggle must reach the catalogue so a bot-composed message is offered only the
        // emotes the bot can actually send — not the operator's personal subscription emotes.
        ChatControllerTestDbContext db = ChatControllerTestDbContext.New();
        IChatEmoteCatalogue catalogue = Substitute.For<IChatEmoteCatalogue>();
        catalogue
            .GetForChannelAsync(
                Broadcaster,
                OperatorUserId,
                ChatEmoteSender.Bot,
                Arg.Any<CancellationToken>()
            )
            .Returns(
                Result.Success<IReadOnlyList<ChatEmote>>([
                    new(
                        EmoteProvider.Twitch,
                        "global-1",
                        "Kappa",
                        new Dictionary<string, string> { ["1"] = "https://twitch/Kappa" },
                        Animated: false,
                        ZeroWidth: false
                    ),
                ])
            );
        ChatController controller = Build(
            db,
            Substitute.For<IChatMessageDecorator>(),
            emoteCatalogue: catalogue
        );

        IActionResult result = await controller.GetEmotes(Broadcaster.ToString(), "bot");

        OkObjectResult ok = result.Should().BeOfType<OkObjectResult>().Subject;
        StatusResponseDto<IReadOnlyList<ChatController.ChatEmoteCatalogueDto>> body =
            (StatusResponseDto<IReadOnlyList<ChatController.ChatEmoteCatalogueDto>>)ok.Value!;
        body.Data!.Should().ContainSingle().Which.Code.Should().Be("Kappa");
        // The operator-scoped overload must NOT have been used for a bot-composed message.
        await catalogue
            .DidNotReceive()
            .GetForChannelAsync(
                Broadcaster,
                OperatorUserId,
                ChatEmoteSender.Operator,
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task A_native_gif_fragment_survives_the_stored_fragment_column()
    {
        // Scrollback re-renders every line from this column, so a fragment field the column cannot carry comes
        // back missing however correct the live path is — and a GIF with no url renders as its caption text.
        // The read clears the change tracker first, so it sees what the column stored rather than the instance
        // that was written to it.
        using ChatControllerTestDbContext db = ChatControllerTestDbContext.New();
        db.ChatMessages.Add(
            new()
            {
                Id = "msg-gif",
                BroadcasterId = Broadcaster,
                UserId = "u1",
                Username = "kanawanagasaki",
                DisplayName = "Kanawanagasaki",
                UserType = "subscriber",
                Message = "[Umaru-Chan Ramen GIF by HIDIVE]",
                Fragments =
                [
                    new()
                    {
                        Type = "gif",
                        Text = "[Umaru-Chan Ramen GIF by HIDIVE]",
                        GifId = "U6kGxfqszGeUBFnOT8",
                        GifUrl = "https://media2.giphy.com/media/U6kGxfqszGeUBFnOT8/giphy.gif",
                    },
                ],
                Badges = [],
                CreatedAt = new(2026, 9, 6, 12, 59, 16, DateTimeKind.Utc),
            }
        );
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        ChatMessage row = await db.ChatMessages.SingleAsync();

        ChatMessageFragment stored = row.Fragments.Should().ContainSingle().Subject;
        stored.Type.Should().Be("gif");
        stored.GifUrl.Should().Be("https://media2.giphy.com/media/U6kGxfqszGeUBFnOT8/giphy.gif");
        // The id is what tells two GIFs apart; a row that kept the url and lost the id still looks right on
        // screen and is useless to anything that has to identify which GIF was sent.
        stored.GifId.Should().Be("U6kGxfqszGeUBFnOT8");
        stored.Text.Should().Be("[Umaru-Chan Ramen GIF by HIDIVE]");
    }

    private static List<DashboardChatMessageDto> Data(IActionResult result)
    {
        result.Should().BeOfType<OkObjectResult>();
        OkObjectResult ok = (OkObjectResult)result;
        StatusResponseDto<List<DashboardChatMessageDto>> body =
            (StatusResponseDto<List<DashboardChatMessageDto>>)ok.Value!;
        return body.Data!;
    }

    // ── chat-mode settings — genuinely wired to Helix Update/Get Chat Settings (S066d) ──────────

    private static ChatController BuildWithChatApi(ITwitchChatApi chatApi)
    {
        ChatControllerTestDbContext db = ChatControllerTestDbContext.New();

        return new(
            db,
            Substitute.For<IChatProvider>(),
            chatApi,
            Substitute.For<IChatMessageDecorator>(),
            StubCurrentUser(OperatorUserId),
            Substitute.For<IOperatorChatSender>(),
            Substitute.For<IOperatorMessageDeleter>(),
            Substitute.For<IChatEmoteCatalogue>(),
            Substitute.For<IHubUserEnricher>(),
            Substitute.For<IChatSearchService>(),
            new ChatThreadService(db),
            new ChatHintService(db),
            Substitute.For<IActionAuthorizationService>(),
            Substitute.For<IChatSenderPolicy>(),
            TestChatEventHistory.On(db)
        );
    }

    [Fact]
    public async Task GetSettings_maps_the_real_Helix_response_including_unique_and_nonmod_delay()
    {
        ITwitchChatApi chatApi = Substitute.For<ITwitchChatApi>();
        chatApi
            .GetChatSettingsAsync(Broadcaster, Arg.Any<CancellationToken>())
            .Returns(
                Result<TwitchChatSettings>.Success(
                    new TwitchChatSettings(
                        BroadcasterId: "998877",
                        EmoteMode: true,
                        FollowerMode: true,
                        FollowerModeDuration: 15,
                        ModeratorId: "998877",
                        NonModeratorChatDelay: true,
                        NonModeratorChatDelayDuration: 6,
                        SlowMode: true,
                        SlowModeWaitTime: 12,
                        SubscriberMode: false,
                        UniqueChatMode: true
                    )
                )
            );
        ChatController controller = BuildWithChatApi(chatApi);

        IActionResult result = await controller.GetSettings(Broadcaster.ToString(), default);

        OkObjectResult ok = result.Should().BeOfType<OkObjectResult>().Subject;
        ChatController.ChatSettingsDto dto = (
            (StatusResponseDto<ChatController.ChatSettingsDto>)ok.Value!
        ).Data!;

        dto.SlowMode.Should().BeTrue();
        dto.SlowModeDelay.Should().Be(12);
        dto.FollowersOnly.Should().BeTrue();
        dto.FollowersOnlyDuration.Should().Be(15);
        dto.UniqueChatMode.Should().BeTrue();
        dto.NonModeratorChatDelay.Should().BeTrue();
        dto.NonModeratorChatDelayDuration.Should().Be(6);
    }

    [Fact]
    public async Task UpdateSettings_sends_slow_followers_unique_and_nonmod_delay_to_the_real_Helix_patch()
    {
        ITwitchChatApi chatApi = Substitute.For<ITwitchChatApi>();
        chatApi
            .UpdateChatSettingsAsync(
                Broadcaster,
                Arg.Any<UpdateChatSettingsRequest>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(callInfo =>
            {
                UpdateChatSettingsRequest sent = callInfo.Arg<UpdateChatSettingsRequest>();
                // Prove the request the controller actually sends to Twitch carries every field —
                // returning it back as if Twitch echoed the applied settings.
                return Result<TwitchChatSettings>.Success(
                    new TwitchChatSettings(
                        BroadcasterId: "998877",
                        EmoteMode: sent.EmoteMode ?? false,
                        FollowerMode: sent.FollowerMode ?? false,
                        FollowerModeDuration: sent.FollowerModeDuration,
                        ModeratorId: "998877",
                        NonModeratorChatDelay: sent.NonModeratorChatDelay,
                        NonModeratorChatDelayDuration: sent.NonModeratorChatDelayDuration,
                        SlowMode: sent.SlowMode ?? false,
                        SlowModeWaitTime: sent.SlowModeWaitTime,
                        SubscriberMode: sent.SubscriberMode ?? false,
                        UniqueChatMode: sent.UniqueChatMode ?? false
                    )
                );
            });
        ChatController controller = BuildWithChatApi(chatApi);

        ChatController.ChatSettingsDto request = new(
            SlowMode: true,
            SlowModeDelay: 30,
            SubscriberOnly: false,
            EmotesOnly: false,
            FollowersOnly: true,
            FollowersOnlyDuration: 10,
            UniqueChatMode: true,
            NonModeratorChatDelay: true,
            NonModeratorChatDelayDuration: 4
        );

        IActionResult result = await controller.UpdateSettings(
            Broadcaster.ToString(),
            request,
            default
        );

        await chatApi
            .Received(1)
            .UpdateChatSettingsAsync(
                Broadcaster,
                Arg.Is<UpdateChatSettingsRequest>(r =>
                    r.SlowMode == true
                    && r.SlowModeWaitTime == 30
                    && r.FollowerMode == true
                    && r.FollowerModeDuration == 10
                    && r.UniqueChatMode == true
                    && r.NonModeratorChatDelay == true
                    && r.NonModeratorChatDelayDuration == 4
                ),
                Arg.Any<CancellationToken>()
            );

        OkObjectResult ok = result.Should().BeOfType<OkObjectResult>().Subject;
        ChatController.ChatSettingsDto dto = (
            (StatusResponseDto<ChatController.ChatSettingsDto>)ok.Value!
        ).Data!;
        dto.UniqueChatMode.Should().BeTrue();
        dto.NonModeratorChatDelay.Should().BeTrue();
        dto.NonModeratorChatDelayDuration.Should().Be(4);
    }

    [Fact]
    public async Task PatchSettings_merges_uniqueChatMode_onto_the_live_Helix_settings_before_patching()
    {
        ITwitchChatApi chatApi = Substitute.For<ITwitchChatApi>();
        chatApi
            .GetChatSettingsAsync(Broadcaster, Arg.Any<CancellationToken>())
            .Returns(
                Result<TwitchChatSettings>.Success(
                    new TwitchChatSettings(
                        BroadcasterId: "998877",
                        EmoteMode: false,
                        FollowerMode: false,
                        FollowerModeDuration: null,
                        ModeratorId: "998877",
                        NonModeratorChatDelay: false,
                        NonModeratorChatDelayDuration: null,
                        SlowMode: false,
                        SlowModeWaitTime: null,
                        SubscriberMode: false,
                        UniqueChatMode: false
                    )
                )
            );
        chatApi
            .UpdateChatSettingsAsync(
                Broadcaster,
                Arg.Any<UpdateChatSettingsRequest>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(callInfo =>
            {
                UpdateChatSettingsRequest sent = callInfo.Arg<UpdateChatSettingsRequest>();
                return Result<TwitchChatSettings>.Success(
                    new TwitchChatSettings(
                        BroadcasterId: "998877",
                        EmoteMode: sent.EmoteMode ?? false,
                        FollowerMode: sent.FollowerMode ?? false,
                        FollowerModeDuration: sent.FollowerModeDuration,
                        ModeratorId: "998877",
                        NonModeratorChatDelay: sent.NonModeratorChatDelay,
                        NonModeratorChatDelayDuration: sent.NonModeratorChatDelayDuration,
                        SlowMode: sent.SlowMode ?? false,
                        SlowModeWaitTime: sent.SlowModeWaitTime,
                        SubscriberMode: sent.SubscriberMode ?? false,
                        UniqueChatMode: sent.UniqueChatMode ?? false
                    )
                );
            });
        ChatController controller = BuildWithChatApi(chatApi);

        using JsonDocument patchDoc = JsonDocument.Parse("""{ "uniqueChatMode": true }""");

        IActionResult result = await controller.PatchSettings(
            Broadcaster.ToString(),
            patchDoc.RootElement,
            default
        );

        await chatApi
            .Received(1)
            .UpdateChatSettingsAsync(
                Broadcaster,
                Arg.Is<UpdateChatSettingsRequest>(r =>
                    r.UniqueChatMode == true && r.SlowMode == false && r.FollowerMode == false
                ),
                Arg.Any<CancellationToken>()
            );

        OkObjectResult ok = result.Should().BeOfType<OkObjectResult>().Subject;
        ChatController.ChatSettingsDto dto = (
            (StatusResponseDto<ChatController.ChatSettingsDto>)ok.Value!
        ).Data!;
        dto.UniqueChatMode.Should().BeTrue();
    }
}
