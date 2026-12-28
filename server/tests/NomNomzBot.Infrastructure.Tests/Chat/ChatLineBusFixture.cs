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
/// One chat line through the real event bus: the real command handler (registered first, as the assembly scan
/// may do), the real history handler, the real held-line recorder and one stand-in for every other chat
/// handler. The line is "!telsell Dick" and runs a built-in that records each run and can be told to wait.
/// </summary>
internal sealed class ChatLineBusFixture
{
    public static readonly Guid Broadcaster = Guid.Parse("0198a000-0000-7000-8000-00000000d101");
    public const string LineText = "!telsell Dick";
    private const string LineMessageId = "msg-held";

    private readonly AuthDbContext _db = AuthTestBuilder.NewContext();

    public HeldState Hold { get; } = new();
    public List<BuiltinCommandContext> Executed { get; } = [];
    public CountingChatHandler OtherHandler { get; } = new();
    public IEventBus Bus { get; }
    public HeldChatLineReplayHandler Replay { get; }

    /// <summary>Runs once, inside the first command run.</summary>
    public Func<Task>? DuringFirstRun { get; set; }

    /// <summary>Completes when a command run starts.</summary>
    public TaskCompletionSource CommandStarted { get; } =
        new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>When set, a command run waits for it before it ends (a raid countdown).</summary>
    public TaskCompletionSource? CommandGate { get; set; }

    public ChatLineBusFixture()
    {
        ChannelContext channel = new()
        {
            BroadcasterId = Broadcaster,
            TwitchChannelId = "tw-777",
            ChannelName = "stoney_eagle",
        };
        IChannelRegistry registry = Substitute.For<IChannelRegistry>();
        registry.Get(Broadcaster).Returns(channel);

        IBuiltinCommand builtin = Substitute.For<IBuiltinCommand>();
        builtin.BuiltinKey.Returns("telsell");
        builtin.DefaultCooldownSeconds.Returns(0);
        builtin.DefaultMinPermissionLevel.Returns(0);
        builtin
            .ExecuteAsync(Arg.Any<BuiltinCommandContext>(), Arg.Any<CancellationToken>())
            .Returns(async call =>
            {
                Executed.Add(call.Arg<BuiltinCommandContext>());
                CommandStarted.TrySetResult();
                if (CommandGate is not null)
                    await CommandGate.Task;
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
            TimeProvider.System,
            new DetachedWork(NullLogger<DetachedWork>.Instance)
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
            Hold,
            heldLines: ledger
        ));
        services.AddSingleton(new ChatMessagePersistenceHandler(_db, Hold));
        AddEventHandlers<ChatMessageHandler>(services);
        AddEventHandlers<ChatMessagePersistenceHandler>(services);
        services.AddSingleton<IEventHandler<ChatMessageReceivedEvent>>(OtherHandler);
        services.AddSingleton<IEventHandler<ChatMessageReceivedEvent>>(
            new HeldChatLineDropRecorder(Hold, ledger)
        );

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

    public Task ApproveAsync() => Replay.HandleAsync(Approved(), CancellationToken.None);

    public Task<List<ChatMessage>> HistoryAsync() => _db.ChatMessages.ToListAsync();

    public ChatMessageReceivedEvent Line() =>
        new()
        {
            BroadcasterId = Broadcaster,
            MessageId = LineMessageId,
            TwitchBroadcasterId = "tw-777",
            UserId = "tw-viewer-1",
            UserDisplayName = "Viewer",
            UserLogin = "viewer",
            Message = LineText,
            Fragments = [],
            Badges = [],
            IsSubscriber = false,
            IsVip = false,
            IsModerator = false,
            IsBroadcaster = false,
        };

    private static HeldChatLineApprovedEvent Approved() =>
        new() { BroadcasterId = Broadcaster, MessageId = LineMessageId };

    /// <summary>The moderation hold of the line, switched by the test.</summary>
    public sealed class HeldState : IHeldTextService
    {
        public bool Held { get; set; }

        /// <summary>Runs once, right after the next hold check has read its answer.</summary>
        public Func<Task>? AfterNextCheck { get; set; }

        public Task<bool> IsTextHeldAsync(
            Guid broadcasterId,
            string twitchUserId,
            string text,
            CancellationToken ct = default,
            DateTimeOffset? occurredAt = null,
            string platform = "twitch"
        ) => Task.FromResult(Held);

        public async Task<bool> IsChatLineHeldAsync(
            Guid broadcasterId,
            string twitchUserId,
            string text,
            DateTimeOffset occurredAt,
            CancellationToken ct = default,
            string platform = "twitch"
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
    public sealed class CountingChatHandler : IEventHandler<ChatMessageReceivedEvent>
    {
        public int Calls { get; private set; }

        /// <summary>Runs once, when the next line reaches this handler.</summary>
        public Func<Task>? OnNextLine { get; set; }

        public Task HandleAsync(ChatMessageReceivedEvent @event, CancellationToken ct = default)
        {
            Calls++;
            Func<Task>? next = OnNextLine;
            OnNextLine = null;
            return next?.Invoke() ?? Task.CompletedTask;
        }
    }
}
