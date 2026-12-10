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

using System.Text.RegularExpressions;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Abstractions.Templating;
using NomNomzBot.Application.Chat.Services;
using NomNomzBot.Application.Commands.Builtin;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Domain.Chat.Events;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Chat.EventHandlers;
using NomNomzBot.Infrastructure.Platform.RateLimiting;
using NomNomzBot.Infrastructure.Platform.Security;
using NomNomzBot.Infrastructure.Tests.Commands.Builtins;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Chat;

/// <summary>
/// Proves the keyword chat-trigger hot path: an ordinary line matching a cached trigger sends the
/// RESOLVED template (or runs the bound pipeline with the speaker's variables); matching is
/// case-insensitive by default and honors exact/starts_with/regex; the per-trigger cooldown suppresses
/// spam; a role floor blocks low-role speakers; only the FIRST match fires; and command lines (<c>!</c>)
/// never reach the trigger surface.
/// </summary>
public sealed class ChatTriggerMatchingTests
{
    /// <summary>
    /// S021: a substitute <see cref="IInboundOriginChatSender"/> that mirrors the pre-S021
    /// <c>IChatProvider</c> mock default — an unconfigured send is a FAILURE (never a null-dereferencing
    /// <c>Result</c>, and never a silent success) — so <c>ChatMessageHandler.SendResponseAsync</c>'s
    /// reply-then-mention-fallback still exercises exactly as it did when the mock's default return was
    /// <c>false</c>. Tests that care about the actual send outcome configure their own <c>.Returns(...)</c>
    /// on top of this.
    /// </summary>
    private static IInboundOriginChatSender NoopChatSender()
    {
        IInboundOriginChatSender chat = Substitute.For<IInboundOriginChatSender>();
        chat.SendMessageAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Failure("not configured in this test"));
        chat.SendReplyAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Failure("not configured in this test"));
        return chat;
    }

    private static readonly Guid Broadcaster = Guid.Parse("019f6d00-5555-7000-8000-000000000001");

    private static ChannelContext NewContext() =>
        new()
        {
            BroadcasterId = Broadcaster,
            TwitchChannelId = "tw-1",
            ChannelName = "stoney_eagle",
        };

    private static CachedChatTrigger Trigger(
        string pattern,
        string matchType = "contains",
        string? response = "hi {user}",
        string? pipelineJson = null,
        int cooldownSeconds = 0,
        int minLevel = 0,
        bool caseSensitive = false
    ) =>
        new()
        {
            Id = Guid.CreateVersion7(),
            Pattern = pattern,
            MatchType = matchType,
            CaseSensitive = caseSensitive,
            Response = response,
            PipelineGraphJson = pipelineJson,
            CooldownSeconds = cooldownSeconds,
            MinPermissionLevel = minLevel,
            CompiledRegex = (matchType == "regex") switch
            {
                true => new Regex(
                    pattern,
                    caseSensitive ? RegexOptions.None : RegexOptions.IgnoreCase,
                    TimeSpan.FromMilliseconds(100)
                ),
                false => null,
            },
        };

    private static (
        ChatMessageHandler Sut,
        IInboundOriginChatSender Chat,
        IPipelineEngine Pipeline
    ) Build(ChannelContext ctx)
    {
        IChannelRegistry registry = Substitute.For<IChannelRegistry>();
        registry.Get(Broadcaster).Returns(ctx);

        ITemplateResolver templates = Substitute.For<ITemplateResolver>();
        templates
            .ResolveAsync(
                Arg.Any<string>(),
                Arg.Any<IDictionary<string, string>>(),
                Arg.Any<Guid?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(callInfo => Task.FromResult($"resolved:{callInfo.ArgAt<string>(0)}"));

        IInboundOriginChatSender chat = NoopChatSender();
        IPipelineEngine pipeline = Substitute.For<IPipelineEngine>();

        // An empty builtin catalog: NSubstitute would otherwise auto-return a substitute builtin,
        // sending a command line down a half-mocked execution path instead of the real "unknown" one.
        IBuiltinCommandCatalog builtins = Substitute.For<IBuiltinCommandCatalog>();
        builtins.Get(Arg.Any<string>()).Returns((IBuiltinCommand?)null);

        ChatMessageHandler sut = new(
            registry,
            Substitute.For<IServiceScopeFactory>(),
            new CooldownManager(TimeProvider.System), // real — cooldown behavior is part of what we prove
            TestReplyDispatcher.Over(chat),
            pipeline,
            builtins,
            templates,
            Substitute.For<IEventBus>(),
            new(),
            TimeProvider.System,
            new OutboundSanctionAccessor(),
            TestBuiltinComposer.Create(),
            NullLogger<ChatMessageHandler>.Instance
        );
        return (sut, chat, pipeline);
    }

    private static ChatMessageReceivedEvent Line(
        string message,
        bool isModerator = false,
        string userId = "tw-viewer-1"
    ) =>
        new()
        {
            BroadcasterId = Broadcaster,
            MessageId = "msg-1",
            TwitchBroadcasterId = "tw-1",
            UserId = userId,
            UserDisplayName = "Viewer",
            UserLogin = "viewer",
            Message = message,
            Fragments = [],
            Badges = [],
            IsSubscriber = false,
            IsVip = false,
            IsModerator = isModerator,
            IsBroadcaster = false,
        };

    [Fact]
    public async Task A_containing_line_sends_the_resolved_template_case_insensitively()
    {
        ChannelContext ctx = NewContext();
        CachedChatTrigger trigger = Trigger("good bot");
        ctx.ChatTriggers[trigger.Id] = trigger;
        (ChatMessageHandler sut, IInboundOriginChatSender chat, _) = Build(ctx);

        await sut.HandleAsync(Line("such a GOOD BOT today"), CancellationToken.None);

        await chat.Received(1)
            .SendMessageAsync(
                Broadcaster,
                Arg.Any<string>(),
                "resolved:hi {user}",
                Arg.Any<CancellationToken>()
            );
    }

    [Theory]
    [InlineData("exact", "good bot", "good bot", true)]
    [InlineData("exact", "good bot", "such a good bot", false)]
    [InlineData("starts_with", "hello", "hello everyone", true)]
    [InlineData("starts_with", "hello", "well hello", false)]
    [InlineData("regex", @"\bpog(gers)?\b", "that was POGGERS", true)]
    [InlineData("regex", @"\bpog(gers)?\b", "pogNOTaword", false)]
    public async Task Match_types_behave_as_documented(
        string matchType,
        string pattern,
        string message,
        bool shouldFire
    )
    {
        ChannelContext ctx = NewContext();
        CachedChatTrigger trigger = Trigger(pattern, matchType);
        ctx.ChatTriggers[trigger.Id] = trigger;
        (ChatMessageHandler sut, IInboundOriginChatSender chat, _) = Build(ctx);

        await sut.HandleAsync(Line(message), CancellationToken.None);

        await chat.Received(shouldFire ? 1 : 0)
            .SendMessageAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task The_cooldown_suppresses_a_second_fire()
    {
        ChannelContext ctx = NewContext();
        CachedChatTrigger trigger = Trigger("hype", cooldownSeconds: 300);
        ctx.ChatTriggers[trigger.Id] = trigger;
        (ChatMessageHandler sut, IInboundOriginChatSender chat, _) = Build(ctx);

        await sut.HandleAsync(Line("hype!"), CancellationToken.None);
        await sut.HandleAsync(Line("hype again!"), CancellationToken.None);

        await chat.Received(1)
            .SendMessageAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task A_role_floor_blocks_low_role_speakers_but_not_clearing_ones()
    {
        ChannelContext ctx = NewContext();
        CachedChatTrigger trigger = Trigger("secret", minLevel: 10); // moderator floor
        ctx.ChatTriggers[trigger.Id] = trigger;
        (ChatMessageHandler sut, IInboundOriginChatSender chat, _) = Build(ctx);

        await sut.HandleAsync(Line("the secret word"), CancellationToken.None);
        await chat.DidNotReceiveWithAnyArgs().SendMessageAsync(default, default!, default!);

        await sut.HandleAsync(Line("the secret word", isModerator: true), CancellationToken.None);
        await chat.Received(1)
            .SendMessageAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            );
    }

    /// <summary>
    /// A handler whose scope factory really resolves the elevation seam: the badge-less viewer maps to a
    /// User whose effective level is <paramref name="effectiveLevel"/> (30 = Editor on the unified ladder).
    /// </summary>
    private static (
        ChatMessageHandler Sut,
        IInboundOriginChatSender Chat,
        IPipelineEngine Pipeline,
        Application.Contracts.Authorization.IRoleResolver Resolver
    ) BuildWithResolver(ChannelContext ctx, int effectiveLevel)
    {
        Guid viewerUser = Guid.CreateVersion7();
        NomNomzBot.Application.Identity.Services.IUserService users =
            Substitute.For<NomNomzBot.Application.Identity.Services.IUserService>();
        users
            .GetOrCreateAsync(
                "tw-viewer-1",
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(
                Result.Success(
                    new NomNomzBot.Application.Identity.Dtos.UserDto(
                        viewerUser.ToString(),
                        "viewer",
                        "Viewer",
                        null,
                        null,
                        DateTime.UnixEpoch,
                        DateTime.UnixEpoch
                    )
                )
            );
        Application.Contracts.Authorization.IRoleResolver resolver =
            Substitute.For<Application.Contracts.Authorization.IRoleResolver>();
        resolver
            .ResolveEffectiveLevelAsync(viewerUser, Broadcaster, Arg.Any<CancellationToken>())
            .Returns(Result.Success(effectiveLevel));

        ServiceProvider provider = new ServiceCollection()
            .AddSingleton(users)
            .AddSingleton(resolver)
            .BuildServiceProvider();

        IChannelRegistry registry = Substitute.For<IChannelRegistry>();
        registry.Get(Broadcaster).Returns(ctx);
        ITemplateResolver templates = Substitute.For<ITemplateResolver>();
        templates
            .ResolveAsync(
                Arg.Any<string>(),
                Arg.Any<IDictionary<string, string>>(),
                Arg.Any<Guid?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(callInfo => Task.FromResult($"resolved:{callInfo.ArgAt<string>(0)}"));
        IInboundOriginChatSender chat = NoopChatSender();
        IPipelineEngine pipeline = Substitute.For<IPipelineEngine>();
        IBuiltinCommandCatalog builtins = Substitute.For<IBuiltinCommandCatalog>();
        builtins.Get(Arg.Any<string>()).Returns((IBuiltinCommand?)null);

        ChatMessageHandler sut = new(
            registry,
            provider.GetRequiredService<IServiceScopeFactory>(),
            new CooldownManager(TimeProvider.System),
            TestReplyDispatcher.Over(chat),
            pipeline,
            builtins,
            templates,
            Substitute.For<IEventBus>(),
            new(),
            TimeProvider.System,
            new OutboundSanctionAccessor(),
            TestBuiltinComposer.Create(),
            NullLogger<ChatMessageHandler>.Instance
        );
        return (sut, chat, pipeline, resolver);
    }

    [Fact]
    public async Task A_badge_less_editor_clears_a_moderator_floor_trigger()
    {
        // The command gate counts the EFFECTIVE role (a badge-less Editor membership); a chat trigger
        // used to read the badge only, so the same viewer passed a command and failed the trigger.
        ChannelContext ctx = NewContext();
        CachedChatTrigger trigger = Trigger("secret", minLevel: 10); // moderator floor
        ctx.ChatTriggers[trigger.Id] = trigger;
        (ChatMessageHandler sut, IInboundOriginChatSender chat, _, _) = BuildWithResolver(
            ctx,
            effectiveLevel: 30
        );

        await sut.HandleAsync(Line("the secret word"), CancellationToken.None);

        await chat.Received(1)
            .SendMessageAsync(
                Broadcaster,
                Arg.Any<string>(),
                "resolved:hi {user}",
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task A_viewer_whose_effective_role_is_below_the_floor_stays_blocked()
    {
        ChannelContext ctx = NewContext();
        CachedChatTrigger trigger = Trigger("secret", minLevel: 10);
        ctx.ChatTriggers[trigger.Id] = trigger;
        (ChatMessageHandler sut, IInboundOriginChatSender chat, _, _) = BuildWithResolver(
            ctx,
            effectiveLevel: 0
        );

        await sut.HandleAsync(Line("the secret word"), CancellationToken.None);

        await chat.DidNotReceiveWithAnyArgs().SendMessageAsync(default, default!, default!);
    }

    [Fact]
    public async Task A_trigger_pipeline_gets_the_effective_role_and_resolves_it_once_per_message()
    {
        ChannelContext ctx = NewContext();
        CachedChatTrigger trigger = Trigger(
            "secret",
            response: null,
            pipelineJson: """{"steps":[]}""",
            minLevel: 10
        );
        ctx.ChatTriggers[trigger.Id] = trigger;
        (
            ChatMessageHandler sut,
            _,
            IPipelineEngine pipeline,
            Application.Contracts.Authorization.IRoleResolver resolver
        ) = BuildWithResolver(ctx, effectiveLevel: 30);
        PipelineRequest? captured = null;
        pipeline
            .ExecuteAsync(Arg.Do<PipelineRequest>(r => captured = r), Arg.Any<CancellationToken>())
            .Returns(
                new PipelineExecutionResult
                {
                    ExecutionId = "exec-1",
                    Outcome = PipelineOutcome.Completed,
                    Duration = TimeSpan.Zero,
                }
            );

        await sut.HandleAsync(Line("the secret word"), CancellationToken.None);

        captured.Should().NotBeNull("the effective Editor clears the moderator floor");
        captured!
            .InitialVariables["user.role"]
            .Should()
            .Be(
                "editor",
                "the trigger pipeline carries the RESOLVED effective role, like a command"
            );
        await resolver
            .Received(1)
            .ResolveEffectiveLevelAsync(Arg.Any<Guid>(), Broadcaster, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task A_bound_pipeline_runs_with_the_speakers_variables_instead_of_a_chat_line()
    {
        ChannelContext ctx = NewContext();
        CachedChatTrigger trigger = Trigger(
            "welcome chain",
            response: null,
            pipelineJson: """{"steps":[]}"""
        );
        ctx.ChatTriggers[trigger.Id] = trigger;
        (ChatMessageHandler sut, IInboundOriginChatSender chat, IPipelineEngine pipeline) = Build(
            ctx
        );

        await sut.HandleAsync(Line("welcome chain go"), CancellationToken.None);

        await pipeline
            .Received(1)
            .ExecuteAsync(
                Arg.Is<PipelineRequest>(r =>
                    r.BroadcasterId == Broadcaster
                    && r.PipelineJson == """{"steps":[]}"""
                    && r.TriggeredByUserId == "tw-viewer-1"
                    && r.InitialVariables["user"] == "Viewer"
                ),
                Arg.Any<CancellationToken>()
            );
        await chat.DidNotReceiveWithAnyArgs().SendMessageAsync(default, default!, default!);
    }

    [Fact]
    public async Task Only_the_first_matching_trigger_fires()
    {
        ChannelContext ctx = NewContext();
        CachedChatTrigger first = Trigger("hello");
        CachedChatTrigger second = Trigger("hello there");
        ctx.ChatTriggers[first.Id] = first;
        ctx.ChatTriggers[second.Id] = second;
        (ChatMessageHandler sut, IInboundOriginChatSender chat, _) = Build(ctx);

        await sut.HandleAsync(Line("hello there friends"), CancellationToken.None);

        await chat.Received(1)
            .SendMessageAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task While_a_poll_is_open_a_bare_option_number_is_a_vote_not_a_trigger()
    {
        ChannelContext ctx = NewContext();
        ctx.ActiveChatPoll = new() { Id = Guid.CreateVersion7(), OptionCount = 3 };
        CachedChatTrigger trigger = Trigger("2"); // would match the same line
        ctx.ChatTriggers[trigger.Id] = trigger;

        NomNomzBot.Application.Community.Services.IChatPollService polls =
            Substitute.For<NomNomzBot.Application.Community.Services.IChatPollService>();
        ServiceProvider provider = new ServiceCollection()
            .AddSingleton(polls)
            .BuildServiceProvider();
        IChannelRegistry registry = Substitute.For<IChannelRegistry>();
        registry.Get(Broadcaster).Returns(ctx);
        IInboundOriginChatSender chat = NoopChatSender();
        ChatMessageHandler sut = new(
            registry,
            provider.GetRequiredService<IServiceScopeFactory>(),
            new CooldownManager(TimeProvider.System),
            TestReplyDispatcher.Over(chat),
            Substitute.For<IPipelineEngine>(),
            Substitute.For<IBuiltinCommandCatalog>(),
            Substitute.For<ITemplateResolver>(),
            Substitute.For<IEventBus>(),
            new(),
            TimeProvider.System,
            new OutboundSanctionAccessor(),
            TestBuiltinComposer.Create(),
            NullLogger<ChatMessageHandler>.Instance
        );

        await sut.HandleAsync(Line("2"), CancellationToken.None);

        await polls
            .Received(1)
            .RecordVoteAsync(
                Broadcaster,
                ctx.ActiveChatPoll.Id,
                Arg.Any<string>(),
                "tw-viewer-1",
                2,
                Arg.Any<CancellationToken>()
            );
        await chat.DidNotReceiveWithAnyArgs().SendMessageAsync(default, default!, default!);

        // An out-of-range number is NOT a vote — it falls through to the trigger surface as usual.
        await sut.HandleAsync(Line("9"), CancellationToken.None);
        await polls
            .Received(1)
            .RecordVoteAsync(
                Arg.Any<Guid>(),
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<int>(),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task A_muted_user_is_feature_silent_but_still_counts_as_visible_chat()
    {
        // J.12 mute semantics: the room still sees them (message count + {chatters}), the bot doesn't.
        ChannelContext ctx = NewContext();
        ctx.IsLive = true;
        ctx.ModerationStandings["twitch:tw-viewer-1"] = Domain
            .Moderation
            .Entities
            .ModerationStanding
            .Muted;
        CachedChatTrigger trigger = Trigger("hello");
        ctx.ChatTriggers[trigger.Id] = trigger;
        (ChatMessageHandler sut, IInboundOriginChatSender chat, IPipelineEngine pipeline) = Build(
            ctx
        );

        await sut.HandleAsync(Line("hello everyone"), CancellationToken.None);
        await sut.HandleAsync(Line("!uptime"), CancellationToken.None);

        await chat.DidNotReceiveWithAnyArgs().SendMessageAsync(default, default!, default!);
        await chat.DidNotReceiveWithAnyArgs().SendReplyAsync(default, default!, default!, default!);
        await pipeline
            .DidNotReceiveWithAnyArgs()
            .ExecuteAsync(default!, Arg.Any<CancellationToken>());
        ctx.MessageCount.Should().Be(2, "muted chat is still visible room activity");
        ctx.SessionChatters.Keys.Should().Contain("tw-viewer-1", "{chatters} shows the real room");
    }

    [Fact]
    public async Task A_command_line_never_reaches_the_trigger_surface()
    {
        ChannelContext ctx = NewContext();
        CachedChatTrigger trigger = Trigger("!uptime");
        ctx.ChatTriggers[trigger.Id] = trigger;
        (ChatMessageHandler sut, IInboundOriginChatSender chat, _) = Build(ctx);

        await sut.HandleAsync(Line("!uptime"), CancellationToken.None);

        await chat.DidNotReceiveWithAnyArgs().SendMessageAsync(default, default!, default!);
    }
}
