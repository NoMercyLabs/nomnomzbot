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
using Microsoft.Extensions.Time.Testing;
using NomNomzBot.Application.Abstractions.Auth;
using NomNomzBot.Application.Abstractions.Caching;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Abstractions.Templating;
using NomNomzBot.Application.Chat.Services;
using NomNomzBot.Application.Commands.Builtin;
using NomNomzBot.Application.Commands.Dtos;
using NomNomzBot.Application.Commands.Services;
using NomNomzBot.Application.Common.Interfaces;
using NomNomzBot.Application.Common.Interfaces.Crypto;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.CustomCode;
using NomNomzBot.Application.Contracts.EventStore;
using NomNomzBot.Application.Contracts.Security;
using NomNomzBot.Application.Contracts.Tts;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Contracts.Webhooks;
using NomNomzBot.Application.CustomEvents.Services;
using NomNomzBot.Application.Dashboard.Dtos;
using NomNomzBot.Application.DTOs.Economy;
using NomNomzBot.Application.Economy.Services;
using NomNomzBot.Application.Giveaways.Dtos;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Application.Services;
using NomNomzBot.Application.Widgets.Services;
using NomNomzBot.Domain.Chat.Interfaces;
using NomNomzBot.Domain.Commands.Enums;
using NomNomzBot.Domain.Commands.ValueObjects;
using NomNomzBot.Domain.CustomEvents.Entities;
using NomNomzBot.Domain.CustomEvents.Events;
using NomNomzBot.Domain.Economy.Entities;
using NomNomzBot.Domain.Giveaways.Entities;
using NomNomzBot.Domain.Platform;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Domain.Stream.Events;
using NomNomzBot.Infrastructure.Commands;
using NomNomzBot.Infrastructure.Commands.Jobs;
using NomNomzBot.Infrastructure.CustomEvents;
using NomNomzBot.Infrastructure.CustomEvents.EventHandlers;
using NomNomzBot.Infrastructure.Dashboard.Replay;
using NomNomzBot.Infrastructure.Economy;
using NomNomzBot.Infrastructure.EventStore;
using NomNomzBot.Infrastructure.Giveaways;
using NomNomzBot.Infrastructure.Obs.EventHandlers;
using NomNomzBot.Infrastructure.Obs.PipelineActions;
using NomNomzBot.Infrastructure.Platform.Eventing;
using NomNomzBot.Infrastructure.Platform.Pipeline;
using NomNomzBot.Infrastructure.Platform.Pipeline.CoreActions;
using NomNomzBot.Infrastructure.Stream;
using NomNomzBot.Infrastructure.Stream.EventHandlers;
using NomNomzBot.Infrastructure.Tests.Chat;
using NomNomzBot.Infrastructure.Tests.Content.PlatformContent;
using NomNomzBot.Infrastructure.Tests.Economy;
using NomNomzBot.Infrastructure.Tests.EventStore;
using NomNomzBot.Infrastructure.Tests.Identity;
using NomNomzBot.Infrastructure.Tests.Persistence;
using NomNomzBot.Infrastructure.Tests.Platform.Pipeline;
using NSubstitute;
using static NomNomzBot.Infrastructure.Tests.Obs.GuardedObs;

namespace NomNomzBot.Infrastructure.Tests.Obs;

/// <summary>
/// The streamer's own flow has a step that ends the stream. A live event runs it, whoever caused the event. A
/// person who tests the same flow needs the broadcast right, and a replay leaves the step out. Every test runs
/// under a helper's dashboard action, with the real engine, the real step and the real guard in front of OBS.
/// </summary>
public sealed class BroadcastStepInEventResponseTests
{
    private const string RaidStart = "channel.raid.start";
    private const string StopStreamGraph =
        """{"steps":[{"action":{"type":"obs_streaming","action":"stop"}}]}""";
    private static readonly Guid EndStreamPipeline = Guid.Parse(
        "0192a000-0000-7000-8000-00000000d022"
    );
    private static readonly FakeTimeProvider Clock = new(
        new DateTimeOffset(2026, 12, 24, 12, 0, 0, TimeSpan.Zero)
    );

    private sealed record Rig(
        AuthDbContext Db,
        RecordingObs Obs,
        PipelineEngine Engine,
        ITemplateResolver Templates,
        EventResponseExecutor Executor
    );

    private static ITemplateResolver LiteralTemplates()
    {
        ITemplateResolver templates = Substitute.For<ITemplateResolver>();
        templates
            .ResolveAsync(
                Arg.Any<string>(),
                Arg.Any<IDictionary<string, string>>(),
                Arg.Any<Guid?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(call => Task.FromResult((string)call[0]));
        return templates;
    }

    private static PipelineEngine EngineOver(
        IApplicationDbContext db,
        RecordingObs obs,
        ITemplateResolver templates,
        bool mayBroadcast
    ) =>
        new(
            db,
            Substitute.For<IChannelRegistry>(),
            [
                new ObsStreamingAction(
                    Build(obs, mayBroadcast),
                    new OutgoingRaidStreamGate(Clock, NullLogger<OutgoingRaidStreamGate>.Instance),
                    Platform.MainChannelLookups.OwnChannels()
                ),
                new WaitForEventAction(templates),
            ],
            [],
            templates,
            NullLogger<PipelineEngine>.Instance,
            Clock,
            Sanctions
        );

    private static EventResponseExecutor ExecutorOver(
        IApplicationDbContext db,
        PipelineEngine engine,
        ITemplateResolver templates
    ) =>
        new(
            db,
            engine,
            templates,
            TestReplyDispatcher.OverProvider(Substitute.For<IChatProvider>()),
            Sanctions,
            Substitute.For<IEventResponseOverlayNotifier>(),
            Substitute.For<ITtsDispatchService>(),
            Substitute.For<ICommandInvoker>(),
            NullLogger<EventResponseExecutor>.Instance
        );

    /// <summary>A channel whose response to <paramref name="eventType"/> is a pipeline that ends the stream.</summary>
    private static async Task<Rig> BuildAsync(
        bool mayBroadcast = false,
        string eventType = RaidStart
    )
    {
        AuthDbContext db = AuthTestBuilder.NewContext();
        db.Users.Add(
            new()
            {
                Id = Helper,
                TwitchUserId = "4242",
                Username = "helper",
                UsernameNormalized = "helper",
                DisplayName = "Helper",
            }
        );
        db.Channels.Add(
            new()
            {
                Id = Channel,
                OwnerUserId = Channel,
                Name = "streamer",
                NameNormalized = "streamer",
            }
        );
        db.Pipelines.Add(
            new()
            {
                Id = EndStreamPipeline,
                BroadcasterId = Channel,
                Name = "End the stream",
                IsEnabled = true,
                GraphJsonCache = StopStreamGraph,
            }
        );
        db.EventResponses.Add(
            new()
            {
                Id = Guid.CreateVersion7(),
                BroadcasterId = Channel,
                EventType = eventType,
                ResponseType = "pipeline",
                PipelineId = EndStreamPipeline,
                IsEnabled = true,
            }
        );
        await db.SaveChangesAsync();

        RecordingObs obs = new();
        ITemplateResolver templates = LiteralTemplates();
        PipelineEngine engine = EngineOver(db, obs, templates, mayBroadcast);
        return new(db, obs, engine, templates, ExecutorOver(db, engine, templates));
    }

    private static OutgoingRaidStartedAlertHandler RaidHandler(Rig rig)
    {
        ServiceProvider provider = new ServiceCollection()
            .AddSingleton<IApplicationDbContext>(rig.Db)
            .AddSingleton<IEventResponseExecutor>(rig.Executor)
            .BuildServiceProvider();
        return new(
            provider.GetRequiredService<IServiceScopeFactory>(),
            rig.Engine,
            NullLogger<OutgoingRaidStartedAlertHandler>.Instance
        );
    }

    private static OutgoingRaidStartedEvent Raid() =>
        new()
        {
            BroadcasterId = Channel,
            ToUserId = "100000013",
            ToDisplayName = "FriendlyFox",
            ToLogin = "friendlyfox",
            ViewerCount = 87,
        };

    [Fact]
    public async Task A_live_event_a_helper_caused_runs_the_streamers_flow_and_stops_the_stream()
    {
        Rig rig = await BuildAsync(eventType: "obs.SceneChanged");

        using IDisposable acting = Sanctions.Begin(HelperAction());
        await rig.Executor.ExecuteAsync(
            Channel,
            "obs.SceneChanged",
            userId: null,
            userDisplayName: null,
            []
        );

        rig.Obs.Received.Should().Equal("StopStream");
        Sanctions.Current.Should().Be(HelperAction(), "the helper's own action goes on as theirs");
    }

    [Fact]
    public async Task A_raid_a_helper_started_runs_the_streamers_raid_flow_and_stops_the_stream()
    {
        Rig rig = await BuildAsync();

        using IDisposable acting = Sanctions.Begin(HelperAction());
        await RaidHandler(rig).HandleAsync(Raid());

        rig.Obs.Received.Should().Equal("StopStream");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task The_test_button_stops_the_stream_only_for_a_person_with_the_right(
        bool mayBroadcast
    )
    {
        Rig rig = await BuildAsync(mayBroadcast);
        EventResponseTestService service = new(
            rig.Db,
            rig.Engine,
            rig.Templates,
            TestReplyDispatcher.OverProvider(Substitute.For<IChatProvider>()),
            Sanctions,
            Substitute.For<IEventResponseOverlayNotifier>(),
            Substitute.For<ITtsDispatchService>(),
            Substitute.For<ICommandInvoker>(),
            Substitute.For<IOverlayPresenceRegistry>(),
            NullLogger<EventResponseExecutor>.Instance
        );

        using IDisposable acting = Sanctions.Begin(HelperAction());
        Result<EventResponseTestResult> result = await service.FireAsync(
            Channel,
            RaidStart,
            Helper
        );

        EventResponseTestStep step = result.Value.PipelineSteps.Should().ContainSingle().Subject;
        step.ActionType.Should().Be("obs_streaming");
        step.Succeeded.Should().Be(mayBroadcast);
        string[] expected = mayBroadcast ? ["StopStream"] : [];
        rig.Obs.Received.Should().Equal(expected);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task The_replay_button_never_stops_the_stream_and_counts_the_step_as_left_out(
        bool mayBroadcast
    )
    {
        Rig rig = await BuildAsync(mayBroadcast);
        OutgoingRaidStartedEvent raid = Raid();
        EventStoreSubscriber journal = new(
            new EventJournalService(
                rig.Db,
                new CountingTenantSequenceAllocator(),
                new TestUnitOfWork(rig.Db),
                Clock,
                new PassthroughEventPayloadProtector(),
                Substitute.For<ICurrentUserService>()
            ),
            new EventUpcasterRegistry([])
        );
        Result<EventRecord> stored = await journal.CaptureAsync(raid);
        stored.IsSuccess.Should().BeTrue(stored.ErrorMessage);
        JournaledDomainEventReader reader = new(
            new EventPayloadProtector(Substitute.For<ISubjectKeyService>()),
            new EventUpcasterRegistry([]),
            new DomainEventTypeRegistry()
        );
        ActivityReplayService service = new(
            rig.Db,
            reader,
            new GiftBombChainResolver(rig.Db, reader),
            [RaidHandler(rig)],
            Substitute.For<IRenderedAlertReplayer>(),
            new ShoutoutReplayPresenter(
                rig.Db,
                Substitute.For<ITwitchChatApi>(),
                Substitute.For<ITtsDispatchService>(),
                Substitute.For<IEventResponseOverlayNotifier>(),
                NullLogger<ShoutoutReplayPresenter>.Instance
            )
        );

        using IDisposable acting = Sanctions.Begin(HelperAction());
        Result<ActivityReplayResult> replayed = await service.ReplayAsync(
            Channel,
            raid.EventId.ToString()
        );

        rig.Obs.Received.Should().BeEmpty("a replay leaves out what changes something");
        replayed.IsSuccess.Should().BeTrue(replayed.ErrorMessage);
        replayed.Value.StepsSkipped.Should().Be(1);
    }

    [Fact]
    public async Task A_flow_that_waits_for_the_event_goes_on_and_stops_the_stream()
    {
        PipelineTreeExecutionTestDbContext db = PipelineTreeExecutionTestDbContext.New();
        Guid wrapper = Guid.CreateVersion7();
        db.PipelineSteps.AddRange(
            new()
            {
                Id = wrapper,
                PipelineId = EndStreamPipeline,
                BroadcasterId = Channel,
                BlockKind = "loop",
                BlockConfigJson = """{"mode":"repeat","count":1}""",
                Order = 0,
                ActionType = "noop",
                ConfigJson = """{"type":"noop"}""",
                IsEnabled = true,
            },
            new()
            {
                Id = Guid.CreateVersion7(),
                PipelineId = EndStreamPipeline,
                BroadcasterId = Channel,
                ParentStepId = wrapper,
                Order = 0,
                ActionType = "wait_for_event",
                ConfigJson = """{"type":"wait_for_event","event_name":"obs.SceneChanged"}""",
                IsEnabled = true,
            },
            new()
            {
                Id = Guid.CreateVersion7(),
                PipelineId = EndStreamPipeline,
                BroadcasterId = Channel,
                ParentStepId = wrapper,
                Order = 1,
                ActionType = "obs_streaming",
                ConfigJson = """{"type":"obs_streaming","action":"stop"}""",
                IsEnabled = true,
            }
        );
        await db.SaveChangesAsync();
        RecordingObs obs = new();
        ITemplateResolver templates = LiteralTemplates();
        PipelineEngine engine = EngineOver(db, obs, templates, mayBroadcast: false);
        PipelineExecutionResult parked = await engine.ExecuteAsync(
            new()
            {
                BroadcasterId = Channel,
                PipelineId = EndStreamPipeline,
                TriggeredByUserId = "100000013",
                TriggeredByDisplayName = "FriendlyFox",
            }
        );
        parked.Outcome.Should().Be(PipelineOutcome.Suspended);
        obs.Received.Should().BeEmpty();
        ObsEventTriggerSource trigger = new(
            ExecutorOver(db, engine, templates),
            NullLogger<ObsEventTriggerSource>.Instance
        );

        using IDisposable acting = Sanctions.Begin(HelperAction());
        await trigger.HandleAsync(
            new()
            {
                BroadcasterId = Channel,
                ObsEventType = "SceneChanged",
                DataJson = "{}",
            }
        );

        obs.Received.Should().Equal("StopStream");
    }

    private static CommandInvoker InvokerOver(Rig rig) =>
        new(
            rig.Db,
            rig.Engine,
            Substitute.For<IOwnerActionService>(),
            Substitute.For<IChannelTwitchBotResolver>(),
            rig.Templates,
            Substitute.For<IReplyDispatcher>(),
            Substitute.For<IBuiltinCommandCatalog>(),
            Sanctions,
            Substitute.For<IScriptRunner>()
        );

    /// <summary>Chat runs the streamer's command: no dashboard person stands behind it.</summary>
    [Fact]
    public async Task The_streamers_command_still_stops_the_stream()
    {
        Rig rig = await BuildAsync();
        Guid command = Guid.CreateVersion7();
        rig.Db.Commands.Add(
            new()
            {
                Id = command,
                BroadcasterId = Channel,
                Name = "endstream",
                NameNormalized = "endstream",
                Tier = "pipeline",
                PipelineId = EndStreamPipeline,
                IsEnabled = true,
            }
        );
        AddEndStreamStep(rig);
        await rig.Db.SaveChangesAsync();

        Result<InvocationOutcome> run = await InvokerOver(rig)
            .InvokeAsync(
                Channel,
                new(BindingTargetKind.Command, command.ToString()),
                new("100000013", "FriendlyFox", Args: "", TriggerSource: "chat")
            );

        run.IsSuccess.Should().BeTrue(run.ErrorMessage);
        rig.Obs.Received.Should().Equal("StopStream");
    }

    [Fact]
    public async Task The_streamers_timer_still_stops_the_stream()
    {
        Rig rig = await BuildAsync();
        rig.Db.Timers.Add(
            new()
            {
                Id = Guid.CreateVersion7(),
                BroadcasterId = Channel,
                Name = "closing time",
                Messages = [],
                PipelineId = EndStreamPipeline,
                IntervalMinutes = 15,
                IsEnabled = true,
                Categories = [],
            }
        );
        AddEndStreamStep(rig);
        await rig.Db.SaveChangesAsync();
        ChannelContext live = new()
        {
            BroadcasterId = Channel,
            TwitchChannelId = "tw-22",
            ChannelName = "streamer",
            IsLive = true,
            WentLiveAt = Clock.GetUtcNow().AddHours(-2),
        };
        IChannelRegistry registry = Substitute.For<IChannelRegistry>();
        registry.GetAll().Returns([live]);
        registry.GetLiveChannels().Returns([live]);
        registry.Get(Channel).Returns(live);
        IRunOnceGuard lease = Substitute.For<IRunOnceGuard>();
        lease
            .TryAcquireAsync(Arg.Any<string>(), Arg.Any<TimeSpan>(), Arg.Any<CancellationToken>())
            .Returns(_ => Substitute.For<IAsyncDisposable>());
        using ServiceProvider services = new ServiceCollection()
            .AddSingleton(lease)
            .AddSingleton<IApplicationDbContext>(rig.Db)
            .AddSingleton<IPipelineEngine>(rig.Engine)
            .AddSingleton<ICommandInvoker>(InvokerOver(rig))
            .AddSingleton(Substitute.For<IChatProvider>())
            .AddSingleton(Substitute.For<IReplyDispatcher>())
            .AddSingleton<IOutboundSanctionAccessor>(Sanctions)
            .BuildServiceProvider();
        TimerService timers = new(
            services.GetRequiredService<IServiceScopeFactory>(),
            registry,
            rig.Templates,
            Clock,
            NullLogger<TimerService>.Instance
        );

        await timers.TickAsync(CancellationToken.None);

        rig.Obs.Received.Should().Equal("StopStream");
    }

    /// <summary>A flow that starts by its id alone needs its saved step.</summary>
    private static void AddEndStreamStep(Rig rig) =>
        rig.Db.PipelineSteps.Add(
            new()
            {
                Id = Guid.CreateVersion7(),
                PipelineId = EndStreamPipeline,
                BroadcasterId = Channel,
                ActionType = "obs_streaming",
                ConfigJson = """{"type":"obs_streaming","action":"stop"}""",
                IsEnabled = true,
            }
        );

    /// <summary>Two roads to the same flow: the prize is the pipeline itself, or a command that runs it.</summary>
    [Theory]
    [InlineData(BindingTargetKind.Pipeline)]
    [InlineData(BindingTargetKind.Command)]
    public async Task A_giveaway_prize_runs_the_streamers_flow_when_a_helper_without_the_right_draws(
        BindingTargetKind prize
    )
    {
        Rig rig = await BuildAsync();
        Guid command = Guid.CreateVersion7();
        rig.Db.Commands.Add(
            new()
            {
                Id = command,
                BroadcasterId = Channel,
                Name = "endstream",
                NameNormalized = "endstream",
                Tier = "pipeline",
                PipelineId = EndStreamPipeline,
                IsEnabled = true,
            }
        );
        Guid prizeId = prize switch
        {
            BindingTargetKind.Command => command,
            _ => EndStreamPipeline,
        };
        Giveaway giveaway = new()
        {
            BroadcasterId = Channel,
            Title = "End the stream",
            EntryMode = GiveawayEntryMode.Keyword,
            Keyword = "!win",
            PrizeMode = GiveawayPrizeMode.Pipeline,
            Status = GiveawayStatus.Open,
        };
        giveaway.SetBindingTarget(new(prize, prizeId.ToString()));
        rig.Db.Giveaways.Add(giveaway);
        rig.Db.GiveawayEntries.Add(
            new()
            {
                BroadcasterId = Channel,
                GiveawayId = giveaway.Id,
                ViewerUserId = Guid.CreateVersion7(),
                ViewerTwitchUserId = "100000013",
                EnteredAt = Clock.GetUtcNow().UtcDateTime,
            }
        );
        AddEndStreamStep(rig);
        await rig.Db.SaveChangesAsync();
        GiveawayFulfillment fulfillment = new(
            rig.Db,
            Substitute.For<ICurrencyAccountService>(),
            new ServiceCollection()
                .AddSingleton<IPipelineEngine>(rig.Engine)
                .AddSingleton<ICommandInvoker>(InvokerOver(rig))
                .BuildServiceProvider(),
            [],
            Substitute.For<IInboundOriginChatSender>(),
            Substitute.For<ITokenProtector>(),
            Clock,
            Sanctions,
            NullLogger<GiveawayFulfillment>.Instance
        );
        GiveawayService giveaways = new(
            rig.Db,
            new PassThroughUnitOfWork(),
            new RecordingEventBus(),
            Substitute.For<ICurrencyAccountService>(),
            fulfillment,
            Substitute.For<IAgeConsentService>(),
            Clock,
            NullLogger<GiveawayService>.Instance
        );

        using IDisposable drawing = Sanctions.Begin(HelperAction());
        Result<IReadOnlyList<GiveawayWinnerDto>> drawn = await giveaways.DrawAsync(
            Channel,
            giveaway.Id
        );

        drawn.IsSuccess.Should().BeTrue(drawn.ErrorMessage);
        rig.Obs.Received.Should().Equal("StopStream");
        Sanctions.Current.Should().Be(HelperAction(), "the draw itself stays the helper's action");
    }

    [Fact]
    public async Task A_store_item_the_streamer_sells_runs_its_flow_for_a_buyer_without_the_right()
    {
        Rig rig = await BuildAsync();
        ICurrencyAccountService accounts = Substitute.For<ICurrencyAccountService>();
        accounts
            .PostLedgerEntryAsync(
                Arg.Any<Guid>(),
                Arg.Any<PostLedgerEntryCommand>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(
                Result.Success(
                    new CurrencyLedgerEntryDto(
                        1,
                        1,
                        Guid.CreateVersion7(),
                        Helper,
                        -30,
                        70,
                        "SpendCatalog",
                        null,
                        null,
                        null,
                        null,
                        null,
                        null,
                        Clock.GetUtcNow().UtcDateTime
                    )
                )
            );
        CatalogService store = new(
            rig.Db,
            accounts.RunningSteps<CatalogPurchase>(),
            new RecordingEventBus(),
            Clock,
            new(InvokerOver(rig)),
            Sanctions,
            NullLogger<CatalogService>.Instance
        );
        Result<CatalogItemDto> item = await store.CreateItemAsync(
            Channel,
            new(
                "End the stream",
                Description: null,
                "pipeline",
                Cost: 30,
                IconUrl: null,
                IsEnabled: true,
                "Everyone",
                EndStreamPipeline,
                CooldownSeconds: 0,
                CooldownPerUser: false,
                StockLimit: null,
                MaxPerViewerPerStream: null,
                SortOrder: 0
            )
        );

        using IDisposable buying = Sanctions.Begin(
            OutboundSanction.UserAction("economy:catalog:purchase", Helper)
        );
        Result<CatalogPurchaseDto> bought = await store.PurchaseAsync(
            Channel,
            new(item.Value.Id, Helper, string.Empty, 0, IdempotencyKey: null)
        );

        bought.IsSuccess.Should().BeTrue(bought.ErrorMessage);
        rig.Obs.Received.Should().Equal("StopStream");
    }

    /// <summary>The bus, with the one listener these tests are about.</summary>
    private sealed class CustomDataBus(CustomDataTriggerHandler listener) : IEventBus
    {
        public Task PublishAsync<TEvent>(
            TEvent @event,
            CancellationToken cancellationToken = default
        )
            where TEvent : class, IDomainEvent =>
            @event switch
            {
                CustomDataReceivedEvent received => listener.HandleAsync(
                    received,
                    cancellationToken
                ),
                _ => Task.CompletedTask,
            };

        public void PublishFireAndForget<TEvent>(TEvent @event)
            where TEvent : class, IDomainEvent =>
            throw new NotSupportedException("Custom data is published and awaited.");
    }

    private static async Task<(
        CustomDataIngestService Ingest,
        CustomDataSourceService Sources,
        Guid SourceId
    )> CustomDataAsync(Rig rig)
    {
        CustomDataSource source = new()
        {
            BroadcasterId = Channel,
            Name = "heartrate",
            DisplayName = "Heart rate",
            SourceKind = "poll",
            EndpointUrl = "https://api.example.com/heart",
            FieldMapJson = """{"bpm":"$.bpm"}""",
            IsEnabled = true,
        };
        rig.Db.CustomDataSources.Add(source);
        await rig.Db.SaveChangesAsync();
        CustomDataBus bus = new(new(rig.Executor, NullLogger<CustomDataTriggerHandler>.Instance));
        CustomDataIngestService ingest = new(rig.Db, bus, Substitute.For<ICacheService>());
        CustomDataSourceService sources = new(
            rig.Db,
            Substitute.For<ITokenProtector>(),
            ingest,
            Substitute.For<ICustomDataEgressFetcher>(),
            [],
            Substitute.For<IInboundWebhookEndpointService>(),
            bus
        );
        return (ingest, sources, source.Id);
    }

    [Fact]
    public async Task Live_custom_data_runs_the_streamers_flow_and_stops_the_stream()
    {
        Rig rig = await BuildAsync(eventType: "custom.heartrate");
        (CustomDataIngestService ingest, _, Guid sourceId) = await CustomDataAsync(rig);

        using IDisposable acting = Sanctions.Begin(HelperAction());
        Result received = await ingest.IngestAsync(Channel, sourceId, """{"bpm":180}""");

        received.IsSuccess.Should().BeTrue(received.ErrorMessage);
        rig.Obs.Received.Should().Equal("StopStream");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task The_custom_data_test_button_stops_the_stream_only_for_a_person_with_the_right(
        bool mayBroadcast
    )
    {
        Rig rig = await BuildAsync(mayBroadcast, "custom.heartrate");
        (_, CustomDataSourceService sources, Guid sourceId) = await CustomDataAsync(rig);

        using IDisposable acting = Sanctions.Begin(HelperAction());
        Result tested = await sources.TestAsync(Channel, sourceId, """{"bpm":180}""");

        tested.IsSuccess.Should().BeTrue(tested.ErrorMessage);
        string[] expected = mayBroadcast ? ["StopStream"] : [];
        rig.Obs.Received.Should().Equal(expected);
    }
}
