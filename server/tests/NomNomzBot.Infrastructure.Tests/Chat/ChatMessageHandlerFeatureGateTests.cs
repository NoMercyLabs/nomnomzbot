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

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Abstractions.RateLimiting;
using NomNomzBot.Application.Abstractions.Templating;
using NomNomzBot.Application.Chat.Services;
using NomNomzBot.Application.Commands.Builtin;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Domain.Chat.Events;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Chat.EventHandlers;
using NomNomzBot.Infrastructure.Platform.Security;
using NomNomzBot.Infrastructure.Tests.Commands;
using NomNomzBot.Infrastructure.Tests.Commands.Builtins;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Chat;

/// <summary>
/// A built-in whose feature area is inactive for the channel (song requests off, or no music provider
/// connected) says nothing in chat and starts no cooldown. A short-lived state of an active feature (a closed
/// queue, a provider outage) still answers. A base command is never gated.
/// </summary>
public sealed class ChatMessageHandlerFeatureGateTests
{
    private static readonly Guid Broadcaster = Guid.Parse("0198a000-0000-7000-8000-00000000f001");

    [Fact]
    public async Task Sr_with_song_requests_off_sends_nothing_and_starts_no_cooldown()
    {
        MusicChannelFixture music = new(songRequestsOn: false, provider: "spotify");
        (ChatMessageHandler sut, IInboundOriginChatSender chat, ICooldownManager cooldowns) = Build(
            music,
            fallbackRow: false
        );

        await sut.HandleAsync(Event("!sr some song"), CancellationToken.None);

        await AssertNothingSentAsync(chat);
        cooldowns.DidNotReceiveWithAnyArgs().SetCooldown(default!, default!, default, default!);
    }

    [Fact]
    public async Task Sr_with_no_music_provider_connected_sends_nothing()
    {
        MusicChannelFixture music = new(songRequestsOn: true, provider: null);
        (ChatMessageHandler sut, IInboundOriginChatSender chat, _) = Build(
            music,
            fallbackRow: false
        );

        await sut.HandleAsync(Event("!sr some song"), CancellationToken.None);

        await AssertNothingSentAsync(chat);
    }

    [Fact]
    public async Task Sr_with_song_requests_off_sends_nothing_on_the_fallback_path_too()
    {
        MusicChannelFixture music = new(songRequestsOn: false, provider: "spotify");
        (ChatMessageHandler sut, IInboundOriginChatSender chat, _) = Build(
            music,
            fallbackRow: true
        );

        await sut.HandleAsync(Event("!sr some song"), CancellationToken.None);

        await AssertNothingSentAsync(chat);
    }

    [Fact]
    public async Task Sr_with_a_closed_queue_still_replies()
    {
        MusicChannelFixture music = new(songRequestsOn: true, provider: "spotify", "SR_CLOSED");
        (ChatMessageHandler sut, IInboundOriginChatSender chat, _) = Build(
            music,
            fallbackRow: false
        );

        await sut.HandleAsync(Event("!sr some song"), CancellationToken.None);

        await AssertRepliedAsync(chat);
    }

    [Fact]
    public async Task Sr_during_a_provider_outage_still_replies()
    {
        MusicChannelFixture music = new(
            songRequestsOn: true,
            provider: "spotify",
            "SERVICE_UNAVAILABLE"
        );
        (ChatMessageHandler sut, IInboundOriginChatSender chat, _) = Build(
            music,
            fallbackRow: false
        );

        await sut.HandleAsync(Event("!sr some song"), CancellationToken.None);

        await AssertRepliedAsync(chat);
    }

    [Fact]
    public async Task A_playback_command_with_no_music_provider_sends_nothing()
    {
        MusicChannelFixture music = new(songRequestsOn: true, provider: null);
        (ChatMessageHandler sut, IInboundOriginChatSender chat, _) = Build(
            music,
            fallbackRow: false,
            new TaggedStub("song", BuiltinFeatureAreas.MusicPlayback)
        );

        await sut.HandleAsync(Event("!song"), CancellationToken.None);

        await AssertNothingSentAsync(chat);
    }

    [Fact]
    public async Task A_playback_command_with_a_provider_connected_replies_even_with_song_requests_off()
    {
        MusicChannelFixture music = new(songRequestsOn: false, provider: "spotify");
        (ChatMessageHandler sut, IInboundOriginChatSender chat, _) = Build(
            music,
            fallbackRow: false,
            new TaggedStub("song", BuiltinFeatureAreas.MusicPlayback)
        );

        await sut.HandleAsync(Event("!song"), CancellationToken.None);

        await AssertRepliedAsync(chat);
    }

    [Fact]
    public async Task A_base_command_still_replies_when_the_music_areas_are_inactive()
    {
        MusicChannelFixture music = new(songRequestsOn: false, provider: null);
        (ChatMessageHandler sut, IInboundOriginChatSender chat, _) = Build(
            music,
            fallbackRow: false,
            new TaggedStub("uptime", null)
        );

        await sut.HandleAsync(Event("!uptime"), CancellationToken.None);

        await AssertRepliedAsync(chat);
    }

    [Fact]
    public async Task A_command_line_the_chat_filter_removed_sends_no_echo()
    {
        MusicChannelFixture music = new(songRequestsOn: false, provider: null);
        (ChatMessageHandler sut, IInboundOriginChatSender chat, _) = Build(
            music,
            fallbackRow: false,
            new TaggedStub("uptime", null)
        );
        ChatMessageReceivedEvent filtered = Event("!uptime");
        filtered.WasFiltered = true;

        await sut.HandleAsync(filtered, CancellationToken.None);

        await AssertNothingSentAsync(chat);
    }

    [Fact]
    public async Task A_system_command_replies_with_no_channel_row_for_it()
    {
        MusicChannelFixture music = new(songRequestsOn: false, provider: null);
        (ChatMessageHandler sut, IInboundOriginChatSender chat, _) = Build(
            music,
            fallbackRow: false,
            new TaggedStub("permit", null, isAlwaysOn: true)
        );

        await sut.HandleAsync(Event("!permit"), CancellationToken.None);

        await AssertRepliedAsync(chat);
    }

    [Fact]
    public async Task A_system_command_replies_even_when_the_channel_row_disables_it()
    {
        MusicChannelFixture music = new(songRequestsOn: false, provider: null);
        (ChatMessageHandler sut, IInboundOriginChatSender chat, _) = Build(
            music,
            fallbackRow: false,
            new TaggedStub("permit", null, isAlwaysOn: true),
            disabledRow: true
        );

        await sut.HandleAsync(Event("!permit"), CancellationToken.None);

        await AssertRepliedAsync(chat);
    }

    [Fact]
    public async Task An_ordinary_command_stays_silent_when_the_channel_row_disables_it()
    {
        MusicChannelFixture music = new(songRequestsOn: false, provider: null);
        (ChatMessageHandler sut, IInboundOriginChatSender chat, _) = Build(
            music,
            fallbackRow: false,
            new TaggedStub("uptime", null),
            disabledRow: true
        );

        await sut.HandleAsync(Event("!uptime"), CancellationToken.None);

        await AssertNothingSentAsync(chat);
    }

    private static async Task AssertNothingSentAsync(IInboundOriginChatSender chat)
    {
        await chat.DidNotReceiveWithAnyArgs().SendReplyAsync(default, default!, default!, default!);
        await chat.DidNotReceiveWithAnyArgs().SendMessageAsync(default, default!, default!);
    }

    private static async Task AssertRepliedAsync(IInboundOriginChatSender chat) =>
        await chat.Received(1)
            .SendReplyAsync(
                Broadcaster,
                Arg.Any<string>(),
                "msg-1",
                Arg.Is<string>(text => text.Length > 0),
                Arg.Any<CancellationToken>()
            );

    private static (
        ChatMessageHandler Sut,
        IInboundOriginChatSender Chat,
        ICooldownManager Cooldowns
    ) Build(
        MusicChannelFixture music,
        bool fallbackRow,
        IBuiltinCommand? stub = null,
        bool disabledRow = false
    )
    {
        IBuiltinCommand builtin = stub ?? music.SongRequest;
        ChannelContext ctx = new()
        {
            BroadcasterId = Broadcaster,
            TwitchChannelId = "tw-777",
            ChannelName = "stoney_eagle",
        };
        if (disabledRow)
            ctx.DisabledBuiltins[builtin.BuiltinKey] = 0;
        if (fallbackRow)
            ctx.Commands[builtin.BuiltinKey] = new()
            {
                Name = builtin.BuiltinKey,
                TemplateResponses = [],
                GlobalCooldown = 0,
                UserCooldown = 0,
                MinPermissionLevel = 0,
                Tier = "template",
            };

        IChannelRegistry registry = Substitute.For<IChannelRegistry>();
        registry.Get(Broadcaster).Returns(ctx);
        IBuiltinCommandCatalog builtins = Substitute.For<IBuiltinCommandCatalog>();
        builtins.Get(builtin.BuiltinKey).Returns(builtin);

        IInboundOriginChatSender chat = Substitute.For<IInboundOriginChatSender>();
        chat.SendReplyAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success());
        chat.SendMessageAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success());
        ICooldownManager cooldowns = Substitute.For<ICooldownManager>();

        ChatMessageHandler sut = new(
            registry,
            Substitute.For<IServiceScopeFactory>(),
            cooldowns,
            TestReplyDispatcher.Over(chat),
            Substitute.For<IPipelineEngine>(),
            builtins,
            Substitute.For<ITemplateResolver>(),
            Substitute.For<IEventBus>(),
            new(),
            TimeProvider.System,
            new OutboundSanctionAccessor(),
            TestBuiltinComposer.Create(),
            NullLogger<ChatMessageHandler>.Instance,
            featureGate: music.Gate
        );
        return (sut, chat, cooldowns);
    }

    private static ChatMessageReceivedEvent Event(string message) =>
        new()
        {
            Provider = AuthEnums.Platform.Twitch,
            BroadcasterId = Broadcaster,
            MessageId = "msg-1",
            TwitchBroadcasterId = "tw-777",
            UserId = "tw-viewer-1",
            UserDisplayName = "Viewer",
            UserLogin = "viewer",
            Message = message,
            Fragments = [],
            Badges = [],
            IsSubscriber = false,
            IsVip = false,
            IsModerator = false,
            IsBroadcaster = false,
        };

    private sealed class TaggedStub(string key, string? area, bool isAlwaysOn = false)
        : IBuiltinCommand
    {
        public string BuiltinKey => key;
        public bool IsAlwaysOn => isAlwaysOn;
        public string? FeatureArea => area;
        public int DefaultCooldownSeconds => 0;
        public int DefaultMinPermissionLevel => 0;
        public IReadOnlyList<CommandArgument> Arguments => [];

        public Task<Result<string>> ExecuteAsync(
            BuiltinCommandContext context,
            CancellationToken ct = default
        ) => Task.FromResult(Result.Success("here you go"));
    }
}
