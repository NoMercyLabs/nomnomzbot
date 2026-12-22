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
using Microsoft.Extensions.Logging.Abstractions;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Abstractions.RateLimiting;
using NomNomzBot.Application.Abstractions.Templating;
using NomNomzBot.Application.Chat.Services;
using NomNomzBot.Application.Commands.Builtin;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Domain.Chat.Entities;
using NomNomzBot.Domain.Chat.Events;
using NomNomzBot.Domain.Moderation.Events;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Chat.EventHandlers;
using NomNomzBot.Infrastructure.Moderation;
using NomNomzBot.Infrastructure.Moderation.EventHandlers;
using NomNomzBot.Infrastructure.Platform.Eventing;
using NomNomzBot.Infrastructure.Platform.Security;
using NomNomzBot.Infrastructure.Tests.Commands.Builtins;
using NomNomzBot.Infrastructure.Tests.Identity;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Chat;

/// <summary>
/// A chat line AutoMod held ("!telsell Dick") reaches no command while it is held. When a moderator then
/// approves it, the line is handled once, as if it arrived now: the command runs with the raw text and the
/// line lands in the history. A denied line never runs. The approval reaches only the command path and the
/// history: the other chat handlers (moderation, spam, activity) saw the line once and do not see it again.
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

        await f.DeliverAsync();

        f.Executed.Should().BeEmpty();
        (await f.HistoryAsync()).Should().BeEmpty();
    }

    [Fact]
    public async Task Approved_held_line_runs_the_command_once_with_the_raw_text()
    {
        Fixture f = new();
        f.HeldState.Held = true;
        await f.DeliverAsync();

        f.HeldState.Held = false;
        await f.Replay.HandleAsync(f.Approved(), CancellationToken.None);

        f.Executed.Should().ContainSingle().Which.Args.Should().Be("Dick");
        f.Executed[0].MessageId.Should().Be("msg-held");
        (await f.HistoryAsync()).Should().ContainSingle().Which.Message.Should().Be(HeldText);
    }

    [Fact]
    public async Task Approval_does_not_hand_the_line_to_the_other_chat_handlers_again()
    {
        Fixture f = new();
        f.HeldState.Held = true;
        await f.DeliverAsync();

        f.HeldState.Held = false;
        await f.Replay.HandleAsync(f.Approved(), CancellationToken.None);

        f.Executed.Should().ContainSingle();
        f.OtherHandler.Calls.Should().Be(1);
    }

    [Fact]
    public async Task Approval_between_the_hold_check_and_the_drop_still_runs_the_line_once()
    {
        Fixture f = new();
        f.HeldState.Held = true;
        // The approval lands after the chat path read "held" and before it remembers the line.
        f.HeldState.AfterNextCheck = () =>
        {
            f.HeldState.Held = false;
            return f.Replay.HandleAsync(f.Approved(), CancellationToken.None);
        };

        await f.DeliverAsync();

        f.Executed.Should().ContainSingle().Which.Args.Should().Be("Dick");
        (await f.HistoryAsync()).Should().ContainSingle();
    }

    [Fact]
    public async Task Redelivery_during_the_first_deliverys_hold_check_never_runs_the_line_twice()
    {
        Fixture f = new();
        f.HeldState.Held = true;
        // Delivery 1 has read "held". Then the approval lands (nothing remembered yet, so it replays nothing),
        // and a redelivery of the same message reads "not held" and runs the line.
        f.HeldState.AfterNextCheck = async () =>
        {
            f.HeldState.Held = false;
            await f.Replay.HandleAsync(f.Approved(), CancellationToken.None);
            await f.DeliverAsync();
        };

        await f.DeliverAsync();

        f.Executed.Should().ContainSingle();
    }

    [Fact]
    public async Task Redelivery_while_the_approved_line_runs_runs_nothing_more()
    {
        Fixture f = new();
        f.HeldState.Held = true;
        await f.DeliverAsync();
        f.HeldState.Held = false;
        f.DuringFirstRun = f.DeliverAsync;

        await f.Replay.HandleAsync(f.Approved(), CancellationToken.None);

        f.Executed.Should().ContainSingle();
    }

    [Fact]
    public async Task Approved_delivery_before_the_replay_runs_the_line_once()
    {
        Fixture f = new();
        f.HeldState.Held = true;
        await f.DeliverAsync();
        f.HeldState.Held = false;

        await f.DeliverAsync();
        await f.Replay.HandleAsync(f.Approved(), CancellationToken.None);

        f.Executed.Should().ContainSingle();
    }

    [Fact]
    public async Task Denied_held_line_never_runs()
    {
        Fixture f = new();
        f.HeldState.Held = true;
        await f.DeliverAsync();

        // A denial publishes no approval event; the row stays held.
        await f.DeliverAsync();

        f.Executed.Should().BeEmpty();
        (await f.HistoryAsync()).Should().BeEmpty();
    }

    [Fact]
    public async Task Second_delivery_of_the_approved_message_runs_nothing_more()
    {
        Fixture f = new();
        f.HeldState.Held = true;
        await f.DeliverAsync();
        f.HeldState.Held = false;
        await f.Replay.HandleAsync(f.Approved(), CancellationToken.None);

        await f.DeliverAsync();

        f.Executed.Should().ContainSingle();
    }

    [Fact]
    public async Task Approval_of_a_line_the_bot_never_dropped_replays_nothing()
    {
        Fixture f = new();

        await f.Replay.HandleAsync(f.Approved(), CancellationToken.None);

        f.Executed.Should().BeEmpty();
        f.OtherHandler.Calls.Should().Be(0);
        (await f.HistoryAsync()).Should().BeEmpty();
    }

    private sealed class HeldState : IHeldTextService
    {
        public bool Held { get; set; }

        /// <summary>Runs once, right after the next hold check has read its answer.</summary>
        public Func<Task>? AfterNextCheck { get; set; }

        public Task<bool> IsTextHeldAsync(
            Guid broadcasterId,
            string twitchUserId,
            string text,
            CancellationToken ct = default,
            DateTimeOffset? occurredAt = null
        ) => Task.FromResult(Held);

        public async Task<bool> IsChatLineHeldAsync(
            Guid broadcasterId,
            string twitchUserId,
            string text,
            DateTimeOffset occurredAt,
            CancellationToken ct = default
        )
        {
            bool held = Held;
            Func<Task>? after = AfterNextCheck;
            AfterNextCheck = null;
            if (after is not null)
                await after();
            return held;
        }
    }

    /// <summary>Stands in for every other chat handler (moderation, spam, activity): it counts what it sees.</summary>
    private sealed class CountingChatHandler : IEventHandler<ChatMessageReceivedEvent>
    {
        public int Calls { get; private set; }

        public Task HandleAsync(ChatMessageReceivedEvent @event, CancellationToken ct = default)
        {
            Calls++;
            return Task.CompletedTask;
        }
    }

    private sealed class Fixture
    {
        private readonly AuthDbContext _db = AuthTestBuilder.NewContext();

        public HeldState HeldState { get; } = new();
        public List<BuiltinCommandContext> Executed { get; } = [];
        public CountingChatHandler OtherHandler { get; } = new();
        public IEventBus Bus { get; }
        public HeldChatLineReplayHandler Replay { get; }

        /// <summary>Runs once, inside the first command run.</summary>
        public Func<Task>? DuringFirstRun { get; set; }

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
                .Returns(async call =>
                {
                    Executed.Add(call.Arg<BuiltinCommandContext>());
                    Func<Task>? during = DuringFirstRun;
                    DuringFirstRun = null;
                    if (during is not null)
                        await during();
                    return Result.Success("sold");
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

            IChannelOnboardingGate gate = Substitute.For<IChannelOnboardingGate>();
            gate.IsClosedAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(false);
            HeldChatLineLedger ledger = new(TimeProvider.System);

            ServiceCollection services = new();
            services.AddSingleton<IEventBus>(provider => new EventBus(
                provider,
                NullLogger<EventBus>.Instance,
                new EventLogger(NullLogger<EventLogger>.Instance),
                gate,
                TimeProvider.System
            ));
            services.AddSingleton(provider => new ChatMessageHandler(
                registry,
                Substitute.For<IServiceScopeFactory>(),
                Substitute.For<ICooldownManager>(),
                TestReplyDispatcher.Over(chat),
                Substitute.For<IPipelineEngine>(),
                builtins,
                Substitute.For<ITemplateResolver>(),
                provider.GetRequiredService<IEventBus>(),
                new(),
                TimeProvider.System,
                new OutboundSanctionAccessor(),
                TestBuiltinComposer.Create(),
                NullLogger<ChatMessageHandler>.Instance,
                HeldState,
                heldLines: ledger
            ));
            services.AddSingleton(
                new ChatMessagePersistenceHandler(_db, HeldState, heldLines: ledger)
            );
            AddEventHandlers<ChatMessageHandler>(services);
            AddEventHandlers<ChatMessagePersistenceHandler>(services);
            services.AddSingleton<IEventHandler<ChatMessageReceivedEvent>>(OtherHandler);

            Bus = services.BuildServiceProvider().GetRequiredService<IEventBus>();
            Replay = new(ledger, Bus);
        }

        /// <summary>Registers the one handler instance for every event it handles, as the assembly scan does.</summary>
        private static void AddEventHandlers<THandler>(ServiceCollection services)
            where THandler : class
        {
            foreach (Type contract in typeof(THandler).GetInterfaces())
                if (
                    contract.IsGenericType
                    && contract.GetGenericTypeDefinition() == typeof(IEventHandler<>)
                )
                    services.AddSingleton(
                        contract,
                        provider => provider.GetRequiredService<THandler>()
                    );
        }

        public Task DeliverAsync() => Bus.PublishAsync(Line(), CancellationToken.None);

        public Task<List<ChatMessage>> HistoryAsync() => _db.ChatMessages.ToListAsync();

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
