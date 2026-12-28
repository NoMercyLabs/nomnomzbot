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
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Billing;
using NomNomzBot.Application.Contracts.Tts;
using NomNomzBot.Application.DTOs.Billing;
using NomNomzBot.Application.Rewards.Services;
using NomNomzBot.Application.Sound.Services;
using NomNomzBot.Application.Tts.Dtos;
using NomNomzBot.Application.Tts.Services;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Domain.Tts.Entities;
using NomNomzBot.Domain.Tts.Events;
using NomNomzBot.Domain.Tts.Interfaces;
using NomNomzBot.Infrastructure.Billing;
using NomNomzBot.Infrastructure.Platform.Caching;
using NomNomzBot.Infrastructure.Tests.EventStore;
using NomNomzBot.Infrastructure.Tests.Identity;
using NomNomzBot.Infrastructure.Tts;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Tts;

/// <summary>
/// Proves the TTS dispatch legs (tts.md §3.4). Self-host: a disabled channel / over-cap text is rejected with no
/// synthesis, no play, and no ledger row (a reject event fires); an enabled valid request synthesizes, stores,
/// pushes to the overlay, appends a usage-ledger row, and publishes a dispatched event; a per-viewer voice wins
/// over the channel default; the opt-out profanity censor masks the spoken text before synthesis when enabled (and
/// leaves it raw when disabled); a synthesis failure rejects rather than playing silence. Client-edge: a passing
/// request pushes a TtsSpeak overlay payload (resolved voice + censored text) and synthesizes NO server audio, while
/// the gates still reject before any push. Assertions are on the collaborators actually driven + the persisted ledger.
/// </summary>
public sealed partial class TtsDispatchServiceTests
{
    private static TtsProviderBudgetStatusDto Budget(string provider, int limit) =>
        new(provider, limit, 0, limit, [new("default", limit, 0, limit)]);

    private static ITtsProvider Provider(string name)
    {
        ITtsProvider provider = Substitute.For<ITtsProvider>();
        provider
            .SynthesizeAsync(
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<double?>(),
                Arg.Any<double?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(call =>
                Task.FromResult(
                    new TtsSynthesisResult
                    {
                        AudioData = [1, 2, 3],
                        DurationMs = 500,
                        Provider = name,
                        VoiceId = call.ArgAt<string>(1),
                        ContentHash = "hash",
                    }
                )
            );
        provider
            .SynthesizeSegmentsAsync(
                Arg.Any<IReadOnlyList<TtsSegment>>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(call =>
                Task.FromResult(
                    new TtsSynthesisResult
                    {
                        AudioData = [1, 2, 3],
                        DurationMs = 500,
                        Provider = name,
                        VoiceId = call.Arg<IReadOnlyList<TtsSegment>>()[0].VoiceId,
                        ContentHash = "hash",
                    }
                )
            );
        return provider;
    }

    [Fact]
    public async Task Budget_limit_speaks_with_next_provider_and_ledgers_reason()
    {
        Harness h = Build(
            defaultProvider: "azure",
            providerBudgets: [Budget("azure", 5), Budget("edge", 100)],
            fallbackProviders: ["edge"]
        );
        h.Db.TtsUsageRecords.Add(
            new TtsUsageRecord
            {
                BroadcasterId = Tenant,
                UserId = Viewer,
                Provider = "azure",
                Share = "default",
                CharacterCount = 5,
                VoiceId = "default-voice",
                OccurredAt = T0,
            }
        );
        await h.Db.SaveChangesAsync();
        ITtsProvider edge = Provider("edge");
        h.ByokProviders.CreateForChannelAsync(Tenant, "edge", Arg.Any<CancellationToken>())
            .Returns(Result.Success(edge));

        Result<TtsDispatchOutcome> result = await h.Service.RequestSpeakAsync(Speak("hello"));

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        result.Value.Provider.Should().Be("edge");
        TtsUsageRecord spoken = (
            await h.Db.TtsUsageRecords.OrderByDescending(r => r.Id).FirstAsync()
        );
        spoken.Provider.Should().Be("edge");
        spoken.FallbackReason.Should().Be("budget");
        spoken.CharacterCount.Should().Be(5);
    }

    [Fact]
    public async Task Provider_failure_speaks_with_next_provider_without_reject_event()
    {
        Harness h = Build(
            defaultProvider: "azure",
            providerBudgets: [Budget("azure", 50), Budget("edge", 50)],
            fallbackProviders: ["edge"]
        );
        ITtsProvider azure = Provider("azure");
        azure
            .SynthesizeAsync(
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<double?>(),
                Arg.Any<double?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns<Task<TtsSynthesisResult>>(_ => throw new InvalidOperationException("down"));
        h.ByokProviders.CreateForChannelAsync(Tenant, "azure", Arg.Any<CancellationToken>())
            .Returns(Result.Success(azure));
        ITtsProvider edge = Provider("edge");
        h.ByokProviders.CreateForChannelAsync(Tenant, "edge", Arg.Any<CancellationToken>())
            .Returns(Result.Success(edge));

        Result<TtsDispatchOutcome> result = await h.Service.RequestSpeakAsync(Speak("hello"));

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        result.Value.Provider.Should().Be("edge");
        (await h.Db.TtsUsageRecords.SingleAsync(r => !r.Failed))
            .FallbackReason.Should()
            .Be("provider_failure");
        await h
            .Bus.DidNotReceive()
            .PublishAsync(Arg.Any<TtsUtteranceRejectedEvent>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Named_provider_and_share_are_used_for_one_line()
    {
        Harness h = Build(
            providerBudgets:
            [
                new("azure", 100, 0, 100, [new("default", 60, 0, 60), new("journal", 40, 0, 40)]),
            ]
        );
        ITtsProvider azure = Provider("azure");
        h.ByokProviders.CreateForChannelAsync(Tenant, "azure", Arg.Any<CancellationToken>())
            .Returns(Result.Success(azure));

        Result<TtsDispatchOutcome> result = await h.Service.RequestSpeakAsync(
            Speak("entry") with
            {
                ProviderOverride = "azure",
                BudgetShare = "journal",
            }
        );

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        TtsUsageRecord row = await h.Db.TtsUsageRecords.SingleAsync();
        row.Provider.Should().Be("azure");
        row.Share.Should().Be("journal");
    }

    [Fact]
    public async Task Named_elevenlabs_provider_uses_its_own_voice_for_the_line()
    {
        Harness h = Build(
            defaultVoice: "en-US-AriaNeural",
            providerBudgets: [Budget("elevenlabs", 50)]
        );
        h.Db.TtsVoices.Add(CatalogueVoice("eleven-voice", "en-US", provider: "elevenlabs"));
        await h.Db.SaveChangesAsync();
        ITtsProvider elevenlabs = Provider("elevenlabs");
        elevenlabs
            .SynthesizeAsync(
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<double?>(),
                Arg.Any<double?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(call =>
                Task.FromResult(
                    new TtsSynthesisResult
                    {
                        AudioData = call.ArgAt<string>(1) == "eleven-voice" ? [1, 2, 3] : [],
                        DurationMs = 500,
                        Provider = "elevenlabs",
                        VoiceId = call.ArgAt<string>(1),
                        ContentHash = "hash",
                    }
                )
            );
        h.ByokProviders.CreateForChannelAsync(Tenant, "elevenlabs", Arg.Any<CancellationToken>())
            .Returns(Result.Success(elevenlabs));

        Result<TtsDispatchOutcome> result = await h.Service.RequestSpeakAsync(
            Speak("hello") with
            {
                ProviderOverride = "elevenlabs",
            }
        );

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        result.Value.VoiceId.Should().Be("eleven-voice");
        TtsUsageRecord row = await h.Db.TtsUsageRecords.SingleAsync();
        row.Provider.Should().Be("elevenlabs");
        row.VoiceId.Should().Be("eleven-voice");
        await elevenlabs
            .Received(1)
            .SynthesizeAsync(
                "hello",
                "eleven-voice",
                Arg.Any<double?>(),
                Arg.Any<double?>(),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task Provider_failure_uses_a_voice_the_fallback_can_speak()
    {
        Harness h = Build(
            defaultProvider: "elevenlabs",
            defaultVoice: "eleven-voice",
            providerBudgets: [Budget("elevenlabs", 50), Budget("edge", 50)],
            fallbackProviders: ["edge"]
        );
        h.Db.TtsVoices.Add(CatalogueVoice("eleven-voice", "en-US", provider: "elevenlabs"));
        await h.Db.SaveChangesAsync();
        ITtsProvider elevenlabs = Provider("elevenlabs");
        elevenlabs
            .SynthesizeAsync(
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<double?>(),
                Arg.Any<double?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns<Task<TtsSynthesisResult>>(_ => throw new InvalidOperationException("down"));
        h.ByokProviders.CreateForChannelAsync(Tenant, "elevenlabs", Arg.Any<CancellationToken>())
            .Returns(Result.Success(elevenlabs));
        ITtsProvider edge = Provider("edge");
        edge.SynthesizeAsync(
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<double?>(),
                Arg.Any<double?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(call =>
                Task.FromResult(
                    new TtsSynthesisResult
                    {
                        AudioData = (
                            call.ArgAt<string>(1) == TtsVoice.FallbackDefaultVoiceId
                        ) switch
                        {
                            true => [1, 2, 3],
                            false => [],
                        },
                        DurationMs = 500,
                        Provider = "edge",
                        VoiceId = call.ArgAt<string>(1),
                        ContentHash = "hash",
                    }
                )
            );
        h.ByokProviders.CreateForChannelAsync(Tenant, "edge", Arg.Any<CancellationToken>())
            .Returns(Result.Success(edge));

        Result<TtsDispatchOutcome> result = await h.Service.RequestSpeakAsync(Speak("hello"));

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        result.Value.Provider.Should().Be("edge");
        result.Value.VoiceId.Should().Be(TtsVoice.FallbackDefaultVoiceId);
        TtsUsageRecord row = await h.Db.TtsUsageRecords.SingleAsync(record => !record.Failed);
        row.VoiceId.Should().Be(TtsVoice.FallbackDefaultVoiceId);
        row.FallbackReason.Should().Be("provider_failure");
    }

    [Fact]
    public async Task Named_provider_maps_each_block_to_a_voice_it_can_speak()
    {
        Harness h = Build(
            defaultVoice: "en-US-AriaNeural",
            providerBudgets: [Budget("elevenlabs", 50)]
        );
        h.Db.TtsVoices.Add(CatalogueVoice("eleven-voice", "en-US", provider: "elevenlabs"));
        await h.Db.SaveChangesAsync();
        ITtsProvider elevenlabs = Provider("elevenlabs");
        elevenlabs
            .SynthesizeSegmentsAsync(
                Arg.Any<IReadOnlyList<TtsSegment>>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(call =>
            {
                IReadOnlyList<TtsSegment> parts = call.Arg<IReadOnlyList<TtsSegment>>();
                return Task.FromResult(
                    new TtsSynthesisResult
                    {
                        AudioData = parts.All(part => part.VoiceId == "eleven-voice") switch
                        {
                            true => [1, 2, 3],
                            false => [],
                        },
                        DurationMs = 500,
                        Provider = "elevenlabs",
                        VoiceId = parts[0].VoiceId,
                        ContentHash = "hash",
                    }
                );
            });
        h.ByokProviders.CreateForChannelAsync(Tenant, "elevenlabs", Arg.Any<CancellationToken>())
            .Returns(Result.Success(elevenlabs));

        Result<TtsDispatchOutcome> result = await h.Service.RequestSpeakAsync(
            Speak("unused") with
            {
                ProviderOverride = "elevenlabs",
                Segments = [new("hello"), new("world")],
            }
        );

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        result.Value.Provider.Should().Be("elevenlabs");
        result.Value.VoiceId.Should().Be("eleven-voice");
        TtsUsageRecord row = await h.Db.TtsUsageRecords.SingleAsync();
        row.Text.Should().Be("hello world");
        row.VoiceId.Should().Be("eleven-voice");
        IReadOnlyList<TtsSegment> spoken = elevenlabs
            .ReceivedCalls()
            .Where(call =>
                call.GetMethodInfo().Name == nameof(ITtsProvider.SynthesizeSegmentsAsync)
            )
            .Select(call => (IReadOnlyList<TtsSegment>)call.GetArguments()[0]!)
            .Single();
        spoken.Select(part => part.VoiceId).Should().Equal("eleven-voice", "eleven-voice");
    }

    [Fact]
    public async Task Exhausted_share_falls_back_while_the_provider_still_has_room()
    {
        Harness h = Build(
            defaultProvider: "azure",
            providerBudgets:
            [
                new("azure", 100, 0, 100, [new("default", 80, 0, 80), new("journal", 20, 0, 20)]),
                Budget("edge", 100),
            ],
            fallbackProviders: ["edge"]
        );
        h.Db.TtsUsageRecords.Add(
            new TtsUsageRecord
            {
                BroadcasterId = Tenant,
                UserId = Viewer,
                Provider = "azure",
                Share = "journal",
                CharacterCount = 20,
                VoiceId = "default-voice",
                OccurredAt = T0,
            }
        );
        await h.Db.SaveChangesAsync();
        ITtsProvider edge = Provider("edge");
        h.ByokProviders.CreateForChannelAsync(Tenant, "edge", Arg.Any<CancellationToken>())
            .Returns(Result.Success(edge));

        Result<TtsDispatchOutcome> result = await h.Service.RequestSpeakAsync(
            Speak("entry") with
            {
                BudgetShare = "journal",
            }
        );

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        TtsUsageRecord row = await h
            .Db.TtsUsageRecords.OrderByDescending(item => item.Id)
            .FirstAsync();
        row.Provider.Should().Be("edge");
        row.Share.Should().Be("default");
        row.FallbackReason.Should().Be("budget");
    }

    [Fact]
    public async Task Moderator_approval_keeps_the_named_provider_and_share()
    {
        Harness h = Build(
            modApprovalRequired: true,
            providerBudgets:
            [
                new("azure", 100, 0, 100, [new("default", 60, 0, 60), new("journal", 40, 0, 40)]),
            ]
        );
        ITtsProvider azure = Provider("azure");
        h.ByokProviders.CreateForChannelAsync(Tenant, "azure", Arg.Any<CancellationToken>())
            .Returns(Result.Success(azure));

        Result<TtsDispatchOutcome> queued = await h.Service.RequestSpeakAsync(
            Speak("entry") with
            {
                ProviderOverride = "azure",
                BudgetShare = "journal",
            }
        );
        TtsApprovalQueueEntry entry = await h.Db.TtsApprovalQueueEntries.SingleAsync();

        queued.Value.Disposition.Should().Be(TtsDispatchDisposition.Queued);
        entry.ProviderOverride.Should().Be("azure");
        entry.BudgetShare.Should().Be("journal");
        (await h.Service.ApproveAsync(Tenant, entry.Id, Guid.NewGuid()))
            .IsSuccess.Should()
            .BeTrue();
        TtsUsageRecord row = await h.Db.TtsUsageRecords.SingleAsync();
        row.Provider.Should().Be("azure");
        row.Share.Should().Be("journal");
        row.WasModApproved.Should().BeTrue();
    }

    [Fact]
    public async Task Unknown_provider_is_a_validation_error_and_writes_no_ledger_row()
    {
        Harness h = Build(providerBudgets: [Budget("edge", 50)]);

        Result<TtsDispatchOutcome> result = await h.Service.RequestSpeakAsync(
            Speak("hello") with
            {
                ProviderOverride = "unknown",
            }
        );

        result.ErrorCode.Should().Be("VALIDATION_FAILED");
        (await h.Db.TtsUsageRecords.CountAsync()).Should().Be(0);
    }

    [Fact]
    public async Task Budget_warnings_fire_once_at_eighty_and_one_hundred_percent()
    {
        Harness h = Build(providerBudgets: [Budget("edge", 10)]);
        ITtsProvider edge = Provider("edge");
        h.ByokProviders.CreateForChannelAsync(Tenant, "edge", Arg.Any<CancellationToken>())
            .Returns(Result.Success(edge));

        (await h.Service.RequestSpeakAsync(Speak("12345678"))).IsSuccess.Should().BeTrue();
        (await h.Service.RequestSpeakAsync(Speak("90"))).IsSuccess.Should().BeTrue();
        (await h.Service.RequestSpeakAsync(Speak("x"))).IsFailure.Should().BeTrue();

        await h
            .Bus.Received(1)
            .PublishAsync(
                Arg.Is<TtsBudgetWarningEvent>(e =>
                    e.Provider == "edge"
                    && e.Share == null
                    && e.ThresholdPercent == 80
                    && e.UsedCharacters == 8
                ),
                Arg.Any<CancellationToken>()
            );
        await h
            .Bus.Received(1)
            .PublishAsync(
                Arg.Is<TtsBudgetWarningEvent>(e =>
                    e.Provider == "edge"
                    && e.Share == null
                    && e.ThresholdPercent == 100
                    && e.UsedCharacters == 10
                ),
                Arg.Any<CancellationToken>()
            );
    }

    private static readonly Guid Tenant = Guid.Parse("019f2a00-0000-7000-8000-000000000001");
    private const string Viewer = "viewer-123";
    private static readonly DateTime T0 = new(2026, 7, 17, 8, 0, 0, DateTimeKind.Utc);

    private sealed class Harness
    {
        public required TtsDispatchService Service { get; init; }
        public required TtsTestDbContext Db { get; init; }
        public required ITtsService Tts { get; init; }
        public required IByokTtsProviderFactory ByokProviders { get; init; }
        public required ISoundClipStore Store { get; init; }
        public required IEventBus Bus { get; init; }
        public required ITtsLexiconService Lexicon { get; init; }
        public required FakeTimeProvider Clock { get; init; }
        public required IChannelNamePronunciationService ChannelNames { get; init; }
        public required ITtsSceneReservation SceneReservation { get; init; }
        public required ITtsConfigService Config { get; init; }
    }

    private static Harness Build(
        bool enabled = true,
        int maxLength = 500,
        string defaultVoice = "default-voice",
        bool censorEnabled = false,
        bool modApprovalRequired = false,
        int? minBitsToTts = null,
        string mode = "self_host",
        string minPermission = "everyone",
        string defaultProvider = "edge",
        IBillingTierService? tiers = null,
        Random? random = null,
        int cooldownSeconds = 0,
        IUsageMeteringService? usage = null,
        ITtsSceneReservation? sceneReservation = null,
        IReadOnlyList<TtsProviderBudgetStatusDto>? providerBudgets = null,
        IReadOnlyList<string>? fallbackProviders = null,
        IRewardService? rewards = null,
        TtsPaidLineLedger? ledger = null,
        bool skipBotMessages = false,
        IApplicationDbContext? linkedChannels = null
    )
    {
        TtsTestDbContext ownDb = TtsTestDbContext.New();
        IApplicationDbContext db = linkedChannels ?? ownDb;

        ITtsConfigService config = Substitute.For<ITtsConfigService>();
        config
            .GetConfigAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(
                Result.Success(
                    new TtsConfigDto(
                        enabled,
                        mode,
                        defaultProvider,
                        defaultVoice,
                        maxLength,
                        minPermission,
                        skipBotMessages,
                        false,
                        censorEnabled,
                        modApprovalRequired,
                        minBitsToTts,
                        true,
                        false,
                        false,
                        null,
                        false,
                        cooldownSeconds,
                        providerBudgets,
                        fallbackProviders
                    )
                )
            );

        ITtsService tts = Substitute.For<ITtsService>();
        tts.SynthesizeAsync(
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<double?>(),
                Arg.Any<double?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(ci =>
                Task.FromResult(new TtsResult([1, 2, 3, 4], 1200, ci.ArgAt<string>(1), "edge"))
            );
        tts.SynthesizeSegmentsAsync(
                Arg.Any<IReadOnlyList<TtsSegment>>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(ci =>
                Task.FromResult(
                    new TtsResult(
                        [9, 8, 7],
                        2400,
                        ci.Arg<IReadOnlyList<TtsSegment>>()[0].VoiceId,
                        "edge"
                    )
                )
            );
        tts.GetAvailableVoicesAsync(Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<TtsVoiceInfo>>([]));

        ISoundClipStore store = Substitute.For<ISoundClipStore>();
        store
            .PutAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<System.IO.Stream>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success("storage-key"));
        store
            .GetPlaybackUrlAsync("storage-key", Arg.Any<CancellationToken>())
            .Returns(Result.Success("https://bot.local/sounds/tts.mp3"));

        IEventBus bus = Substitute.For<IEventBus>();
        IByokTtsProviderFactory byokProviders = Substitute.For<IByokTtsProviderFactory>();
        // The REAL lexicon service over the same context — dispatch tests prove the substitution and its
        // write-invalidated cache end to end, not a mock echoing input.
        IChannelNamePronunciationService channelNames =
            Substitute.For<IChannelNamePronunciationService>();
        channelNames
            .ListAsync(Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<ChannelNamePronunciation>>([]));
        TtsLexiconService lexicon = new(
            db,
            new MemoryCacheService(
                new MemoryCache(new MemoryCacheOptions()),
                NullLogger<MemoryCacheService>.Instance
            ),
            channelNames
        );

        FakeTimeProvider clock = new(new(T0));
        ITtsSceneReservation reservation = sceneReservation ?? new TtsSceneReservation(clock);
        TtsDispatchService service = new(
            tts,
            byokProviders,
            config,
            lexicon,
            new SpokenNameFormatter(),
            new TtsProfanityCensor(),
            store,
            db,
            bus,
            tiers ?? Billing.TestTiers.Unlimited(),
            usage ?? UnmeteredUsage(),
            new TtsChannelSerializer(),
            reservation,
            clock,
            NullLogger<TtsDispatchService>.Instance,
            random,
            rewards,
            ledger
        );
        return new()
        {
            Service = service,
            Db = ownDb,
            Tts = tts,
            ByokProviders = byokProviders,
            Store = store,
            Bus = bus,
            Lexicon = lexicon,
            ChannelNames = channelNames,
            Clock = clock,
            SceneReservation = reservation,
            Config = config,
        };
    }

    private static TtsSpeakRequest Speak(
        string text,
        Guid? streamId = null,
        string standing = "everyone"
    ) =>
        new(
            BroadcasterId: Tenant,
            RequestedByUserId: Guid.Empty,
            RequestedByTwitchUserId: Viewer,
            RequestedByDisplayName: "Viewer",
            Text: text,
            VoiceIdOverride: null,
            BitsAmount: 0,
            CommunityStanding: standing,
            SourceMessageId: null,
            StreamId: streamId
        );

    [Fact]
    public async Task Prepared_audio_is_published_only_at_dispatch_and_still_passes_the_live_gates()
    {
        Harness h = Build();
        int synthesisCount = 0;
        h.Tts.SynthesizeAsync(
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<double?>(),
                Arg.Any<double?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(call =>
                Task.FromResult(
                    new TtsResult([(byte)++synthesisCount], 1200, call.ArgAt<string>(1), "edge")
                )
            );
        List<TtsUtteranceDispatchedEvent> played = [];
        h.Bus.PublishAsync(Arg.Any<TtsUtteranceDispatchedEvent>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                played.Add(call.ArgAt<TtsUtteranceDispatchedEvent>(0));
                return Task.CompletedTask;
            });

        TtsSpeakRequest request = Speak("prepared words");
        TtsPreparation preparation = await h.Service.PrepareSpeakAsync(request);
        Result<TtsPreparedClip?> prepared = await preparation.Clip;

        prepared.IsSuccess.Should().BeTrue(prepared.ErrorMessage);
        prepared.Value.Should().NotBeNull();
        played.Should().BeEmpty();
        (await h.Db.TtsUsageRecords.CountAsync()).Should().Be(0);

        TtsSpeakRequest refused = request with { BitsAmount = 0 };
        Harness gated = Build(minBitsToTts: 10);
        Result<TtsDispatchOutcome> denied = await gated.Service.RequestPreparedSpeakAsync(
            refused,
            prepared.Value
        );
        denied.IsFailure.Should().BeTrue();
        denied.ErrorCode.Should().Be("VALIDATION_FAILED");
        (await gated.Db.TtsUsageRecords.CountAsync()).Should().Be(0);

        Result<TtsDispatchOutcome> dispatched = await h.Service.RequestPreparedSpeakAsync(
            request,
            prepared.Value
        );
        dispatched.IsSuccess.Should().BeTrue(dispatched.ErrorMessage);
        played.Should().ContainSingle();
        played[0].Text.Should().Be("prepared words");
        played[0].DurationMs.Should().Be(prepared.Value!.Audio.DurationMs);
        played[0].AudioUrl.Should().Be("data:audio/mpeg;base64,AQ==");
        synthesisCount.Should().Be(1);
        (await h.Db.TtsUsageRecords.CountAsync()).Should().Be(1);
    }

    [Fact]
    public async Task Prepared_segments_publish_one_clip_with_their_voices_and_breaks()
    {
        Harness h = Build();
        List<TtsUtteranceDispatchedEvent> played = [];
        h.Bus.PublishAsync(Arg.Any<TtsUtteranceDispatchedEvent>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                played.Add(call.ArgAt<TtsUtteranceDispatchedEvent>(0));
                return Task.CompletedTask;
            });
        TtsSpeakRequest request = Speak("unused") with
        {
            Segments = [new("hello", BreakAfterMs: 180), new("world")],
        };

        TtsPreparation preparation = await h.Service.PrepareSpeakAsync(request);
        Result<TtsPreparedClip?> clip = await preparation.Clip;
        clip.IsSuccess.Should().BeTrue(clip.ErrorMessage);
        clip.Value!.Segments.Should().HaveCount(2);
        clip.Value.Segments![0].VoiceId.Should().Be("default-voice");
        clip.Value.Segments![0].BreakAfterMs.Should().Be(180);
        played.Should().BeEmpty();

        Result<TtsDispatchOutcome> outcome = await h.Service.RequestPreparedSpeakAsync(
            request,
            clip.Value
        );
        outcome.IsSuccess.Should().BeTrue(outcome.ErrorMessage);
        played.Should().ContainSingle();
        played[0].Text.Should().Be("hello world");
        played[0].AudioUrl.Should().Be("data:audio/mpeg;base64,CQgH");
        (await h.Db.TtsUsageRecords.CountAsync()).Should().Be(1);
    }

    [Theory]
    [InlineData(false, "you piece of shit")]
    [InlineData(true, "you piece of s***")]
    public async Task Prepared_line_follows_the_censor_setting_the_way_the_direct_path_does(
        bool censor,
        string spoken
    )
    {
        // The command path prepares a clip before it plays it: with the censor off a swear word must reach the
        // synthesizer untouched, with it on the word is masked (S-PROFANITY-OFF-STILL-BLOCKS).
        Harness h = Build(censorEnabled: censor);

        TtsPreparation preparation = await h.Service.PrepareSpeakAsync(Speak("you piece of shit"));
        Result<TtsPreparedClip?> clip = await preparation.Clip;

        clip.IsSuccess.Should().BeTrue(clip.ErrorMessage);
        clip.Value.Should().NotBeNull();
        await h
            .Tts.Received(1)
            .SynthesizeAsync(
                spoken,
                Arg.Any<string>(),
                Arg.Any<double?>(),
                Arg.Any<double?>(),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task Prepared_segments_with_the_censor_off_keep_a_swear_word_raw()
    {
        Harness h = Build(censorEnabled: false);

        TtsPreparation preparation = await h.Service.PrepareSpeakAsync(
            Speak("unused") with
            {
                Segments = [new("Viewer says"), new("this is bullshit")],
            }
        );
        Result<TtsPreparedClip?> clip = await preparation.Clip;

        clip.IsSuccess.Should().BeTrue(clip.ErrorMessage);
        clip.Value!.Segments!.Select(s => s.Text).Should().Equal("Viewer says", "this is bullshit");
    }

    // Every limit unlimited, the way a channel without a monthly TTS total is metered.
    private static IUsageMeteringService UnmeteredUsage()
    {
        IUsageMeteringService usage = Substitute.For<IUsageMeteringService>();
        usage
            .CheckAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<long>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(ci =>
                Result.Success(new QuotaCheckDto(true, ci.ArgAt<string>(1), 0, -1, long.MaxValue))
            );
        usage
            .RecordAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<long>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success());
        return usage;
    }

    private static async Task<EventStoreTestDbContext> NewUsageDbAsync(SqliteConnection connection)
    {
        await connection.OpenAsync();
        EventStoreTestDbContext db = new(
            new DbContextOptionsBuilder<EventStoreTestDbContext>().UseSqlite(connection).Options
        );
        await db.Database.EnsureCreatedAsync();
        return db;
    }

    private static Task<long> MonthlyCharactersAsync(EventStoreTestDbContext db, DateTime month) =>
        db
            .UsageRecords.AsNoTracking()
            .Where(u =>
                u.BroadcasterId == Tenant
                && u.MetricKey == "tts_monthly_characters"
                && u.PeriodStart
                    == new DateTime(month.Year, month.Month, 1, 0, 0, 0, DateTimeKind.Utc)
            )
            .Select(u => u.Quantity)
            .FirstOrDefaultAsync();

    [Fact]
    public async Task The_monthly_TTS_total_refuses_the_line_that_passes_it_and_starts_again_next_month()
    {
        await using SqliteConnection connection = new("DataSource=:memory:");
        await using EventStoreTestDbContext usageDb = await NewUsageDbAsync(connection);
        FakeTimeProvider meterClock = new(new DateTimeOffset(T0));
        UsageMeteringService meter = new(
            usageDb,
            Billing.TestTiers.WithLimit("tts_monthly_characters", 25_000),
            new RecordingEventBus(),
            meterClock,
            Billing.TestConfiguration.Empty()
        );
        (await meter.RecordAsync(Tenant, "tts_monthly_characters", 24_995))
            .IsSuccess.Should()
            .BeTrue();
        Harness h = Build(usage: meter);

        Result<TtsDispatchOutcome> refused = await h.Service.RequestSpeakAsync(
            Speak("hello world")
        );

        refused.IsFailure.Should().BeTrue();
        refused.ErrorCode.Should().Be("QUOTA_EXCEEDED");
        refused
            .ErrorMessage.Should()
            .Be("This channel has used its TTS characters for this month.");
        await h
            .Tts.DidNotReceive()
            .SynthesizeAsync(
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<double?>(),
                Arg.Any<double?>(),
                Arg.Any<CancellationToken>()
            );
        (await h.Db.TtsUsageRecords.CountAsync()).Should().Be(0);
        await h
            .Bus.Received(1)
            .PublishAsync(
                Arg.Is<TtsUtteranceRejectedEvent>(e => e.Reason == "monthly_limit"),
                Arg.Any<CancellationToken>()
            );
        (await MonthlyCharactersAsync(usageDb, T0)).Should().Be(24_995);

        Result<TtsDispatchOutcome> fits = await h.Service.RequestSpeakAsync(Speak("hey"));

        fits.IsSuccess.Should().BeTrue(fits.ErrorMessage);
        (await MonthlyCharactersAsync(usageDb, T0)).Should().Be(24_998);

        meterClock.Advance(TimeSpan.FromDays(31));
        Result<TtsDispatchOutcome> nextMonth = await h.Service.RequestSpeakAsync(
            Speak("hello world")
        );

        nextMonth.IsSuccess.Should().BeTrue(nextMonth.ErrorMessage);
        (await MonthlyCharactersAsync(usageDb, T0.AddDays(31))).Should().Be(11);
    }

    [Fact]
    public async Task A_plan_without_a_monthly_TTS_total_speaks_and_still_counts_the_characters()
    {
        await using SqliteConnection connection = new("DataSource=:memory:");
        await using EventStoreTestDbContext usageDb = await NewUsageDbAsync(connection);
        UsageMeteringService meter = new(
            usageDb,
            Billing.TestTiers.Unlimited(),
            new RecordingEventBus(),
            new FakeTimeProvider(new DateTimeOffset(T0)),
            Billing.TestConfiguration.Empty()
        );
        Harness h = Build(usage: meter);

        Result<TtsDispatchOutcome> spoken = await h.Service.RequestSpeakAsync(Speak("hello world"));

        spoken.IsSuccess.Should().BeTrue(spoken.ErrorMessage);
        (await h.Db.TtsUsageRecords.CountAsync()).Should().Be(1);
        long counted = await usageDb.UsageRecords.Select(r => r.Quantity).SingleAsync();
        counted.Should().Be("hello world".Length);
    }

    private static TtsSpeakRequest SpeakAsViewer(
        string text,
        Guid? streamId = null,
        string standing = "everyone"
    ) => Speak(text, streamId, standing) with { Speaker = TtsSpeaker.Viewer };

    [Fact]
    public async Task RequestSpeakAsync_DisabledChannel_RejectsWithoutSynthOrPlayOrLedger()
    {
        Harness h = Build(enabled: false);

        Result<TtsDispatchOutcome> result = await h.Service.RequestSpeakAsync(Speak("hello"));

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be("FEATURE_DISABLED");
        await h
            .Tts.DidNotReceive()
            .SynthesizeAsync(
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<double?>(),
                Arg.Any<double?>(),
                Arg.Any<CancellationToken>()
            );
        (await h.Db.TtsUsageRecords.CountAsync()).Should().Be(0);
        await h
            .Bus.Received(1)
            .PublishAsync(
                Arg.Is<TtsUtteranceRejectedEvent>(e => e.Reason == "disabled"),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task RequestSpeakAsync_ViewerWordsOverCap_RejectsTooLong()
    {
        Harness h = Build(maxLength: 10);

        Result<TtsDispatchOutcome> result = await h.Service.RequestSpeakAsync(
            SpeakAsViewer("this is definitely longer than ten characters")
        );

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be("VALIDATION_FAILED");
        await h
            .Tts.DidNotReceive()
            .SynthesizeAsync(
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<double?>(),
                Arg.Any<double?>(),
                Arg.Any<CancellationToken>()
            );
        await h
            .Bus.Received(1)
            .PublishAsync(
                Arg.Is<TtsUtteranceRejectedEvent>(e => e.Reason == "too_long"),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task RequestSpeakAsync_TierCharacterCap_ClampsBelowTheStreamerSetting()
    {
        // The plan's tts_max_characters (10) is STRICTER than the streamer's own MaxLength (500) —
        // the tier cap governs (monetization-billing §3.3), so this 40+ char message is rejected.
        Harness h = Build(
            maxLength: 500,
            tiers: Billing.TestTiers.WithLimit("tts_max_characters", 10)
        );

        Result<TtsDispatchOutcome> result = await h.Service.RequestSpeakAsync(
            SpeakAsViewer("this is definitely longer than ten characters")
        );

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be("VALIDATION_FAILED");
        await h
            .Tts.DidNotReceive()
            .SynthesizeAsync(
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<double?>(),
                Arg.Any<double?>(),
                Arg.Any<CancellationToken>()
            );
        await h
            .Bus.Received(1)
            .PublishAsync(
                Arg.Is<TtsUtteranceRejectedEvent>(e => e.Reason == "too_long"),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task RequestSpeakAsync_BotLineOverCap_IsCutAtAWordAndSpokenNotRefused()
    {
        // A command reply such as !telsell repeats the viewer's short argument inside a long template; the
        // bot's own line going over the cap must not refuse the whole command (S-PROFANITY-OFF-STILL-BLOCKS).
        Harness h = Build(maxLength: 20);

        Result<TtsDispatchOutcome> result = await h.Service.RequestSpeakAsync(
            Speak("this is definitely longer than twenty characters")
        );

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        await h
            .Tts.Received(1)
            .SynthesizeAsync(
                "this is definitely",
                Arg.Any<string>(),
                Arg.Any<double?>(),
                Arg.Any<double?>(),
                Arg.Any<CancellationToken>()
            );
        await h
            .Bus.DidNotReceive()
            .PublishAsync(Arg.Any<TtsUtteranceRejectedEvent>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RequestSpeakAsync_Segments_BotSegmentOverCap_IsCutAndTheClipStillPlays()
    {
        Harness h = await BuildWithVoicesAsync(maxLength: 10);

        Result<TtsDispatchOutcome> result = await h.Service.RequestSpeakAsync(
            Speak("x") with
            {
                Segments =
                [
                    new("short", "en-US-GuyNeural"),
                    new("this one is far too long", "en-US-AriaNeural"),
                ],
            }
        );

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        SentSegments(h).Select(s => s.Text).Should().Equal("short", "this one");
    }

    [Fact]
    public async Task A_line_paid_in_money_is_spoken_below_the_minimum_bits()
    {
        Harness h = Build(minBitsToTts: 100);

        Result<TtsDispatchOutcome> paid = await h.Service.RequestSpeakAsync(
            Speak("hello") with
            {
                BitsAmount = 40,
                PaidInMoney = true,
            }
        );

        paid.IsSuccess.Should().BeTrue(paid.ErrorMessage);
        paid.Value.Disposition.Should().Be(TtsDispatchDisposition.Dispatched);
    }

    [Fact]
    public async Task RequestSpeakAsync_BitsGate_RejectsBelowAndSpeaksAtOrAbove()
    {
        Harness h = Build(minBitsToTts: 100);

        // 40 bits < the 100-bit gate: rejected, nothing synthesized.
        Result<TtsDispatchOutcome> below = await h.Service.RequestSpeakAsync(
            Speak("hello") with
            {
                BitsAmount = 40,
            }
        );
        below.IsFailure.Should().BeTrue();
        below.ErrorCode.Should().Be("VALIDATION_FAILED");
        await h
            .Tts.DidNotReceive()
            .SynthesizeAsync(
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<double?>(),
                Arg.Any<double?>(),
                Arg.Any<CancellationToken>()
            );
        await h
            .Bus.Received(1)
            .PublishAsync(
                Arg.Is<TtsUtteranceRejectedEvent>(e => e.Reason == "bits_gate"),
                Arg.Any<CancellationToken>()
            );

        // Exactly at the gate: speaks.
        Result<TtsDispatchOutcome> at = await h.Service.RequestSpeakAsync(
            Speak("hello") with
            {
                BitsAmount = 100,
            }
        );
        at.IsSuccess.Should().BeTrue();
        at.Value.Disposition.Should().Be(TtsDispatchDisposition.Dispatched);
    }

    [Fact]
    public async Task RequestSpeakAsync_Cooldown_RejectsSecondViewerSpeakInsideWindow()
    {
        Harness h = Build(cooldownSeconds: 30);

        Result<TtsDispatchOutcome> first = await h.Service.RequestSpeakAsync(SpeakAsViewer("one"));
        first.IsSuccess.Should().BeTrue();

        h.Clock.Advance(TimeSpan.FromSeconds(10));
        Result<TtsDispatchOutcome> second = await h.Service.RequestSpeakAsync(SpeakAsViewer("two"));

        second.IsFailure.Should().BeTrue();
        second.ErrorCode.Should().Be("RATE_LIMITED");
        (await h.Db.TtsUsageRecords.CountAsync()).Should().Be(1);
        await h
            .Tts.Received(1)
            .SynthesizeAsync(
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<double?>(),
                Arg.Any<double?>(),
                Arg.Any<CancellationToken>()
            );
        await h
            .Bus.Received(1)
            .PublishAsync(
                Arg.Is<TtsUtteranceRejectedEvent>(e =>
                    e.Reason == "cooldown" && e.RequestedByTwitchUserId == Viewer
                ),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task RequestSpeakAsync_Cooldown_AllowsAgainOnceWindowPassed()
    {
        Harness h = Build(cooldownSeconds: 30);
        (await h.Service.RequestSpeakAsync(SpeakAsViewer("one"))).IsSuccess.Should().BeTrue();

        h.Clock.Advance(TimeSpan.FromSeconds(31));
        Result<TtsDispatchOutcome> again = await h.Service.RequestSpeakAsync(SpeakAsViewer("two"));

        again.IsSuccess.Should().BeTrue();
        (await h.Db.TtsUsageRecords.CountAsync()).Should().Be(2);
    }

    [Fact]
    public async Task A_kick_viewer_with_the_same_id_is_not_held_by_the_twitch_viewers_cooldown()
    {
        Harness h = Build(cooldownSeconds: 30);
        await h.Service.RequestSpeakAsync(SpeakAsViewer("from twitch"));

        Result<TtsDispatchOutcome> kick = await h.Service.RequestSpeakAsync(
            SpeakAsViewer("from kick") with
            {
                RequesterPlatform = AuthEnums.Platform.Kick,
            }
        );
        Result<TtsDispatchOutcome> twitchAgain = await h.Service.RequestSpeakAsync(
            SpeakAsViewer("twitch again")
        );

        twitchAgain.ErrorCode.Should().Be("RATE_LIMITED");
        kick.IsSuccess.Should().BeTrue(kick.ErrorMessage);
    }

    [Fact]
    public async Task A_kick_viewer_with_the_same_id_does_not_speak_in_the_twitch_viewers_voice()
    {
        Harness h = Build(defaultVoice: "channel-voice");
        h.Db.UserTtsVoices.Add(
            new()
            {
                BroadcasterId = Tenant,
                UserId = Viewer,
                VoiceId = "twitch-viewer-voice",
            }
        );
        await h.Db.SaveChangesAsync();

        Result<TtsDispatchOutcome> twitch = await h.Service.RequestSpeakAsync(
            SpeakAsViewer("from twitch")
        );
        Result<TtsDispatchOutcome> kick = await h.Service.RequestSpeakAsync(
            SpeakAsViewer("from kick") with
            {
                RequesterPlatform = AuthEnums.Platform.Kick,
            }
        );

        twitch.Value.VoiceId.Should().Be("twitch-viewer-voice");
        kick.Value.VoiceId.Should().Be("channel-voice");
    }

    [Fact]
    public async Task RequestSpeakAsync_Cooldown_IsPerUser()
    {
        Harness h = Build(cooldownSeconds: 30);
        (await h.Service.RequestSpeakAsync(SpeakAsViewer("one"))).IsSuccess.Should().BeTrue();

        Result<TtsDispatchOutcome> other = await h.Service.RequestSpeakAsync(
            SpeakAsViewer("two") with
            {
                RequestedByTwitchUserId = "someone-else",
            }
        );

        other.IsSuccess.Should().BeTrue();
        (await h.Db.TtsUsageRecords.CountAsync()).Should().Be(2);
    }

    [Fact]
    public async Task RequestSpeakAsync_Cooldown_AlreadyPaidSpeaksInsideWindow()
    {
        Harness h = Build(cooldownSeconds: 30);
        (await h.Service.RequestSpeakAsync(SpeakAsViewer("one"))).IsSuccess.Should().BeTrue();

        Result<TtsDispatchOutcome> paid = await h.Service.RequestSpeakAsync(
            SpeakAsViewer("two") with
            {
                AlreadyPaid = true,
            }
        );

        paid.IsSuccess.Should().BeTrue();
        (await h.Db.TtsUsageRecords.CountAsync()).Should().Be(2);
    }

    [Fact]
    public async Task A_paid_redemption_speaks_on_a_channel_whose_chat_tts_needs_bits()
    {
        Harness h = Build(minBitsToTts: 100);

        Result<TtsDispatchOutcome> paid = await h.Service.RequestSpeakAsync(
            SpeakAsViewer("read my reward") with
            {
                AlreadyPaid = true,
            }
        );

        paid.IsSuccess.Should().BeTrue();
        (await h.Db.TtsUsageRecords.CountAsync()).Should().Be(1);
    }

    [Fact]
    public async Task A_paid_redemption_speaks_on_a_channel_whose_chat_tts_is_for_moderators_only()
    {
        Harness h = Build(minPermission: "moderators");

        Result<TtsDispatchOutcome> paid = await h.Service.RequestSpeakAsync(
            SpeakAsViewer("read my reward") with
            {
                AlreadyPaid = true,
            }
        );

        paid.IsSuccess.Should().BeTrue();
        (await h.Db.TtsUsageRecords.CountAsync()).Should().Be(1);
    }

    private static TtsSpeakRequest PaidRedemption(string text) =>
        SpeakAsViewer(text) with
        {
            AlreadyPaid = true,
            Source = new TtsRequestSource("reward-1", "redemption-1"),
        };

    private static IRewardService RefundableRewards()
    {
        IRewardService rewards = Substitute.For<IRewardService>();
        rewards
            .SetRedemptionStatusAsync(
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success());
        return rewards;
    }

    [Fact]
    public async Task A_paid_redemption_the_dispatcher_refuses_is_refunded_once()
    {
        IRewardService rewards = RefundableRewards();
        Harness h = Build(enabled: false, rewards: rewards);

        Result<TtsDispatchOutcome> result = await h.Service.RequestSpeakAsync(
            PaidRedemption("read my reward")
        );

        result.ErrorCode.Should().Be("FEATURE_DISABLED");
        await rewards
            .Received(1)
            .SetRedemptionStatusAsync(
                Tenant.ToString(),
                "redemption-1",
                "CANCELED",
                "reward-1",
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task A_paid_redemption_that_is_played_is_not_refunded()
    {
        IRewardService rewards = RefundableRewards();
        Harness h = Build(rewards: rewards);

        Result<TtsDispatchOutcome> result = await h.Service.RequestSpeakAsync(
            PaidRedemption("read my reward")
        );

        result.IsSuccess.Should().BeTrue();
        await rewards
            .DidNotReceiveWithAnyArgs()
            .SetRedemptionStatusAsync(default!, default!, default!);
    }

    [Fact]
    public async Task A_refused_request_with_no_source_refunds_nothing()
    {
        IRewardService rewards = RefundableRewards();
        Harness h = Build(enabled: false, rewards: rewards);

        Result<TtsDispatchOutcome> result = await h.Service.RequestSpeakAsync(
            SpeakAsViewer("chat line")
        );

        result.IsFailure.Should().BeTrue();
        await rewards
            .DidNotReceiveWithAnyArgs()
            .SetRedemptionStatusAsync(default!, default!, default!);
    }

    [Fact]
    public async Task A_failing_refund_does_not_change_the_refusal_the_caller_sees()
    {
        IRewardService rewards = Substitute.For<IRewardService>();
        rewards
            .SetRedemptionStatusAsync(
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Failure("Helix is down", "UPSTREAM"));
        Harness h = Build(enabled: false, rewards: rewards);

        Result<TtsDispatchOutcome> result = await h.Service.RequestSpeakAsync(
            PaidRedemption("read my reward")
        );

        result.ErrorCode.Should().Be("FEATURE_DISABLED");
    }

    [Fact]
    public async Task A_paid_redemption_the_dispatcher_refuses_is_refunded_once_on_the_prepared_path()
    {
        IRewardService rewards = RefundableRewards();
        Harness h = Build(enabled: false, rewards: rewards);

        Result<TtsDispatchOutcome> result = await h.Service.RequestPreparedSpeakAsync(
            PaidRedemption("read my reward"),
            null
        );

        result.IsFailure.Should().BeTrue();
        await rewards
            .Received(1)
            .SetRedemptionStatusAsync(
                Tenant.ToString(),
                "redemption-1",
                "CANCELED",
                "reward-1",
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task A_paid_redemption_held_for_approval_is_not_refunded_yet()
    {
        IRewardService rewards = RefundableRewards();
        Harness h = Build(modApprovalRequired: true, rewards: rewards);

        Result<TtsDispatchOutcome> result = await h.Service.RequestSpeakAsync(
            PaidRedemption("read my reward")
        );

        result.Value.Disposition.Should().Be(TtsDispatchDisposition.Queued);
        await rewards
            .DidNotReceiveWithAnyArgs()
            .SetRedemptionStatusAsync(default!, default!, default!);
    }

    [Fact]
    public async Task A_paid_redemption_stays_silent_when_tts_is_off()
    {
        Harness h = Build(enabled: false);

        Result<TtsDispatchOutcome> paid = await h.Service.RequestSpeakAsync(
            SpeakAsViewer("read my reward") with
            {
                AlreadyPaid = true,
            }
        );

        paid.ErrorCode.Should().Be("FEATURE_DISABLED");
        (await h.Db.TtsUsageRecords.CountAsync()).Should().Be(0);
    }

    [Fact]
    public async Task RequestSpeakAsync_Cooldown_BotSpeakerIsNotThrottled()
    {
        Harness h = Build(cooldownSeconds: 30);
        (await h.Service.RequestSpeakAsync(Speak("one"))).IsSuccess.Should().BeTrue();

        Result<TtsDispatchOutcome> second = await h.Service.RequestSpeakAsync(Speak("two"));

        second.IsSuccess.Should().BeTrue();
        (await h.Db.TtsUsageRecords.CountAsync()).Should().Be(2);
    }

    [Fact]
    public async Task RequestSpeakAsync_CooldownZero_NeverThrottles()
    {
        Harness h = Build(cooldownSeconds: 0);
        (await h.Service.RequestSpeakAsync(SpeakAsViewer("one"))).IsSuccess.Should().BeTrue();

        Result<TtsDispatchOutcome> second = await h.Service.RequestSpeakAsync(SpeakAsViewer("two"));

        second.IsSuccess.Should().BeTrue();
        (await h.Db.TtsUsageRecords.CountAsync()).Should().Be(2);
    }

    [Fact]
    public async Task RequestSpeakAsync_Enabled_Synthesizes_Stores_Pushes_Records_Publishes()
    {
        Harness h = Build();
        Guid liveStream = Guid.Parse("019f2a00-5555-7000-8000-000000000042");

        Result<TtsDispatchOutcome> result = await h.Service.RequestSpeakAsync(
            Speak("  hello world  ", streamId: liveStream)
        );

        result.IsSuccess.Should().BeTrue();
        result.Value.Disposition.Should().Be(TtsDispatchDisposition.Dispatched);
        result.Value.PlaybackUrl.Should().Be("data:audio/mpeg;base64,AQIDBA==");
        result.Value.CharacterCount.Should().Be("hello world".Length); // trimmed

        // Synthesized with the channel default voice.
        await h
            .Tts.Received(1)
            .SynthesizeAsync(
                "hello world",
                "default-voice",
                Arg.Any<double?>(),
                Arg.Any<double?>(),
                Arg.Any<CancellationToken>()
            );

        // A truthful usage-ledger row, stamped with when/during-what it played.
        TtsUsageRecord usage = await h.Db.TtsUsageRecords.SingleAsync();
        usage.BroadcasterId.Should().Be(Tenant);
        usage.UserId.Should().Be(Viewer);
        usage.CharacterCount.Should().Be("hello world".Length);
        usage.Provider.Should().Be("edge");
        usage.VoiceId.Should().Be("default-voice");
        usage.Text.Should().Be("hello world", "the ledger keeps what was actually spoken");
        usage.WasCensored.Should().BeFalse();
        usage.WasModApproved.Should().BeNull("no moderator was involved on the direct path");
        usage.StreamId.Should().Be(liveStream);
        usage.OccurredAt.Should().Be(T0);

        // The audio itself rides the dispatched event as a data: URI (not the generic/unqueued overlay sound
        // bus) so the dedicated TTS widget can queue and play utterances strictly in order. A URL-based swap
        // was tried and reverted live (2026-08-27): GetPlaybackUrlAsync escapes the storage key's '/' as %2F,
        // and ASP.NET's routing never decodes %2F back for the stream/{*storageKey} catch-all, so playback
        // 404'd on every utterance. Fix that bug on its own terms before trying URLs again.
        await h
            .Bus.Received(1)
            .PublishAsync(
                Arg.Is<TtsUtteranceDispatchedEvent>(e =>
                    e.VoiceId == "default-voice"
                    && e.CharacterCount == "hello world".Length
                    && e.UsageRecordId == usage.Id
                    && e.AudioUrl == "data:audio/mpeg;base64,AQIDBA=="
                ),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task RequestSpeakAsync_PerViewerVoice_WinsOverChannelDefault()
    {
        Harness h = Build(defaultVoice: "default-voice");
        h.Db.UserTtsVoices.Add(
            new()
            {
                BroadcasterId = Tenant,
                UserId = Viewer,
                VoiceId = "viewer-chosen-voice",
            }
        );
        await h.Db.SaveChangesAsync();

        Result<TtsDispatchOutcome> result = await h.Service.RequestSpeakAsync(SpeakAsViewer("hi"));

        result.IsSuccess.Should().BeTrue();
        result.Value.VoiceId.Should().Be("viewer-chosen-voice");
        await h
            .Tts.Received(1)
            .SynthesizeAsync(
                "hi",
                "viewer-chosen-voice",
                Arg.Any<double?>(),
                Arg.Any<double?>(),
                Arg.Any<CancellationToken>()
            );
    }

    private static TtsVoice CatalogueVoice(string id, string locale, string provider = "edge") =>
        new()
        {
            Id = id,
            Name = id,
            DisplayName = id,
            Locale = locale,
            Gender = "Female",
            Provider = provider,
        };

    [Fact]
    public async Task RequestSpeakAsync_ViewerWithNoVoice_GetsAnEnglishVoice_ThatIsSaved_AndKeptForTheNextLine()
    {
        Harness h = Build(defaultVoice: "default-voice");
        h.Db.TtsVoices.AddRange(
            CatalogueVoice("en-GB-SoniaNeural", "en-GB"),
            CatalogueVoice("de-DE-KatjaNeural", "de-DE"),
            CatalogueVoice("nl-NL-ColetteNeural", "nl-NL"),
            CatalogueVoice("en-US-AriaNeural", "en-US", provider: "azure")
        );
        await h.Db.SaveChangesAsync();

        Result<TtsDispatchOutcome> first = await h.Service.RequestSpeakAsync(SpeakAsViewer("one"));

        first.IsSuccess.Should().BeTrue(first.ErrorMessage);
        first.Value.VoiceId.Should().Be("en-GB-SoniaNeural");
        List<UserTtsVoice> saved = await h.Db.UserTtsVoices.ToListAsync();
        saved.Should().ContainSingle();
        saved[0].BroadcasterId.Should().Be(Tenant);
        saved[0].UserId.Should().Be(Viewer);
        saved[0].VoiceId.Should().Be("en-GB-SoniaNeural");

        h.Db.TtsVoices.Add(CatalogueVoice("en-AU-NatashaNeural", "en-AU"));
        await h.Db.SaveChangesAsync();
        for (int i = 0; i < 5; i++)
        {
            Result<TtsDispatchOutcome> again = await h.Service.RequestSpeakAsync(
                SpeakAsViewer("more")
            );
            again.Value.VoiceId.Should().Be("en-GB-SoniaNeural");
        }
        (await h.Db.UserTtsVoices.CountAsync()).Should().Be(1);
    }

    [Fact]
    public async Task RequestSpeakAsync_ViewerWithNoVoice_AndNoEnglishVoiceInTheCatalogue_UsesTheChannelDefault_AndSavesNothing()
    {
        Harness h = Build(defaultVoice: "default-voice");
        h.Db.TtsVoices.Add(CatalogueVoice("de-DE-KatjaNeural", "de-DE"));
        await h.Db.SaveChangesAsync();

        Result<TtsDispatchOutcome> result = await h.Service.RequestSpeakAsync(SpeakAsViewer("hi"));

        result.Value.VoiceId.Should().Be("default-voice");
        (await h.Db.UserTtsVoices.CountAsync()).Should().Be(0);
    }

    [Fact]
    public async Task RequestSpeakAsync_AssignmentSwitchedOff_UsesTheChannelDefault_AndSavesNothing()
    {
        Harness h = Build(defaultVoice: "default-voice");
        h.Db.TtsVoices.Add(CatalogueVoice("en-GB-SoniaNeural", "en-GB"));
        await h.Db.SaveChangesAsync();

        Result<TtsDispatchOutcome> result = await h.Service.RequestSpeakAsync(
            SpeakAsViewer("hi") with
            {
                AssignVoiceIfMissing = false,
            }
        );

        result.Value.VoiceId.Should().Be("default-voice");
        (await h.Db.UserTtsVoices.CountAsync()).Should().Be(0);
    }

    [Fact]
    public async Task RequestSpeakAsync_RequestNamingNoViewer_UsesTheChannelDefault_AndSavesNothing()
    {
        Harness h = Build(defaultVoice: "default-voice");
        h.Db.TtsVoices.Add(CatalogueVoice("en-GB-SoniaNeural", "en-GB"));
        await h.Db.SaveChangesAsync();

        Result<TtsDispatchOutcome> result = await h.Service.RequestSpeakAsync(
            SpeakAsViewer("hi") with
            {
                RequestedByTwitchUserId = string.Empty,
            }
        );

        result.Value.VoiceId.Should().Be("default-voice");
        (await h.Db.UserTtsVoices.CountAsync()).Should().Be(0);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task RequestSpeakAsync_ASlur_IsNeverSpoken_WhateverTheCensorSetting(bool censor)
    {
        Harness h = Build(censorEnabled: censor);

        Result<TtsDispatchOutcome> whole = await h.Service.RequestSpeakAsync(Speak("hi n1gger"));
        Result<TtsDispatchOutcome> inPieces = await h.Service.RequestSpeakAsync(
            Speak("hi") with
            {
                Segments = [new("nig"), new("ger")],
            }
        );

        whole.IsFailure.Should().BeTrue();
        inPieces.IsFailure.Should().BeTrue();
        await h
            .Bus.Received(2)
            .PublishAsync(
                Arg.Is<TtsUtteranceRejectedEvent>(e => e.Reason == "bannable_speech"),
                Arg.Any<CancellationToken>()
            );
        (await h.Db.TtsUsageRecords.AnyAsync()).Should().BeFalse();
    }

    [Fact]
    public async Task RequestSpeakAsync_ASlurWithTheCensorOff_IsRefusedWithAReasonTheCallerCanShow()
    {
        // Only a slur or a call to die is refused with the censor off; a swear word is not (next test).
        // The refusal names its cause so the command path can tell the viewer, never a silent drop.
        Harness h = Build(censorEnabled: false);

        Result<TtsDispatchOutcome> result = await h.Service.RequestSpeakAsync(Speak("hi n1gger"));

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be("VALIDATION_FAILED");
        result.ErrorMessage.Should().Contain("can get the channel banned");
        TtsPreparation preparation = await h.Service.PrepareSpeakAsync(Speak("hi n1gger"));
        preparation.Should().Be(TtsPreparation.Skipped);
        await h
            .Tts.DidNotReceive()
            .SynthesizeAsync(
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<double?>(),
                Arg.Any<double?>(),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task RequestSpeakAsync_ASwearWordWithTheCensorOff_IsSpokenRaw_NotRefused()
    {
        Harness h = Build(censorEnabled: false);

        Result<TtsDispatchOutcome> result = await h.Service.RequestSpeakAsync(
            Speak("you piece of shit")
        );

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        await h
            .Tts.Received(1)
            .SynthesizeAsync(
                "you piece of shit",
                Arg.Any<string>(),
                Arg.Any<double?>(),
                Arg.Any<double?>(),
                Arg.Any<CancellationToken>()
            );
        await h
            .Bus.DidNotReceive()
            .PublishAsync(Arg.Any<TtsUtteranceRejectedEvent>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RequestSpeakAsync_CensorEnabled_SynthesizesMaskedText()
    {
        Harness h = Build(censorEnabled: true);

        Result<TtsDispatchOutcome> result = await h.Service.RequestSpeakAsync(
            Speak("you piece of shit")
        );

        result.IsSuccess.Should().BeTrue();
        // The mild swear is masked BEFORE synthesis — the provider (and thus the overlay) never gets the raw word.
        await h
            .Tts.Received(1)
            .SynthesizeAsync(
                "you piece of s***",
                "default-voice",
                Arg.Any<double?>(),
                Arg.Any<double?>(),
                Arg.Any<CancellationToken>()
            );
        await h
            .Bus.Received(1)
            .PublishAsync(
                Arg.Is<TtsUtteranceDispatchedEvent>(e => e.Text == "you piece of s***"),
                Arg.Any<CancellationToken>()
            );
        (await h.Db.TtsUsageRecords.SingleAsync())
            .WasCensored.Should()
            .BeTrue("the ledger records that the censor altered the spoken text");
    }

    [Fact]
    public async Task RequestSpeakAsync_CensorDisabled_SpeaksRawText()
    {
        Harness h = Build(censorEnabled: false);

        Result<TtsDispatchOutcome> result = await h.Service.RequestSpeakAsync(
            Speak("this is crap")
        );

        result.IsSuccess.Should().BeTrue();
        await h
            .Tts.Received(1)
            .SynthesizeAsync(
                "this is crap",
                "default-voice",
                Arg.Any<double?>(),
                Arg.Any<double?>(),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task RequestSpeakAsync_ModApprovalRequired_QueuesInsteadOfPlaying()
    {
        Harness h = Build(modApprovalRequired: true);

        Result<TtsDispatchOutcome> result = await h.Service.RequestSpeakAsync(Speak("hello there"));

        result.IsSuccess.Should().BeTrue();
        result.Value.Disposition.Should().Be(TtsDispatchDisposition.Queued);

        // Nothing is spoken, played, or ledgered while it waits for a moderator.
        await h
            .Tts.DidNotReceive()
            .SynthesizeAsync(
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<double?>(),
                Arg.Any<double?>(),
                Arg.Any<CancellationToken>()
            );
        (await h.Db.TtsUsageRecords.CountAsync()).Should().Be(0);

        TtsApprovalQueueEntry entry = await h.Db.TtsApprovalQueueEntries.SingleAsync();
        entry.BroadcasterId.Should().Be(Tenant);
        entry.Status.Should().Be("pending");
        entry.OriginalText.Should().Be("hello there");
        entry.RequestedByTwitchUserId.Should().Be(Viewer);
        entry.ExpiresAt.Should().BeAfter(entry.CreatedAt);

        await h
            .Bus.Received(1)
            .PublishAsync(
                Arg.Is<TtsUtteranceQueuedEvent>(e =>
                    e.QueueEntryId == entry.Id && e.OriginalText == "hello there"
                ),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task RequestSpeakAsync_ModApprovalWithCensor_StoresBothTexts()
    {
        Harness h = Build(modApprovalRequired: true, censorEnabled: true);

        await h.Service.RequestSpeakAsync(Speak("this is crap"));

        TtsApprovalQueueEntry entry = await h.Db.TtsApprovalQueueEntries.SingleAsync();
        entry.OriginalText.Should().Be("this is crap");
        entry.CensoredText.Should().Be("this is c***");
        entry.WasCensored.Should().BeTrue();
    }

    [Fact]
    public async Task ApproveAsync_SynthesizesCensoredText_PlaysAndMarksApproved()
    {
        Harness h = Build();
        Guid reviewer = Guid.Parse("019f2a00-3333-7000-8000-000000000009");
        Guid liveStream = Guid.Parse("019f2a00-5555-7000-8000-000000000043");
        TtsApprovalQueueEntry entry = SeedPending(
            h,
            original: "raw message",
            censored: "raw m*****e",
            voice: "queued-voice",
            streamId: liveStream
        );

        Result result = await h.Service.ApproveAsync(Tenant, entry.Id, reviewer);

        result.IsSuccess.Should().BeTrue();
        // The censored text (what the moderator reviewed) is what gets synthesized + played.
        await h
            .Tts.Received(1)
            .SynthesizeAsync(
                "raw m*****e",
                "queued-voice",
                Arg.Any<double?>(),
                Arg.Any<double?>(),
                Arg.Any<CancellationToken>()
            );

        // The ledger row carries the approval provenance from the queue entry.
        TtsUsageRecord usage = await h.Db.TtsUsageRecords.SingleAsync();
        usage.WasModApproved.Should().BeTrue("a moderator released this utterance");
        usage.WasCensored.Should().BeTrue();
        usage.StreamId.Should().Be(liveStream);
        usage.OccurredAt.Should().Be(T0);

        TtsApprovalQueueEntry updated = await h.Db.TtsApprovalQueueEntries.SingleAsync();
        updated.Status.Should().Be("approved");
        updated.ReviewedByUserId.Should().Be(reviewer);
        updated.ReviewedAt.Should().NotBeNull();

        await h
            .Bus.Received(1)
            .PublishAsync(
                Arg.Is<TtsUtteranceReviewedEvent>(e =>
                    e.QueueEntryId == entry.Id && e.Decision == "approved"
                ),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task ApproveAsync_NoPendingEntry_ReturnsNotFound()
    {
        Harness h = Build();

        Result result = await h.Service.ApproveAsync(Tenant, Guid.NewGuid(), Guid.NewGuid());

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be("NOT_FOUND");
    }

    [Fact]
    public async Task RejectAsync_MarksRejected_WithoutSynthOrPlay()
    {
        Harness h = Build();
        Guid reviewer = Guid.Parse("019f2a00-3333-7000-8000-00000000000a");
        TtsApprovalQueueEntry entry = SeedPending(h, original: "nope", censored: null, voice: "v");

        Result result = await h.Service.RejectAsync(Tenant, entry.Id, reviewer);

        result.IsSuccess.Should().BeTrue();
        await h
            .Tts.DidNotReceive()
            .SynthesizeAsync(
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<double?>(),
                Arg.Any<double?>(),
                Arg.Any<CancellationToken>()
            );

        TtsApprovalQueueEntry updated = await h.Db.TtsApprovalQueueEntries.SingleAsync();
        updated.Status.Should().Be("rejected");
        updated.ReviewedByUserId.Should().Be(reviewer);
        await h
            .Bus.Received(1)
            .PublishAsync(
                Arg.Is<TtsUtteranceReviewedEvent>(e =>
                    e.QueueEntryId == entry.Id && e.Decision == "rejected"
                ),
                Arg.Any<CancellationToken>()
            );
    }

    private static async Task AssertRefundedOnceAsync(IRewardService rewards, int times)
    {
        await rewards
            .Received(times)
            .SetRedemptionStatusAsync(
                Tenant.ToString(),
                "redemption-1",
                "CANCELED",
                "reward-1",
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task A_paid_line_held_for_approval_keeps_its_redemption_and_is_refunded_once_when_rejected()
    {
        IRewardService rewards = RefundableRewards();
        Harness harness = Build(modApprovalRequired: true, rewards: rewards);
        await harness.Service.RequestSpeakAsync(PaidRedemption("read my reward"));

        TtsApprovalQueueEntry held = await harness.Db.TtsApprovalQueueEntries.SingleAsync();
        held.RewardId.Should().Be("reward-1");
        held.RedemptionId.Should().Be("redemption-1");
        await AssertRefundedOnceAsync(rewards, 0);

        Result rejected = await harness.Service.RejectAsync(Tenant, held.Id, Guid.NewGuid());

        rejected.IsSuccess.Should().BeTrue();
        await AssertRefundedOnceAsync(rewards, 1);
    }

    [Fact]
    public async Task A_paid_line_a_moderator_approves_is_not_refunded()
    {
        IRewardService rewards = RefundableRewards();
        Harness harness = Build(modApprovalRequired: true, rewards: rewards);
        await harness.Service.RequestSpeakAsync(PaidRedemption("read my reward"));
        TtsApprovalQueueEntry held = await harness.Db.TtsApprovalQueueEntries.SingleAsync();

        Result approved = await harness.Service.ApproveAsync(Tenant, held.Id, Guid.NewGuid());

        approved.IsSuccess.Should().BeTrue();
        await AssertRefundedOnceAsync(rewards, 0);
    }

    [Fact]
    public async Task A_chat_line_held_for_approval_carries_no_redemption_and_a_rejection_refunds_nothing()
    {
        IRewardService rewards = RefundableRewards();
        Harness harness = Build(modApprovalRequired: true, rewards: rewards);
        await harness.Service.RequestSpeakAsync(Speak("hello there"));
        TtsApprovalQueueEntry held = await harness.Db.TtsApprovalQueueEntries.SingleAsync();

        await harness.Service.RejectAsync(Tenant, held.Id, Guid.NewGuid());

        held.RedemptionId.Should().BeNull();
        await AssertRefundedOnceAsync(rewards, 0);
    }

    [Fact]
    public async Task A_pipeline_step_refusal_is_left_to_the_run_so_the_viewer_is_refunded_and_answered_once()
    {
        IRewardService rewards = RefundableRewards();
        Harness harness = Build(enabled: false, rewards: rewards);

        Result<TtsDispatchOutcome> result = await harness.Service.RequestSpeakAsync(
            PaidRedemption("read my reward") with
            {
                Source = new TtsRequestSource("reward-1", "redemption-1", RefundsOnRefusal: false),
            }
        );

        result.ErrorCode.Should().Be("FEATURE_DISABLED");
        await AssertRefundedOnceAsync(rewards, 0);
    }

    [Fact]
    public async Task A_cleared_queue_refunds_exactly_the_paid_lines_the_page_did_not_play()
    {
        IRewardService rewards = RefundableRewards();
        TtsPaidLineLedger ledger = new();
        Harness harness = Build(rewards: rewards, ledger: ledger);
        TtsPlaybackReports reports = new(ledger, harness.Clock);
        TtsClearedQueueRefund clearing = new(
            ledger,
            reports,
            rewards,
            NullLogger<TtsClearedQueueRefund>.Instance
        );
        await harness.Service.RequestSpeakAsync(PaidRedemption("this one is heard"));
        await harness.Service.RequestSpeakAsync(
            PaidRedemption("this one waits") with
            {
                Source = new TtsRequestSource("reward-1", "redemption-2"),
            }
        );
        List<int> lineIds = await harness
            .Db.TtsUsageRecords.OrderBy(record => record.Id)
            .Select(record => record.Id)
            .ToListAsync();

        bool mayPlay = reports.LineStarted(Tenant, lineIds[0]);
        TtsQueueClear clear = clearing.Begin(Tenant);
        reports.QueueCleared(Tenant, clear.Id, [lineIds[1]]);
        int first = await clearing.FinishAsync(clear, pageIsOpen: true);
        int second = await clearing.FinishAsync(clearing.Begin(Tenant), pageIsOpen: true);

        mayPlay.Should().BeTrue();
        first.Should().Be(1);
        second.Should().Be(0, "a line is refunded once");
        await AssertRefundedOnceAsync(rewards, 0);
        await rewards
            .Received(1)
            .SetRedemptionStatusAsync(
                Tenant.ToString(),
                "redemption-2",
                "CANCELED",
                "reward-1",
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task A_page_that_never_answers_a_clear_costs_no_points_and_may_not_play_the_line_later()
    {
        IRewardService rewards = RefundableRewards();
        TtsPaidLineLedger ledger = new();
        Harness harness = Build(rewards: rewards, ledger: ledger);
        TtsPlaybackReports reports = new(ledger, harness.Clock);
        TtsClearedQueueRefund clearing = new(
            ledger,
            reports,
            rewards,
            NullLogger<TtsClearedQueueRefund>.Instance
        );
        await harness.Service.RequestSpeakAsync(PaidRedemption("read my reward"));
        int lineId = (await harness.Db.TtsUsageRecords.SingleAsync()).Id;

        TtsQueueClear clear = clearing.Begin(Tenant);
        Task<int> finishing = clearing.FinishAsync(clear, pageIsOpen: true);
        await AssertRefundedOnceAsync(rewards, 0);
        harness.Clock.Advance(TtsPlaybackReports.AnswerTimeout);
        int refunded = await finishing;
        reports.QueueCleared(Tenant, clear.Id, [lineId]);

        refunded.Should().Be(1);
        reports.LineStarted(Tenant, lineId).Should().BeFalse("its points were given back");
        await AssertRefundedOnceAsync(rewards, 1);
    }

    [Fact]
    public async Task GetPendingQueueAsync_ReturnsOnlyPending_NewestFirst()
    {
        Harness h = Build();
        DateTime baseTime = new(2026, 7, 12, 0, 0, 0, DateTimeKind.Utc);
        TtsApprovalQueueEntry older = SeedPending(h, "older", null, "v", createdAt: baseTime);
        TtsApprovalQueueEntry newer = SeedPending(
            h,
            "newer",
            null,
            "v",
            createdAt: baseTime.AddMinutes(5)
        );
        TtsApprovalQueueEntry approved = SeedPending(h, "already-approved", null, "v");
        approved.Status = "approved";
        await h.Db.SaveChangesAsync();

        Result<PagedList<TtsQueueEntryDto>> result = await h.Service.GetPendingQueueAsync(
            Tenant,
            1,
            25
        );

        result.IsSuccess.Should().BeTrue();
        result.Value.TotalCount.Should().Be(2); // the approved one is excluded
        result.Value.Items.Select(i => i.OriginalText).Should().ContainInOrder("newer", "older"); // newest-first
        result.Value.Items[0].Id.Should().Be(newer.Id);
    }

    [Fact]
    public async Task A_held_line_is_never_guessed_and_a_named_viewer_gets_their_own_oldest_line()
    {
        Harness h = Build();
        DateTime baseTime = new(2026, 7, 12, 0, 0, 0, DateTimeKind.Utc);
        TtsApprovalQueueEntry ofAnother = SeedPending(h, "first", null, "v", createdAt: baseTime);
        ofAnother.RequestedByTwitchUserId = "viewer-456";
        // The same id on another platform is another person.
        TtsApprovalQueueEntry onKick = SeedPending(
            h,
            "kick",
            null,
            "v",
            createdAt: baseTime.AddMinutes(1)
        );
        onKick.RequesterPlatform = "kick";
        TtsApprovalQueueEntry oldest = SeedPending(
            h,
            "second",
            null,
            "v",
            createdAt: baseTime.AddMinutes(2)
        );
        SeedPending(h, "third", null, "v", createdAt: baseTime.AddMinutes(3));
        await h.Db.SaveChangesAsync();

        Result<TtsHeldLine> unnamed = await h.Service.FindHeldLineAsync(Tenant, new());
        Result<TtsHeldLine> named = await h.Service.FindHeldLineAsync(
            Tenant,
            new(RequesterId: Viewer)
        );

        unnamed.ErrorCode.Should().Be("CONFLICT");
        named.Value.Id.Should().Be(oldest.Id);
    }

    private static TtsApprovalQueueEntry SeedPending(
        Harness h,
        string original,
        string? censored,
        string voice,
        DateTime createdAt = default,
        Guid? streamId = null
    )
    {
        TtsApprovalQueueEntry entry = new()
        {
            Id = Guid.NewGuid(),
            BroadcasterId = Tenant,
            RequestedByUserId = Guid.Empty,
            RequestedByTwitchUserId = Viewer,
            RequestedByDisplayName = "Viewer",
            OriginalText = original,
            CensoredText = censored,
            WasCensored = censored is not null,
            VoiceId = voice,
            Provider = "edge",
            Status = "pending",
            StreamId = streamId,
            ExpiresAt = createdAt == default ? default : createdAt.AddMinutes(10),
            CreatedAt = createdAt,
        };
        h.Db.TtsApprovalQueueEntries.Add(entry);
        h.Db.SaveChanges();
        return entry;
    }

    [Fact]
    public async Task RequestSpeakAsync_ByokMode_SynthesizesOnTheChannelsOwnProvider()
    {
        Harness h = Build(mode: "byok", defaultProvider: "azure");
        ITtsProvider byok = Substitute.For<ITtsProvider>();
        byok.SynthesizeAsync(
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<double?>(),
                Arg.Any<double?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(ci =>
                Task.FromResult(
                    new TtsSynthesisResult
                    {
                        AudioData = [9, 9, 9],
                        DurationMs = 900,
                        Provider = "azure",
                        VoiceId = ci.ArgAt<string>(1),
                        ContentHash = "hash",
                    }
                )
            );
        h.ByokProviders.CreateForChannelAsync(Tenant, "azure", Arg.Any<CancellationToken>())
            .Returns(Result.Success(byok));

        Result<TtsDispatchOutcome> result = await h.Service.RequestSpeakAsync(Speak("hello"));

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        // The BYOK provider did the work; the shared service was never touched.
        await byok.Received(1)
            .SynthesizeAsync(
                "hello",
                "default-voice",
                Arg.Any<double?>(),
                Arg.Any<double?>(),
                Arg.Any<CancellationToken>()
            );
        await h
            .Tts.DidNotReceive()
            .SynthesizeAsync(
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<double?>(),
                Arg.Any<double?>(),
                Arg.Any<CancellationToken>()
            );
        // The ledger records the provider that actually spoke.
        (await h.Db.TtsUsageRecords.SingleAsync())
            .Provider.Should()
            .Be("azure");
    }

    [Fact]
    public async Task RequestSpeakAsync_ByokKeyUnusable_RejectsWithoutLedger()
    {
        Harness h = Build(mode: "byok", defaultProvider: "elevenlabs");
        h.ByokProviders.CreateForChannelAsync(Tenant, "elevenlabs", Arg.Any<CancellationToken>())
            .Returns(Result.Failure<ITtsProvider>("The DEK was crypto-shredded.", "KEY_DESTROYED"));

        Result<TtsDispatchOutcome> result = await h.Service.RequestSpeakAsync(Speak("hello"));

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be("SERVICE_UNAVAILABLE");
        (await h.Db.TtsUsageRecords.CountAsync()).Should().Be(0);
        await h
            .Bus.Received(1)
            .PublishAsync(
                Arg.Is<TtsUtteranceRejectedEvent>(e => e.Reason == "byok_unavailable"),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task RequestSpeakAsync_SynthesisThrows_RejectsWithoutPlayAndLedgersTheFailureWithItsTime()
    {
        Harness h = Build();
        h.Tts.SynthesizeAsync(
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<double?>(),
                Arg.Any<double?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns<Task<TtsResult>>(_ =>
            {
                h.Clock.Advance(TimeSpan.FromMilliseconds(7300));
                throw new InvalidOperationException("provider down");
            });

        Result<TtsDispatchOutcome> result = await h.Service.RequestSpeakAsync(Speak("hello"));

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be("SERVICE_UNAVAILABLE");
        TtsUsageRecord row = await h.Db.TtsUsageRecords.SingleAsync();
        row.Failed.Should().BeTrue();
        row.SynthesisMs.Should().Be(7300);
        row.BroadcasterId.Should().Be(Tenant);
        row.UserId.Should().Be(Viewer);
        row.Text.Should().Be("hello");
        row.CharacterCount.Should().Be(5);
        row.Provider.Should().Be("edge");
        row.VoiceId.Should().Be("default-voice");
        row.OccurredAt.Should().Be(T0.AddMilliseconds(7300));
        await h
            .Bus.Received(1)
            .PublishAsync(
                Arg.Is<TtsUtteranceRejectedEvent>(e => e.Reason == "synthesis_failed"),
                Arg.Any<CancellationToken>()
            );
        await h
            .Bus.DidNotReceive()
            .PublishAsync(Arg.Any<TtsUtteranceDispatchedEvent>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RequestSpeakAsync_ASlowClip_LedgersTheMeasuredSynthesisTimeAndIsNotFailed()
    {
        Harness h = Build();
        h.Tts.SynthesizeAsync(
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<double?>(),
                Arg.Any<double?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(ci =>
            {
                h.Clock.Advance(TimeSpan.FromMilliseconds(11250));
                return Task.FromResult(
                    new TtsResult([1, 2, 3, 4], 1200, ci.ArgAt<string>(1), "edge")
                );
            });

        Result<TtsDispatchOutcome> result = await h.Service.RequestSpeakAsync(Speak("hello"));

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        TtsUsageRecord row = await h.Db.TtsUsageRecords.SingleAsync();
        row.SynthesisMs.Should().Be(11250);
        row.Failed.Should().BeFalse();
        row.Text.Should().Be("hello");
        row.OccurredAt.Should().Be(T0.AddMilliseconds(11250));
    }

    [Fact]
    public async Task RequestSpeakAsync_ProviderReturnsNoAudio_LedgersAFailedClipWithItsTime()
    {
        Harness h = Build();
        h.Tts.SynthesizeAsync(
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<double?>(),
                Arg.Any<double?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(ci =>
            {
                h.Clock.Advance(TimeSpan.FromMilliseconds(900));
                return Task.FromResult(new TtsResult([], 0, ci.ArgAt<string>(1), "edge"));
            });

        Result<TtsDispatchOutcome> result = await h.Service.RequestSpeakAsync(Speak("hello"));

        result.IsFailure.Should().BeTrue();
        TtsUsageRecord row = await h.Db.TtsUsageRecords.SingleAsync();
        row.Failed.Should().BeTrue();
        row.SynthesisMs.Should().Be(900);
    }

    [Fact]
    public async Task RequestSpeakAsync_AFailedClipDoesNotStartTheViewersCooldown()
    {
        Harness h = Build(cooldownSeconds: 30);
        h.Tts.SynthesizeAsync(
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<double?>(),
                Arg.Any<double?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(
                _ => Task.FromException<TtsResult>(new InvalidOperationException("provider down")),
                ci =>
                    Task.FromResult(new TtsResult([1, 2, 3, 4], 1200, ci.ArgAt<string>(1), "edge"))
            );
        (await h.Service.RequestSpeakAsync(SpeakAsViewer("one"))).IsFailure.Should().BeTrue();

        Result<TtsDispatchOutcome> retry = await h.Service.RequestSpeakAsync(SpeakAsViewer("two"));

        retry.IsSuccess.Should().BeTrue(retry.ErrorMessage);
        (await h.Db.TtsUsageRecords.CountAsync(r => r.Failed)).Should().Be(1);
        (await h.Db.TtsUsageRecords.CountAsync(r => !r.Failed)).Should().Be(1);
    }

    // Browser speech is gone: a channel whose stored mode is the retired "client_edge" still gets
    // server-made audio. The service never pushes a text line for a browser to speak.
    [Fact]
    public async Task RequestSpeakAsync_StoredClientEdgeMode_DispatchesServerAudio()
    {
        Harness h = Build(mode: "client_edge", defaultProvider: "edge");
        Guid liveStream = Guid.Parse("019f2a00-5555-7000-8000-000000000099");

        Result<TtsDispatchOutcome> result = await h.Service.RequestSpeakAsync(
            Speak("  hello world  ", streamId: liveStream)
        );

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        result.Value.Disposition.Should().Be(TtsDispatchDisposition.Dispatched);
        result.Value.VoiceId.Should().Be("default-voice");
        result.Value.CharacterCount.Should().Be("hello world".Length); // trimmed
        result.Value.PlaybackUrl.Should().Be("data:audio/mpeg;base64,AQIDBA==");

        await h
            .Tts.Received(1)
            .SynthesizeAsync(
                "hello world",
                "default-voice",
                Arg.Any<double?>(),
                Arg.Any<double?>(),
                Arg.Any<CancellationToken>()
            );

        TtsUsageRecord usage = await h.Db.TtsUsageRecords.SingleAsync();
        usage.BroadcasterId.Should().Be(Tenant);
        usage.UserId.Should().Be(Viewer);
        usage.CharacterCount.Should().Be("hello world".Length);
        usage.VoiceId.Should().Be("default-voice");
        usage.StreamId.Should().Be(liveStream);
        usage.OccurredAt.Should().Be(T0);

        await h
            .Bus.Received(1)
            .PublishAsync(
                Arg.Is<TtsUtteranceDispatchedEvent>(e =>
                    e.DispatchMode == "self_host"
                    && e.AudioUrl == "data:audio/mpeg;base64,AQIDBA=="
                    && e.VoiceId == "default-voice"
                    && e.Text == "hello world"
                ),
                Arg.Any<CancellationToken>()
            );
    }

    // A channel with no TTS row reads the binding defaults; those defaults must dispatch server audio.
    [Fact]
    public async Task RequestSpeakAsync_ChannelWithNoTtsRow_DispatchesWithAnAudioUrl()
    {
        TtsConfig defaults = new();
        Harness h = Build(mode: defaults.Mode, defaultProvider: defaults.DefaultProvider);

        Result<TtsDispatchOutcome> result = await h.Service.RequestSpeakAsync(Speak("hello"));

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        result.Value.PlaybackUrl.Should().StartWith("data:audio/mpeg;base64,");
        defaults.Mode.Should().Be("self_host");
        defaults.DefaultProvider.Should().Be("edge");
    }

    [Fact]
    public async Task RequestSpeakAsync_StoredClientEdgeMode_CensorsTextBeforeSynthesis()
    {
        Harness h = Build(mode: "client_edge", censorEnabled: true);

        Result<TtsDispatchOutcome> result = await h.Service.RequestSpeakAsync(
            Speak("you piece of shit")
        );

        result.IsSuccess.Should().BeTrue();
        await h
            .Tts.Received(1)
            .SynthesizeAsync(
                "you piece of s***",
                Arg.Any<string>(),
                Arg.Any<double?>(),
                Arg.Any<double?>(),
                Arg.Any<CancellationToken>()
            );
        (await h.Db.TtsUsageRecords.SingleAsync())
            .WasCensored.Should()
            .BeTrue("the ledger records that the censor altered the spoken text");
    }

    [Fact]
    public async Task RequestSpeakAsync_StoredClientEdgeMode_DisabledChannel_RejectsBeforeSynthesis()
    {
        Harness h = Build(mode: "client_edge", enabled: false);

        Result<TtsDispatchOutcome> result = await h.Service.RequestSpeakAsync(Speak("hello"));

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be("FEATURE_DISABLED");
        await h
            .Tts.DidNotReceive()
            .SynthesizeAsync(
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<double?>(),
                Arg.Any<double?>(),
                Arg.Any<CancellationToken>()
            );
        (await h.Db.TtsUsageRecords.CountAsync()).Should().Be(0);
    }

    [Fact]
    public async Task RequestSpeakAsync_StoredClientEdgeMode_OverCap_RejectsBeforeSynthesis()
    {
        Harness h = Build(mode: "client_edge", maxLength: 10);

        Result<TtsDispatchOutcome> result = await h.Service.RequestSpeakAsync(
            SpeakAsViewer("this is definitely longer than ten characters")
        );

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be("VALIDATION_FAILED");
        await h
            .Tts.DidNotReceive()
            .SynthesizeAsync(
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<double?>(),
                Arg.Any<double?>(),
                Arg.Any<CancellationToken>()
            );
        (await h.Db.TtsUsageRecords.CountAsync()).Should().Be(0);
    }

    // ── Pronunciation lexicon (tts.md) — applied right before synthesis/push ──

    [Fact]
    public async Task RequestSpeakAsync_AppliesLexicon_BeforeSynthesis_AndLedgersTheSpokenText()
    {
        Harness h = Build();
        h.Db.TtsLexiconEntries.Add(
            new()
            {
                BroadcasterId = Tenant,
                Phrase = "JD",
                Replacement = "Jaydee",
                MatchKind = "word",
            }
        );
        await h.Db.SaveChangesAsync();

        Result<TtsDispatchOutcome> result = await h.Service.RequestSpeakAsync(
            Speak("jd says hi to JDx")
        );

        // Whole-word, case-insensitive: "jd" is rewritten, "JDx" is not.
        result.IsSuccess.Should().BeTrue();
        await h
            .Tts.Received(1)
            .SynthesizeAsync(
                "Jaydee says hi to JDx",
                "default-voice",
                Arg.Any<double?>(),
                Arg.Any<double?>(),
                Arg.Any<CancellationToken>()
            );
        TtsUsageRecord ledger = await h.Db.TtsUsageRecords.SingleAsync();
        ledger.CharacterCount.Should().Be("Jaydee says hi to JDx".Length);
    }

    [Fact]
    public async Task RequestSpeakAsync_SaysAChannelsNameTheWayItsOwnerSpelledThePronunciation()
    {
        Harness h = Build();
        h.ChannelNames.ListAsync(Arg.Any<CancellationToken>())
            .Returns(
                Task.FromResult<IReadOnlyList<ChannelNamePronunciation>>([
                    new("xX_JD_Xx", "Jaydee"),
                ])
            );

        Result<TtsDispatchOutcome> result = await h.Service.RequestSpeakAsync(
            Speak("thanks @xX_JD_Xx for the redeem")
        );

        result.IsSuccess.Should().BeTrue();
        await h
            .Tts.Received(1)
            .SynthesizeAsync(
                "thanks Jaydee for the redeem",
                "default-voice",
                Arg.Any<double?>(),
                Arg.Any<double?>(),
                Arg.Any<CancellationToken>()
            );
    }

    // ── Spoken-name cleaning — after the lexicon, spoken text only ──

    [Fact]
    public async Task RequestSpeakAsync_UsesTheRequesterNameEvenWhenTheRouteOmitsSpokenNames()
    {
        Harness h = Build();
        Result<TtsDispatchOutcome> result = await h.Service.RequestSpeakAsync(
            Speak("welcome L33tH4x0r") with
            {
                RequestedByDisplayName = "L33tH4x0r",
            }
        );

        result.IsSuccess.Should().BeTrue();
        await h
            .Tts.Received(1)
            .SynthesizeAsync(
                "welcome Leet Hacker",
                "default-voice",
                Arg.Any<double?>(),
                Arg.Any<double?>(),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task RequestSpeakAsync_CleansAKnownName_InTheSpokenText()
    {
        Harness h = Build();

        Result<TtsDispatchOutcome> result = await h.Service.RequestSpeakAsync(
            Speak("shoutout to xX_D4rk_Xx, go follow") with
            {
                SpokenNames = ["xX_D4rk_Xx"],
            }
        );

        result.IsSuccess.Should().BeTrue();
        await h
            .Tts.Received(1)
            .SynthesizeAsync(
                "shoutout to Dark, go follow",
                "default-voice",
                Arg.Any<double?>(),
                Arg.Any<double?>(),
                Arg.Any<CancellationToken>()
            );
        (await h.Db.TtsUsageRecords.SingleAsync())
            .CharacterCount.Should()
            .Be("shoutout to Dark, go follow".Length);
    }

    [Fact]
    public async Task ApproveAsync_CleansTheNamesTheHeldRequestCarried_LikeADirectPlay()
    {
        Harness h = Build(modApprovalRequired: true);
        await h.Service.RequestSpeakAsync(
            Speak("shoutout to xX_D4rk_Xx, go follow") with
            {
                SpokenNames = ["xX_D4rk_Xx"],
            }
        );
        TtsApprovalQueueEntry entry = await h.Db.TtsApprovalQueueEntries.SingleAsync();

        Result result = await h.Service.ApproveAsync(Tenant, entry.Id, Guid.NewGuid());

        result.IsSuccess.Should().BeTrue();
        await h
            .Tts.Received(1)
            .SynthesizeAsync(
                "shoutout to Dark, go follow",
                "default-voice",
                Arg.Any<double?>(),
                Arg.Any<double?>(),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task ApproveAsync_CleansARequesterNamePreservedAcrossTheQueue()
    {
        Harness h = Build(modApprovalRequired: true);
        await h.Service.RequestSpeakAsync(
            Speak("welcome L33tH4x0r") with
            {
                RequestedByDisplayName = "L33tH4x0r",
            }
        );
        TtsApprovalQueueEntry entry = await h.Db.TtsApprovalQueueEntries.SingleAsync();
        entry.SpokenNames.Should().ContainSingle().Which.Should().Be("L33tH4x0r");

        Result result = await h.Service.ApproveAsync(Tenant, entry.Id, Guid.NewGuid());

        result.IsSuccess.Should().BeTrue();
        await h
            .Tts.Received(1)
            .SynthesizeAsync(
                "welcome Leet Hacker",
                "default-voice",
                Arg.Any<double?>(),
                Arg.Any<double?>(),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task RequestSpeakAsync_CleansAnAtMention_WithoutAKnownNameList()
    {
        Harness h = Build();

        await h.Service.RequestSpeakAsync(Speak("hi @N00bSl4y3r and gamer123"));

        await h
            .Tts.Received(1)
            .SynthesizeAsync(
                "hi Noob Slayer and gamer123",
                "default-voice",
                Arg.Any<double?>(),
                Arg.Any<double?>(),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task RequestSpeakAsync_ChannelOverrideWins_OverTheNameCleaning()
    {
        Harness h = Build();
        h.ChannelNames.ListAsync(Arg.Any<CancellationToken>())
            .Returns(
                Task.FromResult<IReadOnlyList<ChannelNamePronunciation>>([
                    new("xX_D4rk_Xx", "Darrick"),
                ])
            );

        await h.Service.RequestSpeakAsync(
            Speak("thanks xX_D4rk_Xx and N00bSl4y3r") with
            {
                SpokenNames = ["xX_D4rk_Xx", "N00bSl4y3r"],
            }
        );

        await h
            .Tts.Received(1)
            .SynthesizeAsync(
                "thanks Darrick and Noob Slayer",
                "default-voice",
                Arg.Any<double?>(),
                Arg.Any<double?>(),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task RequestSpeakAsync_CleansNamesInEverySegment()
    {
        Harness h = await BuildWithVoicesAsync();
        TtsSpeakRequest request = Speak("unused") with
        {
            AssignVoiceIfMissing = false,
            Segments = [new("welcome N00bSl4y3r"), new("and Stoney_Eagle")],
            SpokenNames = ["N00bSl4y3r", "Stoney_Eagle"],
        };

        Result<TtsDispatchOutcome> result = await h.Service.RequestSpeakAsync(request);

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        SentSegments(h)
            .Select(s => s.Text)
            .Should()
            .Equal("welcome Noob Slayer", "and Stoney Eagle");
    }

    // Stoney 2026-11-10: a word joined by underscores is spoken as its words, with no name known.
    [Fact]
    public async Task RequestSpeakAsync_SpeaksAnUnderscoreNameAsItsWords_AndLeavesBareWordsAlone_WhenNoNameIsKnown()
    {
        Harness h = Build();

        await h.Service.RequestSpeakAsync(Speak("kani_dev said gamer123 is a noob"));

        await h
            .Tts.Received(1)
            .SynthesizeAsync(
                "kani dev said gamer123 is a noob",
                "default-voice",
                Arg.Any<double?>(),
                Arg.Any<double?>(),
                Arg.Any<CancellationToken>()
            );
    }

    // Stoney 2026-10-23: "f0xb17" was spoken character by character once its pronunciation rule was removed.
    [Fact]
    public async Task RequestSpeakAsync_SpeaksABareLeetWordAsAWord_WithNoNameKnownAndNoRule()
    {
        Harness h = Build();

        await h.Service.RequestSpeakAsync(Speak("thanks f0xb17 for the raid"));

        await h
            .Tts.Received(1)
            .SynthesizeAsync(
                "thanks foxbit for the raid",
                "default-voice",
                Arg.Any<double?>(),
                Arg.Any<double?>(),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task RequestSpeakAsync_LexiconWrite_InvalidatesTheCache_SoTheNextDispatchReflectsIt()
    {
        Harness h = Build();

        // First dispatch primes the (empty) lexicon cache.
        (await h.Service.RequestSpeakAsync(Speak("gg chat")))
            .IsSuccess.Should()
            .BeTrue();
        await h
            .Tts.Received(1)
            .SynthesizeAsync(
                "gg chat",
                "default-voice",
                Arg.Any<double?>(),
                Arg.Any<double?>(),
                Arg.Any<CancellationToken>()
            );

        // Writing a rule through the service must evict the cache — the very next dispatch speaks the new form.
        (await h.Lexicon.CreateAsync(Tenant, new() { Phrase = "gg", Replacement = "good game" }))
            .IsSuccess.Should()
            .BeTrue();

        (await h.Service.RequestSpeakAsync(Speak("gg chat"))).IsSuccess.Should().BeTrue();
        await h
            .Tts.Received(1)
            .SynthesizeAsync(
                "good game chat",
                "default-voice",
                Arg.Any<double?>(),
                Arg.Any<double?>(),
                Arg.Any<CancellationToken>()
            );
    }

    // S-TTS-TEMPLATED-VOICE: a pipeline step's templated `voice` field (play_tts) can resolve to anything at
    // runtime. An unknown id must reject honestly — never fall back to a different voice while reporting the
    // requested id as spoken.
    [Fact]
    public async Task RequestSpeakAsync_UnknownVoiceOverride_RejectsHonestly_WithoutSynthOrLedger()
    {
        Harness h = Build();
        h.Db.TtsVoices.Add(
            new()
            {
                Id = "en-US-AriaNeural",
                Name = "AriaNeural",
                DisplayName = "Aria (US)",
                Locale = "en-US",
                Gender = "Female",
                Provider = "edge",
            }
        );
        await h.Db.SaveChangesAsync();

        Result<TtsDispatchOutcome> result = await h.Service.RequestSpeakAsync(
            Speak("hello") with
            {
                VoiceIdOverride = "not-a-real-voice",
            }
        );

        result.IsFailure.Should().BeTrue();
        result.ErrorMessage.Should().Contain("not-a-real-voice");
        await h
            .Tts.DidNotReceive()
            .SynthesizeAsync(
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<double?>(),
                Arg.Any<double?>(),
                Arg.Any<CancellationToken>()
            );
        (await h.Db.TtsUsageRecords.CountAsync()).Should().Be(0);
        await h
            .Bus.DidNotReceive()
            .PublishAsync(Arg.Any<TtsUtteranceDispatchedEvent>(), Arg.Any<CancellationToken>());
    }

    // The same override matched case-insensitively (tts.md §6.2) — a templated voice in a different casing than
    // the catalogue still resolves and is the voice that actually reaches synthesis.
    [Fact]
    public async Task RequestSpeakAsync_VoiceOverrideDifferentCasing_ResolvesAndDispatchesTheCatalogueVoice()
    {
        Harness h = Build();
        h.Db.TtsVoices.Add(
            new()
            {
                Id = "en-US-AriaNeural",
                Name = "AriaNeural",
                DisplayName = "Aria (US)",
                Locale = "en-US",
                Gender = "Female",
                Provider = "edge",
            }
        );
        await h.Db.SaveChangesAsync();

        Result<TtsDispatchOutcome> result = await h.Service.RequestSpeakAsync(
            Speak("hello") with
            {
                VoiceIdOverride = "en-us-arianeural",
            }
        );

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        result.Value.VoiceId.Should().Be("en-us-arianeural");
        await h
            .Tts.Received(1)
            .SynthesizeAsync(
                "hello",
                "en-us-arianeural",
                Arg.Any<double?>(),
                Arg.Any<double?>(),
                Arg.Any<CancellationToken>()
            );
    }

    // ── MinPermission floor + per-viewer voice ────────────────────────────────────────────────────
    // Both are what a streamer actually configures, and MinPermission was reaching dispatch as pure
    // decoration: stored, editable in the dashboard, and read by nothing, so a "moderators only"
    // channel was read out for every viewer. These fail if either goes back to being ignored.

    [Theory]
    [InlineData("viewer", false)]
    [InlineData("subscriber", false)]
    [InlineData("vip", false)]
    [InlineData("moderator", true)]
    [InlineData("lead_moderator", true)]
    [InlineData("broadcaster", true)]
    public async Task RequestSpeakAsync_ModeratorsOnlyChannel_SpeaksOnlyForModeratorsAndAbove(
        string standing,
        bool shouldSpeak
    )
    {
        Harness h = Build(minPermission: "moderators");

        Result<TtsDispatchOutcome> result = await h.Service.RequestSpeakAsync(
            Speak("hello", standing: standing)
        );

        result.IsSuccess.Should().Be(shouldSpeak, $"standing '{standing}' vs floor 'moderators'");
        if (shouldSpeak)
            return;

        result.ErrorCode.Should().Be("FORBIDDEN");
        await h
            .Tts.DidNotReceive()
            .SynthesizeAsync(
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<double?>(),
                Arg.Any<double?>(),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task RequestSpeakAsync_ViewersOwnVoice_WinsOverTheChannelDefault()
    {
        Harness h = Build(defaultVoice: "channel-voice");
        h.Db.UserTtsVoices.Add(
            new()
            {
                BroadcasterId = Tenant,
                UserId = Viewer,
                VoiceId = "her-own-voice",
            }
        );
        await h.Db.SaveChangesAsync();

        Result<TtsDispatchOutcome> result = await h.Service.RequestSpeakAsync(
            SpeakAsViewer("hello")
        );

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        result.Value.VoiceId.Should().Be("her-own-voice");
    }

    private async Task<string> SeedViewerVoiceAsync(Harness h, string voice)
    {
        h.Db.UserTtsVoices.Add(
            new()
            {
                BroadcasterId = Tenant,
                UserId = Viewer,
                VoiceId = voice,
            }
        );
        await h.Db.SaveChangesAsync();
        return voice;
    }

    private static async Task AssertSynthVoiceAsync(Harness h, string text, string voice) =>
        await h
            .Tts.Received(1)
            .SynthesizeAsync(
                text,
                voice,
                Arg.Any<double?>(),
                Arg.Any<double?>(),
                Arg.Any<CancellationToken>()
            );

    [Fact]
    public async Task RequestSpeakAsync_BotLine_WithARequesterWhoHasASavedVoice_SpeaksInTheChannelVoice_AndKeepsTheRow()
    {
        Harness h = Build(defaultVoice: "channel-voice");
        await SeedViewerVoiceAsync(h, "her-own-voice");

        Result<TtsDispatchOutcome> result = await h.Service.RequestSpeakAsync(Speak("so cool"));

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        result.Value.VoiceId.Should().Be("channel-voice");
        await AssertSynthVoiceAsync(h, "so cool", "channel-voice");
        List<UserTtsVoice> rows = await h.Db.UserTtsVoices.ToListAsync();
        rows.Should().ContainSingle().Which.VoiceId.Should().Be("her-own-voice");
    }

    [Fact]
    public async Task RequestSpeakAsync_BotLine_WithARequesterWithoutAVoice_SpeaksInTheChannelVoice_AndAssignsNothing()
    {
        Harness h = Build(defaultVoice: "channel-voice");
        h.Db.TtsVoices.Add(CatalogueVoice("en-GB-SoniaNeural", "en-GB"));
        await h.Db.SaveChangesAsync();

        Result<TtsDispatchOutcome> result = await h.Service.RequestSpeakAsync(Speak("hello"));

        result.Value.VoiceId.Should().Be("channel-voice");
        await AssertSynthVoiceAsync(h, "hello", "channel-voice");
        (await h.Db.UserTtsVoices.CountAsync()).Should().Be(0);
    }

    [Fact]
    public async Task RequestSpeakAsync_ViewerLine_UsesTheSavedVoice()
    {
        Harness h = Build(defaultVoice: "channel-voice");
        await SeedViewerVoiceAsync(h, "her-own-voice");

        Result<TtsDispatchOutcome> result = await h.Service.RequestSpeakAsync(
            SpeakAsViewer("my words")
        );

        result.Value.VoiceId.Should().Be("her-own-voice");
        await AssertSynthVoiceAsync(h, "my words", "her-own-voice");
    }

    [Fact]
    public async Task RequestSpeakAsync_ViewerLine_WithoutAVoice_AssignsOne_AndSpeaksInIt()
    {
        Harness h = Build(defaultVoice: "channel-voice");
        h.Db.TtsVoices.Add(CatalogueVoice("en-GB-SoniaNeural", "en-GB"));
        await h.Db.SaveChangesAsync();

        Result<TtsDispatchOutcome> result = await h.Service.RequestSpeakAsync(
            SpeakAsViewer("my words")
        );

        result.Value.VoiceId.Should().Be("en-GB-SoniaNeural");
        await AssertSynthVoiceAsync(h, "my words", "en-GB-SoniaNeural");
        List<UserTtsVoice> rows = await h.Db.UserTtsVoices.ToListAsync();
        rows.Should().ContainSingle().Which.UserId.Should().Be(Viewer);
    }

    /// <summary>Always picks the last index, so a test proves the pool filter and not a lucky draw.</summary>
    private sealed class LastIndexRandom : Random
    {
        public override int Next(int maxValue) => maxValue - 1;
    }

    private static TtsVoice GenderedVoice(string id, string locale, string gender) =>
        new()
        {
            Id = id,
            Name = id,
            DisplayName = id,
            Locale = locale,
            Gender = gender,
            Provider = "edge",
        };

    private static Pronoun PronounOf(string subject, string objectForm) =>
        new()
        {
            Name = $"{subject}/{objectForm}",
            Subject = subject,
            Object = objectForm,
            Possessive = objectForm,
            GenderedTerm = "person",
            Singular = true,
        };

    private static async Task<Harness> BuildWithMixedCatalogueAsync(Pronoun? pronoun)
    {
        Harness h = Build(defaultVoice: "channel-voice", random: new LastIndexRandom());
        h.Db.TtsVoices.AddRange(
            GenderedVoice("en-US-GuyNeural", "en-US", "Male"),
            GenderedVoice("en-US-AriaNeural", "en-US", "Female"),
            GenderedVoice("de-DE-FlorianMultilingualNeural", "de-DE", "Male"),
            GenderedVoice("fr-FR-VivienneMultilingualNeural", "fr-FR", "Female"),
            GenderedVoice("zz-KatjaNeural", "de-DE", "Female"),
            GenderedVoice("en-GB-RyanNeural", "en-GB", "Male")
        );
        if (pronoun is not null)
        {
            h.Db.Users.Add(
                new User
                {
                    TwitchUserId = Viewer,
                    Username = "viewer",
                    UsernameNormalized = "viewer",
                    DisplayName = "Viewer",
                    Pronoun = pronoun,
                }
            );
        }

        await h.Db.SaveChangesAsync();
        return h;
    }

    [Fact]
    public async Task RequestSpeakAsync_FirstVoice_HeHim_IsAMaleEnglishOrMultilingualVoice_AndSaved()
    {
        Harness h = await BuildWithMixedCatalogueAsync(PronounOf("he", "him"));

        Result<TtsDispatchOutcome> result = await h.Service.RequestSpeakAsync(SpeakAsViewer("hi"));

        result
            .Value.VoiceId.Should()
            .BeOneOf("en-US-GuyNeural", "en-GB-RyanNeural", "de-DE-FlorianMultilingualNeural");
        (await h.Db.UserTtsVoices.SingleAsync()).VoiceId.Should().Be(result.Value.VoiceId);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RequestSpeakAsync_FirstVoice_OfAKickChatter_FitsTheKickPersonAndNotTheTwitchPersonWithTheSameId(
        bool insideABotLine
    )
    {
        Harness h = await BuildWithMixedCatalogueAsync(PronounOf("he", "him"));
        User kickPerson = new()
        {
            Username = "kick_viewer",
            UsernameNormalized = "kick_viewer",
            DisplayName = "Kick Viewer",
            Pronoun = PronounOf("she", "her"),
        };
        h.Db.Users.Add(kickPerson);
        h.Db.UserIdentities.Add(
            new()
            {
                UserId = kickPerson.Id,
                Provider = "kick",
                ProviderUserId = Viewer,
                ProviderUsername = "kick_viewer",
            }
        );
        await h.Db.SaveChangesAsync();

        TtsSpeakRequest request = SpeakAsViewer("hi") with { RequesterPlatform = "kick" };
        if (insideABotLine)
            request = request with
            {
                RequestedByTwitchUserId = string.Empty,
                Speaker = TtsSpeaker.Bot,
                Segments =
                [
                    new("They said", Speaker: TtsSpeaker.Bot),
                    new("hi", Speaker: TtsSpeaker.Viewer, SpeakerTwitchUserId: Viewer),
                ],
            };

        await h.Service.RequestSpeakAsync(request);

        (await h.Db.UserTtsVoices.SingleAsync())
            .VoiceId.Should()
            .Be("fr-FR-VivienneMultilingualNeural");
    }

    [Fact]
    public async Task RequestSpeakAsync_FirstVoice_SheHer_IsAFemaleEnglishOrMultilingualVoice()
    {
        Harness h = await BuildWithMixedCatalogueAsync(PronounOf("she", "her"));

        Result<TtsDispatchOutcome> result = await h.Service.RequestSpeakAsync(SpeakAsViewer("hi"));

        // The last female eligible voice; the female German non-multilingual voice is never in the pool.
        result.Value.VoiceId.Should().Be("fr-FR-VivienneMultilingualNeural");
    }

    [Fact]
    public async Task RequestSpeakAsync_FirstVoice_MultilingualVoicesAreEligible()
    {
        Harness h = Build(defaultVoice: "channel-voice", random: new LastIndexRandom());
        h.Db.TtsVoices.AddRange(
            GenderedVoice("en-US-GuyNeural", "en-US", "Male"),
            GenderedVoice("zz-HenriMultilingualNeural", "fr-FR", "Male")
        );
        await h.Db.SaveChangesAsync();

        Result<TtsDispatchOutcome> result = await h.Service.RequestSpeakAsync(SpeakAsViewer("hi"));

        result.Value.VoiceId.Should().Be("zz-HenriMultilingualNeural");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task RequestSpeakAsync_FirstVoice_TheyThemOrUnknown_PicksFromTheWholePool(
        bool hasPronoun
    )
    {
        Harness h = await BuildWithMixedCatalogueAsync(
            hasPronoun ? PronounOf("they", "them") : null
        );

        Result<TtsDispatchOutcome> result = await h.Service.RequestSpeakAsync(SpeakAsViewer("hi"));

        // Last eligible voice by id: the female multilingual one, so a male filter is not applied either.
        result.Value.VoiceId.Should().Be("fr-FR-VivienneMultilingualNeural");
    }

    [Fact]
    public async Task RequestSpeakAsync_FirstVoice_NoVoiceOfThePreferredGender_FallsBackToTheWholePool()
    {
        Harness h = Build(defaultVoice: "channel-voice", random: new LastIndexRandom());
        h.Db.TtsVoices.AddRange(
            GenderedVoice("en-US-GuyNeural", "en-US", "Male"),
            GenderedVoice("en-GB-RyanNeural", "en-GB", "Male")
        );
        h.Db.Users.Add(
            new User
            {
                TwitchUserId = Viewer,
                Username = "viewer",
                UsernameNormalized = "viewer",
                DisplayName = "Viewer",
                Pronoun = PronounOf("she", "her"),
            }
        );
        await h.Db.SaveChangesAsync();

        Result<TtsDispatchOutcome> result = await h.Service.RequestSpeakAsync(SpeakAsViewer("hi"));

        result.Value.VoiceId.Should().Be("en-US-GuyNeural");
        (await h.Db.UserTtsVoices.SingleAsync()).VoiceId.Should().Be("en-US-GuyNeural");
    }

    [Theory]
    [InlineData(TtsSpeaker.Bot)]
    [InlineData(TtsSpeaker.Viewer)]
    public async Task RequestSpeakAsync_AnExplicitVoiceOverride_WinsForBothSpeakers(
        TtsSpeaker speaker
    )
    {
        Harness h = Build(defaultVoice: "channel-voice");
        await SeedViewerVoiceAsync(h, "her-own-voice");
        h.Db.TtsVoices.Add(CatalogueVoice("forced-voice", "en-US"));
        await h.Db.SaveChangesAsync();

        Result<TtsDispatchOutcome> result = await h.Service.RequestSpeakAsync(
            Speak("x") with
            {
                Speaker = speaker,
                VoiceIdOverride = "forced-voice",
            }
        );

        result.Value.VoiceId.Should().Be("forced-voice");
        await AssertSynthVoiceAsync(h, "x", "forced-voice");
    }

    [Fact]
    public async Task RequestSpeakAsync_BotSegmentsWithoutAVoice_SpeakInTheChannelVoice_ViewerSegmentsInTheSavedVoice()
    {
        Harness h = Build(defaultVoice: "channel-voice");
        await SeedViewerVoiceAsync(h, "her-own-voice");

        await h.Service.RequestSpeakAsync(Speak("x") with { Segments = [new("bot part")] });
        await h.Service.RequestSpeakAsync(
            SpeakAsViewer("x") with
            {
                Segments = [new("viewer part")],
            }
        );

        List<string> voices = h
            .Tts.ReceivedCalls()
            .Where(c => c.GetMethodInfo().Name == "SynthesizeSegmentsAsync")
            .Select(c => ((IReadOnlyList<TtsSegment>)c.GetArguments()[0]!)[0].VoiceId)
            .ToList();
        voices.Should().Equal("channel-voice", "her-own-voice");
    }

    [Fact]
    public async Task ResolveVoiceAsync_PreviewFollowsTheSpeaker()
    {
        Harness h = Build(defaultVoice: "channel-voice");
        await SeedViewerVoiceAsync(h, "her-own-voice");

        (await h.Service.ResolveVoiceAsync(Tenant, Viewer, null)).Should().Be("channel-voice");
        (await h.Service.ResolveVoiceAsync(Tenant, Viewer, null, TtsSpeaker.Viewer))
            .Should()
            .Be("her-own-voice");
    }

    [Fact]
    public async Task RequestSpeakAsync_NoViewerChoice_SpeaksWithTheChannelDefault()
    {
        Harness h = Build(defaultVoice: "channel-voice");

        Result<TtsDispatchOutcome> result = await h.Service.RequestSpeakAsync(Speak("hello"));

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        result.Value.VoiceId.Should().Be("channel-voice");
    }

    // Reproduces the live bug: a viewer's utterance requested SECOND can have its provider round-trip
    // resolve FIRST (different network latency, different provider queue depth) — without per-channel
    // serialization, its audio reaches the overlay before the first request's, so a viewer hears a
    // DIFFERENT utterance than the one that matches what the pipeline already sent to chat. Proven by
    // making the SECOND request's synthesis resolve first, then asserting the DISPATCHED-event order (the
    // signal that reaches the overlay) still matches REQUEST order — synthesis START order is NOT what
    // matters here (both start close together either way); it's whether "second" is allowed to finish
    // dispatching before "first" does.
    [Fact]
    public async Task Concurrent_requests_on_the_same_channel_dispatch_in_request_order_not_synthesis_order()
    {
        Harness h = Build();
        List<string> dispatchOrder = [];
        TaskCompletionSource firstSynthesisGate = new();
        TaskCompletionSource secondSynthesisGate = new();

        h.Tts.SynthesizeAsync(
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<double?>(),
                Arg.Any<double?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(async ci =>
            {
                string synthesizedText = ci.ArgAt<string>(0);
                await (
                    synthesizedText == "first" ? firstSynthesisGate.Task : secondSynthesisGate.Task
                );
                return new TtsResult([1, 2, 3, 4], 1200, ci.ArgAt<string>(1), "edge");
            });
        h.Bus.PublishAsync(Arg.Any<TtsUtteranceDispatchedEvent>(), Arg.Any<CancellationToken>())
            .Returns(ci =>
            {
                dispatchOrder.Add(ci.ArgAt<TtsUtteranceDispatchedEvent>(0).Text);
                return Task.CompletedTask;
            });

        Task<Result<TtsDispatchOutcome>> firstTask = h.Service.RequestSpeakAsync(Speak("first"));
        // Give "first" a moment to actually acquire the per-channel gate and enter synthesis before
        // starting "second" — otherwise both could race to acquire and the test would prove nothing.
        await Task.Delay(20);
        Task<Result<TtsDispatchOutcome>> secondTask = h.Service.RequestSpeakAsync(Speak("second"));
        await Task.Delay(20);

        // "second" resolves first — if serialization were absent, its dispatch would race ahead of
        // "first"'s despite being requested later.
        secondSynthesisGate.SetResult();
        await Task.Delay(20);
        firstSynthesisGate.SetResult();
        await Task.WhenAll(firstTask, secondTask);

        dispatchOrder.Should().Equal("first", "second");
    }

    // ── One request, several segments, ONE audio ─────────────────────────────────────────────────

    private static async Task<Harness> BuildWithVoicesAsync(
        bool censorEnabled = false,
        int maxLength = 500
    )
    {
        Harness h = Build(censorEnabled: censorEnabled, maxLength: maxLength);
        h.Db.TtsVoices.Add(CatalogueVoice("en-US-GuyNeural", "en-US"));
        h.Db.TtsVoices.Add(CatalogueVoice("en-US-AriaNeural", "en-US"));
        await h.Db.SaveChangesAsync();
        return h;
    }

    private static IReadOnlyList<TtsSegment> SentSegments(Harness h) =>
        (IReadOnlyList<TtsSegment>)
            h
                .Tts.ReceivedCalls()
                .Single(c => c.GetMethodInfo().Name == nameof(ITtsService.SynthesizeSegmentsAsync))
                .GetArguments()[0]!;

    [Fact]
    public async Task RequestSpeakAsync_Segments_HandTheVolumeAndTheStressToTheProvider()
    {
        Harness h = await BuildWithVoicesAsync();

        Result<TtsDispatchOutcome> result = await h.Service.RequestSpeakAsync(
            Speak("ignored when segments are set") with
            {
                AssignVoiceIfMissing = false,
                Segments =
                [
                    new(
                        "not a fix",
                        VolumePercent: 20,
                        Stressed: true,
                        Style: "cheerful",
                        SayAs: "cardinal"
                    ),
                    new("plain"),
                ],
            }
        );

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        SentSegments(h)
            .Should()
            .Equal(
                new TtsSegment(
                    "not a fix",
                    "default-voice",
                    VolumePercent: 20,
                    Stressed: true,
                    Style: "cheerful",
                    SayAs: "cardinal"
                ),
                new TtsSegment("plain", "default-voice")
            );
    }

    [Fact]
    public async Task RequestSpeakAsync_Segments_DispatchesOneAudioCarryingAllSegmentsInOrder()
    {
        Harness h = await BuildWithVoicesAsync();

        Result<TtsDispatchOutcome> result = await h.Service.RequestSpeakAsync(
            Speak("ignored when segments are set") with
            {
                AssignVoiceIfMissing = false,
                Segments =
                [
                    new("Welcome in", "en-US-GuyNeural", RatePercent: -20, BreakAfterMs: 600),
                    new("  hi chat  ", PitchPercent: 5),
                ],
            }
        );

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        result.Value.PlaybackUrl.Should().Be("data:audio/mpeg;base64,CQgH");
        result.Value.DurationMs.Should().Be(2400);
        result.Value.CharacterCount.Should().Be("Welcome in hi chat".Length);
        result.Value.VoiceId.Should().Be("en-US-GuyNeural");

        // ONE synthesis for the whole request, in order; a segment naming no voice gets the channel default.
        SentSegments(h)
            .Should()
            .Equal(
                new TtsSegment("Welcome in", "en-US-GuyNeural", -20, null, 600),
                new TtsSegment("hi chat", "default-voice", null, 5)
            );
        await h
            .Tts.DidNotReceive()
            .SynthesizeAsync(
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<double?>(),
                Arg.Any<double?>(),
                Arg.Any<CancellationToken>()
            );

        // One ledger row and one dispatched event for the one clip.
        TtsUsageRecord usage = await h.Db.TtsUsageRecords.SingleAsync();
        usage.CharacterCount.Should().Be("Welcome in hi chat".Length);
        await h
            .Bus.Received(1)
            .PublishAsync(
                Arg.Is<TtsUtteranceDispatchedEvent>(e =>
                    e.Text == "Welcome in hi chat" && e.AudioUrl == "data:audio/mpeg;base64,CQgH"
                ),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task RequestSpeakAsync_Segments_ACensoredSegmentIsMasked_WhileTheOthersStayUntouched()
    {
        Harness h = await BuildWithVoicesAsync(censorEnabled: true);

        Result<TtsDispatchOutcome> result = await h.Service.RequestSpeakAsync(
            Speak("x") with
            {
                Segments =
                [
                    new("Viewer says", "en-US-GuyNeural"),
                    new("you piece of shit", "en-US-AriaNeural"),
                ],
            }
        );

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        SentSegments(h).Select(s => s.Text).Should().Equal("Viewer says", "you piece of s***");
        (await h.Db.TtsUsageRecords.SingleAsync()).WasCensored.Should().BeTrue();
    }

    [Fact]
    public async Task RequestSpeakAsync_Segments_OneViewerSegmentOverTheCap_RejectsTheWholeRequestWithoutSynth()
    {
        Harness h = await BuildWithVoicesAsync(maxLength: 10);

        Result<TtsDispatchOutcome> result = await h.Service.RequestSpeakAsync(
            SpeakAsViewer("x") with
            {
                Segments =
                [
                    new("short", "en-US-GuyNeural"),
                    new("this one is far too long", "en-US-AriaNeural"),
                ],
            }
        );

        result.IsFailure.Should().BeTrue();
        result.ErrorMessage.Should().Contain("too long");
        h.Tts.ReceivedCalls()
            .Should()
            .NotContain(c => c.GetMethodInfo().Name == nameof(ITtsService.SynthesizeSegmentsAsync));
        (await h.Db.TtsUsageRecords.CountAsync()).Should().Be(0);
    }

    [Fact]
    public async Task RequestSpeakAsync_Segments_AnUnknownSegmentVoice_RejectsHonestly()
    {
        Harness h = await BuildWithVoicesAsync();

        Result<TtsDispatchOutcome> result = await h.Service.RequestSpeakAsync(
            Speak("x") with
            {
                Segments = [new("one", "en-US-GuyNeural"), new("two", "not-a-real-voice")],
            }
        );

        result.IsFailure.Should().BeTrue();
        result.ErrorMessage.Should().Contain("not-a-real-voice");
        (await h.Db.TtsUsageRecords.CountAsync()).Should().Be(0);
    }

    // ── Scene reservation (S-CONCURRENCY-DRAIN follow-on): a scripted sequence (BSOD) must not have an
    // unrelated request (a shoutout) insert its clip ahead of or between the sequence's own remaining lines.

    [Fact]
    public async Task RequestSpeakAsync_NoActiveReservation_DispatchesImmediately()
    {
        Harness h = Build();

        Result<TtsDispatchOutcome> result = await h.Service.RequestSpeakAsync(Speak("hello"));

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
    }

    [Fact]
    public async Task RequestSpeakAsync_CarryingTheActiveReservationsToken_DispatchesImmediately()
    {
        ITtsSceneReservation reservation = new TtsSceneReservation();
        string token = await reservation.ReserveAsync(Tenant, TimeSpan.FromSeconds(30));
        Harness h = Build(sceneReservation: reservation);

        Result<TtsDispatchOutcome> result = await h.Service.RequestSpeakAsync(
            Speak("hello") with
            {
                SceneToken = token,
            }
        );

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
    }

    [Fact]
    public async Task RequestSpeakAsync_WhileAnotherSequenceHoldsTheReservation_WaitsUntilReleased()
    {
        ITtsSceneReservation reservation = new TtsSceneReservation();
        string token = await reservation.ReserveAsync(Tenant, TimeSpan.FromSeconds(30));
        Harness h = Build(sceneReservation: reservation);

        Task<Result<TtsDispatchOutcome>> pending = h.Service.RequestSpeakAsync(Speak("shoutout"));

        // Give the waiting call every chance to (wrongly) dispatch before the sequence releases.
        await Task.Delay(50);
        pending.IsCompleted.Should().BeFalse("an unrelated request must wait for the active scene");

        await reservation.ReleaseAsync(Tenant, token);

        Result<TtsDispatchOutcome> result = await pending.WaitAsync(TimeSpan.FromSeconds(5));
        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
    }

    [Fact]
    public async Task RequestSpeakAsync_WhileAnotherChannelsSequenceIsActive_DispatchesImmediately()
    {
        ITtsSceneReservation reservation = new TtsSceneReservation();
        await reservation.ReserveAsync(Guid.NewGuid(), TimeSpan.FromSeconds(30));
        Harness h = Build(sceneReservation: reservation);

        Result<TtsDispatchOutcome> result = await h.Service.RequestSpeakAsync(Speak("hello"));

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
    }
}
