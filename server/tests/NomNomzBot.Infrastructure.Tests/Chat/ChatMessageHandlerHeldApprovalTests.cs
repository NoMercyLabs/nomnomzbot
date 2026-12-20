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
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Abstractions.RateLimiting;
using NomNomzBot.Application.Abstractions.Templating;
using NomNomzBot.Application.Chat.Services;
using NomNomzBot.Application.Commands.Builtin;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Domain.Chat.Events;
using NomNomzBot.Domain.Moderation.Events;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Chat.EventHandlers;
using NomNomzBot.Infrastructure.Moderation;
using NomNomzBot.Infrastructure.Moderation.EventHandlers;
using NomNomzBot.Infrastructure.Platform.Security;
using NomNomzBot.Infrastructure.Tests.Commands.Builtins;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Chat;

/// <summary>
/// A chat line AutoMod held ("!telsell Dick") reaches no command while it is held. When a moderator then
/// approves it, the line is handled once, as if it arrived now: the command runs with the raw text. A
/// denied line never runs, and the second delivery of the approved message does nothing more.
/// </summary>
public sealed class ChatMessageHandlerHeldApprovalTests
{
    private static readonly Guid Broadcaster = Guid.Parse("0198a000-0000-7000-8000-00000000d101");
    private const string HeldText = "!telsell Dick";

    [Fact]
    public async Task Pending_held_line_runs_no_command()
    {
        Fixture f = new();
        f.HeldState.Held = true;

        await f.Sut.HandleAsync(f.Line(), CancellationToken.None);

        f.Executed.Should().BeEmpty();
    }

    [Fact]
    public async Task Approved_held_line_runs_the_command_once_with_the_raw_text()
    {
        Fixture f = new();
        f.HeldState.Held = true;
        await f.Sut.HandleAsync(f.Line(), CancellationToken.None);

        f.HeldState.Held = false;
        await f.Replay.HandleAsync(f.Approved(), CancellationToken.None);

        f.Executed.Should().ContainSingle().Which.Args.Should().Be("Dick");
        f.Executed[0].MessageId.Should().Be("msg-held");
    }

    [Fact]
    public async Task Denied_held_line_never_runs()
    {
        Fixture f = new();
        f.HeldState.Held = true;
        await f.Sut.HandleAsync(f.Line(), CancellationToken.None);

        // A denial publishes no approval event; the row stays held.
        await f.Sut.HandleAsync(f.Line(), CancellationToken.None);

        f.Executed.Should().BeEmpty();
    }

    [Fact]
    public async Task Second_delivery_of_the_approved_message_runs_nothing_more()
    {
        Fixture f = new();
        f.HeldState.Held = true;
        await f.Sut.HandleAsync(f.Line(), CancellationToken.None);
        f.HeldState.Held = false;
        await f.Replay.HandleAsync(f.Approved(), CancellationToken.None);

        await f.Sut.HandleAsync(f.Line(), CancellationToken.None);

        f.Executed.Should().ContainSingle();
    }

    [Fact]
    public async Task Approval_of_a_line_the_bot_never_dropped_replays_nothing()
    {
        Fixture f = new();

        await f.Replay.HandleAsync(f.Approved(), CancellationToken.None);

        f.Executed.Should().BeEmpty();
        await f
            .ReplayBus.DidNotReceiveWithAnyArgs()
            .PublishAsync(Arg.Any<ChatMessageReceivedEvent>(), Arg.Any<CancellationToken>());
    }

    private sealed class HeldState : IHeldTextService
    {
        public bool Held { get; set; }

        public Task<bool> IsTextHeldAsync(
            Guid broadcasterId,
            string twitchUserId,
            string text,
            CancellationToken ct = default,
            DateTimeOffset? occurredAt = null
        ) => Task.FromResult(Held);

        public Task<bool> IsChatLineHeldAsync(
            Guid broadcasterId,
            string twitchUserId,
            string text,
            DateTimeOffset occurredAt,
            CancellationToken ct = default
        ) => Task.FromResult(Held);
    }

    private sealed class Fixture
    {
        public HeldState HeldState { get; } = new();
        public List<BuiltinCommandContext> Executed { get; } = [];
        public ChatMessageHandler Sut { get; }
        public HeldChatLineReplayHandler Replay { get; }
        public IEventBus ReplayBus { get; } = Substitute.For<IEventBus>();

        public Fixture()
        {
            ChannelContext ctx = new()
            {
                BroadcasterId = Broadcaster,
                TwitchChannelId = "tw-777",
                ChannelName = "stoney_eagle",
            };
            IChannelRegistry registry = Substitute.For<IChannelRegistry>();
            registry.Get(Broadcaster).Returns(ctx);

            IBuiltinCommand builtin = Substitute.For<IBuiltinCommand>();
            builtin.BuiltinKey.Returns("telsell");
            builtin.DefaultCooldownSeconds.Returns(0);
            builtin.DefaultMinPermissionLevel.Returns(0);
            builtin
                .ExecuteAsync(Arg.Any<BuiltinCommandContext>(), Arg.Any<CancellationToken>())
                .Returns(call =>
                {
                    Executed.Add(call.Arg<BuiltinCommandContext>());
                    return Task.FromResult(Result.Success("sold"));
                });
            IBuiltinCommandCatalog builtins = Substitute.For<IBuiltinCommandCatalog>();
            builtins.Get("telsell").Returns(builtin);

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

            HeldChatLineLedger ledger = new(TimeProvider.System);
            Sut = new(
                registry,
                Substitute.For<IServiceScopeFactory>(),
                Substitute.For<ICooldownManager>(),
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
                HeldState,
                heldLines: ledger
            );
            Replay = new(ledger, ReplayBus);
            ReplayBus
                .PublishAsync(Arg.Any<ChatMessageReceivedEvent>(), Arg.Any<CancellationToken>())
                .Returns(call =>
                    Sut.HandleAsync(call.Arg<ChatMessageReceivedEvent>(), CancellationToken.None)
                );
        }

        public ChatMessageReceivedEvent Line() =>
            new()
            {
                BroadcasterId = Broadcaster,
                MessageId = "msg-held",
                TwitchBroadcasterId = "tw-777",
                UserId = "tw-viewer-1",
                UserDisplayName = "Viewer",
                UserLogin = "viewer",
                Message = HeldText,
                Fragments = [],
                Badges = [],
                IsSubscriber = false,
                IsVip = false,
                IsModerator = false,
                IsBroadcaster = false,
            };

        public HeldChatLineApprovedEvent Approved() =>
            new() { BroadcasterId = Broadcaster, MessageId = "msg-held" };
    }
}
