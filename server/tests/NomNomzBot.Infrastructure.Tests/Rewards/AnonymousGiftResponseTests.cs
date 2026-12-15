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
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Commands.Services;
using NomNomzBot.Application.Contracts.Tts;
using NomNomzBot.Domain.Chat.Interfaces;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Domain.Rewards.Events;
using NomNomzBot.Infrastructure.Platform.Eventing;
using NomNomzBot.Infrastructure.Platform.Security;
using NomNomzBot.Infrastructure.Platform.Templating;
using NomNomzBot.Infrastructure.Rewards.EventHandlers;
using NomNomzBot.Infrastructure.Tests.Chat;
using NomNomzBot.Infrastructure.Tests.Supporters;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Rewards;

/// <summary>
/// An anonymous gifted sub runs the channel's "Gift subs response" pipeline with {anonymous} = true (its anonymous
/// branch speaks the legacy line); only a channel with no pipeline on the gift key falls back to the
/// <c>.anonymous</c> response text. Real handler, real executor, real template resolver; chat and the pipeline
/// engine are the stand-ins.
/// </summary>
public sealed class AnonymousGiftResponseTests
{
    private const string GiftKey = "channel.subscription.gift";
    private const string LegacyAnonymous = "A generous user just gifted {count} subs!";
    private static readonly Guid Channel = Guid.Parse("0192a000-0000-7000-8000-00000000d511");

    private sealed record Rig(
        SupporterTestDbContext Db,
        GiftSubscriptionEventHandler Handler,
        IChatProvider Chat,
        IPipelineEngine Engine
    );

    private static Rig Build()
    {
        SupporterTestDbContext db = SupporterTestDbContext.New();
        IChatProvider chat = Substitute.For<IChatProvider>();
        chat.SendMessageAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(true));
        IPipelineEngine engine = Substitute.For<IPipelineEngine>();
        engine
            .ExecuteAsync(Arg.Any<PipelineRequest>(), Arg.Any<CancellationToken>())
            .Returns(
                Task.FromResult(
                    new PipelineExecutionResult
                    {
                        ExecutionId = "x",
                        Outcome = PipelineOutcome.Completed,
                        Duration = TimeSpan.Zero,
                    }
                )
            );

        ServiceCollection services = new();
        services.AddSingleton<IApplicationDbContext>(db);
        TemplateResolver templates = new(
            services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(),
            Substitute.For<IChannelRegistry>(),
            NullLogger<TemplateResolver>.Instance,
            TimeProvider.System
        );
        EventResponseExecutor executor = new(
            db,
            engine,
            templates,
            TestReplyDispatcher.OverProvider(chat),
            new OutboundSanctionAccessor(),
            Substitute.For<IEventResponseOverlayNotifier>(),
            Substitute.For<ITtsDispatchService>(),
            Substitute.For<ICommandInvoker>(),
            NullLogger<EventResponseExecutor>.Instance
        );
        services.AddSingleton<IEventResponseExecutor>(executor);
        ServiceProvider provider = services.BuildServiceProvider();

        GiftSubscriptionEventHandler handler = new(
            provider.GetRequiredService<IServiceScopeFactory>(),
            Substitute.For<IPipelineEngine>(),
            NullLogger<GiftSubscriptionEventHandler>.Instance
        );
        return new(db, handler, chat, engine);
    }

    private static GiftSubscriptionEvent AnonymousGift() =>
        new()
        {
            BroadcasterId = Channel,
            GifterUserId = string.Empty,
            GifterDisplayName = string.Empty,
            IsAnonymous = true,
            Tier = "1000",
            GiftCount = 5,
            Recipients = [],
        };

    private static async Task SeedAsync(
        Rig rig,
        string eventType,
        string responseType,
        string? message,
        Guid? pipelineId
    )
    {
        rig.Db.EventResponses.Add(
            new()
            {
                Id = Guid.CreateVersion7(),
                BroadcasterId = Channel,
                EventType = eventType,
                ResponseType = responseType,
                Message = message,
                PipelineId = pipelineId,
                IsEnabled = true,
                FollowsPlatformDefault = false,
            }
        );
        await rig.Db.SaveChangesAsync();
    }

    [Fact]
    public async Task An_anonymous_gift_runs_the_pipeline_bound_to_the_gift_key_with_anonymous_true()
    {
        Rig rig = Build();
        Guid pipelineId = Guid.CreateVersion7();
        rig.Db.Pipelines.Add(
            new()
            {
                Id = pipelineId,
                BroadcasterId = Channel,
                Name = "Gift subs response",
                GraphJsonCache = """{"steps":[]}""",
            }
        );
        await SeedAsync(rig, GiftKey, "pipeline", null, pipelineId);
        await SeedAsync(rig, GiftKey + ".anonymous", "chat_message", LegacyAnonymous, null);

        await rig.Handler.HandleAsync(AnonymousGift());

        PipelineRequest request = rig
            .Engine.ReceivedCalls()
            .Select(c => c.GetArguments()[0])
            .OfType<PipelineRequest>()
            .Single();
        request.PipelineId.Should().Be(pipelineId);
        request.InitialVariables["anonymous"].Should().Be("true");
        request.InitialVariables["count"].Should().Be("5");
        request.InitialVariables["event.name"].Should().Be(GiftKey);
        await rig.Chat.DidNotReceiveWithAnyArgs().SendMessageAsync(default, default!, default);
    }

    [Fact]
    public async Task An_anonymous_gift_with_no_pipeline_falls_back_to_the_anonymous_response_text()
    {
        Rig rig = Build();
        await SeedAsync(rig, GiftKey, "chat_message", "{user} gifted {count} subs!", null);
        await SeedAsync(rig, GiftKey + ".anonymous", "chat_message", LegacyAnonymous, null);

        await rig.Handler.HandleAsync(AnonymousGift());

        await rig
            .Chat.Received(1)
            .SendMessageAsync(
                Channel,
                "A generous user just gifted 5 subs!",
                Arg.Any<CancellationToken>()
            );
        await rig.Engine.DidNotReceiveWithAnyArgs().ExecuteAsync(default!);
    }
}
