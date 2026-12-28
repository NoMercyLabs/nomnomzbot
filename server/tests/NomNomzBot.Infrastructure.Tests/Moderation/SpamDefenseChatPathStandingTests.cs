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
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Chat.Services;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Security;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Moderation.Dtos;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Domain.Chat.Events;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Moderation.Entities;
using NomNomzBot.Domain.Moderation.SpamDefense;
using NomNomzBot.Infrastructure.Moderation;
using NomNomzBot.Infrastructure.Moderation.ChatSafety;
using NomNomzBot.Infrastructure.Moderation.EventHandlers;
using NomNomzBot.Infrastructure.Platform.Auth;
using NomNomzBot.Infrastructure.Platform.Persistence;
using NomNomzBot.Infrastructure.Platform.Security;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Moderation;

/// <summary>
/// The standing ceiling (SD8/SD11), proven on the live chat path: a chat line goes through the real
/// handler, the real spam-defence service over a database and the real enforcement executor. Only the
/// platform edges (the moderation service and Helix) are fakes, so "no ban, no timeout, no delete" is
/// asserted on the calls that would have reached the platform.
/// </summary>
public class SpamDefenseChatPathStandingTests : IDisposable
{
    private static readonly Guid Channel = Guid.Parse("0199c000-0000-7000-8000-0000000000e1");
    private static readonly Guid Owner = Guid.Parse("0199c000-0000-7000-8000-0000000000e2");
    private static readonly DateTimeOffset T0 = new(2026, 12, 15, 12, 0, 0, TimeSpan.Zero);
    private const string BroadcasterTwitchId = "700300";
    private const string SpamPhrase = "Best viewers with streamboo .com";

    /// <summary>The same streamer's YouTube chat: it runs the Twitch channel's settings.</summary>
    private static readonly Guid LinkedYouTube = Guid.Parse("0199c000-0000-7000-8000-0000000000e3");
    private static readonly Guid UnlinkedYouTube = Guid.Parse(
        "0199c000-0000-7000-8000-0000000000e4"
    );

    private readonly SqliteConnection _connection;
    private readonly FakeTimeProvider _time = new(T0);
    private readonly IInboundOriginModerator _origin = Substitute.For<IInboundOriginModerator>();
    private readonly IModerationService _moderation = Substitute.For<IModerationService>();
    private readonly ITwitchModerationApi _twitch = Substitute.For<ITwitchModerationApi>();
    private readonly IMemoryCache _moderatedCache = new MemoryCache(new MemoryCacheOptions());
    private readonly ServiceProvider _services;
    private readonly SpamDefenseHandler _handler;

    public SpamDefenseChatPathStandingTests()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();

        using (AppDbContext db = NewDbContext())
        {
            db.Database.EnsureCreated();
            db.Database.ExecuteSqlRaw("PRAGMA foreign_keys = OFF;");
            db.Channels.Add(
                new Channel
                {
                    Id = Channel,
                    OwnerUserId = Owner,
                    Provider = AuthEnums.Platform.Twitch,
                    ExternalChannelId = "chan-ext",
                    TwitchChannelId = BroadcasterTwitchId,
                    IsOnboarded = true,
                    Name = "chan",
                    NameNormalized = "chan",
                }
            );
            db.Channels.Add(YouTubeChannel(LinkedYouTube, Owner));
            db.Channels.Add(YouTubeChannel(UnlinkedYouTube, Guid.CreateVersion7()));
            db.SaveChanges();
        }

        _origin
            .DeleteMessageAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(InboundModerationOutcome.Done());
        _origin
            .BanUserAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(InboundModerationOutcome.Done());

        IModeratorChatReaders readers = Substitute.For<IModeratorChatReaders>();
        readers.Snapshot().Returns(_ => []);

        _twitch
            .DeleteChatMessageAsOperatorAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success());
        _moderation
            .TimeoutAsync(
                Arg.Any<string>(),
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<int>(),
                Arg.Any<string?>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success(new ModerationActionResult(true, null)));
        _moderation
            .BanAsync(
                Arg.Any<string>(),
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string?>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success(new ModerationActionResult(true, null)));
        _moderation
            .GetAutomodConfigAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(_ =>
                Task.FromResult(
                    Result.Success(
                        new AutomodConfigDto(
                            new AutomodLinkFilterDto(false, []),
                            new AutomodCapsFilterDto(false, 0),
                            new AutomodBannedPhrasesDto(false, []),
                            new AutomodEmoteSpamDto(false, 0),
                            HeatTimeoutSeconds: 600
                        )
                    )
                )
            );

        ServiceCollection services = new();
        services.AddLogging();
        services.AddSingleton<TimeProvider>(_time);
        services.AddSingleton(_moderation);
        services.AddSingleton(_twitch);
        services.AddSingleton(_origin);
        services.AddSingleton(ViolationEscalationDoubles.NotHandled());
        services.AddSingleton(readers);
        services.AddSingleton<IOutboundSanctionAccessor>(new OutboundSanctionAccessor());
        services.AddSingleton<ChatSafetyMeter>();
        services.AddDbContext<AppDbContext>(options => options.UseSqlite(_connection));
        services.AddScoped<IApplicationDbContext>(sp => sp.GetRequiredService<AppDbContext>());
        services.AddScoped<IActingModeratorResolverService, ActingModeratorResolverService>();
        services.AddScoped<SpamDefenseService>(sp =>
            NewSpamDefenseService(sp.GetRequiredService<IApplicationDbContext>())
        );
        services.AddScoped<ISpamDefenseService>(sp => sp.GetRequiredService<SpamDefenseService>());
        services.AddOwnBanUndo();
        services.AddScoped<SpamCampaignReversalExecutor>();
        services.AddScoped<SpamEnforcementExecutor>();
        services.AddScoped<SpamCorrelationService>();
        _services = services.BuildServiceProvider();

        _handler = new SpamDefenseHandler(
            new SpamDefenseRunner(
                _services.GetRequiredService<IServiceScopeFactory>(),
                NullLogger<SpamDefenseRunner>.Instance
            )
        );
    }

    private AppDbContext NewDbContext() =>
        new(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options);

    private SpamDefenseService NewSpamDefenseService(IApplicationDbContext db) =>
        new(
            db,
            _time,
            _moderation,
            new CurrentTenantService(),
            Substitute.For<ITwitchUsersApi>(),
            Substitute.For<IFollowStateService>(),
            new StaffMessageEchoes(db, _time),
            new OperatorModeratedSenders(
                db,
                SpamDefenseServiceTests.NoModeratedChannels(),
                _moderatedCache
            ),
            new ActingModeratorResolverService(db, Substitute.For<IModeratorChatReaders>()),
            OwnBanUndoBuilder.Over(db)
        );

    private static Channel YouTubeChannel(Guid id, Guid ownerUserId) =>
        new()
        {
            Id = id,
            OwnerUserId = ownerUserId,
            Provider = AuthEnums.Platform.YouTube,
            ExternalChannelId = $"UC-{id:N}",
            IsOnboarded = true,
            Name = $"yt-{id:N}",
            NameNormalized = $"yt-{id:N}",
        };

    private Task TurnEnforcementOnAsync() =>
        SaveTwitchSettingsAsync(new SpamDefenseSettings { DryRun = false });

    private async Task SaveTwitchSettingsAsync(SpamDefenseSettings settings)
    {
        using IServiceScope scope = _services.CreateScope();
        Result<SpamDefenseSettings> saved = await scope
            .ServiceProvider.GetRequiredService<SpamDefenseService>()
            .UpdateSettingsAsync(Channel, settings);
        saved.IsSuccess.Should().BeTrue();
    }

    private Task ChatAsync(string userId, bool isSubscriber) =>
        ChatAsync(Channel, AuthEnums.Platform.Twitch, userId, isSubscriber);

    private Task YouTubeChatAsync(Guid channelId, string userId) =>
        ChatAsync(channelId, AuthEnums.Platform.YouTube, userId, isSubscriber: false);

    private Task ChatAsync(Guid channelId, string provider, string userId, bool isSubscriber) =>
        _handler.HandleAsync(
            new ChatMessageReceivedEvent
            {
                BroadcasterId = channelId,
                Provider = provider,
                MessageId = $"msg-{userId}",
                TwitchBroadcasterId = "chan-ext",
                UserId = userId,
                UserDisplayName = userId,
                UserLogin = userId,
                Message = SpamPhrase,
                Fragments = [],
                Badges = [],
                IsSubscriber = isSubscriber,
                IsVip = false,
                IsModerator = false,
                IsBroadcaster = false,
            },
            CancellationToken.None
        );

    private async Task<SpamDetection> StoredDetectionAsync()
    {
        await using AppDbContext db = NewDbContext();
        return await db.SpamDetections.SingleAsync();
    }

    [Fact]
    public async Task AnEstablishedViewerQuotingASpamPhrase_IsNeverDeletedTimedOutOrBanned()
    {
        await TurnEnforcementOnAsync();

        await ChatAsync("sub-regular", isSubscriber: true);

        // The engine saw it (a human reads the flag), and acted on nothing.
        SpamDetection stored = await StoredDetectionAsync();
        stored.Tier.Should().Be(SpamTrustTier.SemiTrusted);
        stored.Outcome.Should().Be(SpamOutcome.Flag);
        stored.WasDryRun.Should().BeFalse();

        await _moderation
            .DidNotReceive()
            .BanAsync(
                Arg.Any<string>(),
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string?>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            );
        await _moderation
            .DidNotReceive()
            .TimeoutAsync(
                Arg.Any<string>(),
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<int>(),
                Arg.Any<string?>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            );
        await _twitch
            .DidNotReceive()
            .DeleteChatMessageAsOperatorAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task TheSamePhraseFromAFreshAccount_IsStillDeletedAndBanned()
    {
        await TurnEnforcementOnAsync();

        await ChatAsync("fresh-account", isSubscriber: false);

        SpamDetection stored = await StoredDetectionAsync();
        stored.Tier.Should().Be(SpamTrustTier.Untrusted);
        stored.Outcome.Should().Be(SpamOutcome.DeleteAndEscalate);

        await _twitch
            .Received(1)
            .DeleteChatMessageAsOperatorAsync(
                Owner,
                BroadcasterTwitchId,
                "msg-fresh-account",
                Arg.Any<CancellationToken>()
            );
        await _moderation
            .Received(1)
            .BanAsync(
                Channel.ToString(),
                Owner,
                "fresh-account",
                Arg.Any<string?>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task ASettingChangedOnTwitch_CountsAtTheNextMessageInTheStreamersYouTubeChat()
    {
        await SaveTwitchSettingsAsync(new SpamDefenseSettings { DryRun = true });
        await YouTubeChatAsync(LinkedYouTube, "yt-before");
        (await StoredDetectionAsync()).WasDryRun.Should().BeTrue();
        _origin.ReceivedCalls().Should().BeEmpty();

        await TurnEnforcementOnAsync();
        await YouTubeChatAsync(LinkedYouTube, "yt-after");

        // The action goes to YouTube and the YouTube channel, and Twitch hears nothing of it.
        await _origin
            .Received(1)
            .DeleteMessageAsync(
                LinkedYouTube,
                AuthEnums.Platform.YouTube,
                "msg-yt-after",
                Arg.Any<CancellationToken>()
            );
        await _origin
            .Received(1)
            .BanUserAsync(
                LinkedYouTube,
                AuthEnums.Platform.YouTube,
                "yt-after",
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            );
        _twitch.ReceivedCalls().Should().BeEmpty();

        await SaveTwitchSettingsAsync(
            new SpamDefenseSettings { IsEnabled = false, DryRun = false }
        );
        await YouTubeChatAsync(LinkedYouTube, "yt-off");

        // The detections stay with the chat they were seen in, and the switched-off engine adds none.
        await using AppDbContext db = NewDbContext();
        List<SpamDetection> stored = await db.SpamDetections.ToListAsync();
        stored.Should().HaveCount(2).And.OnlyContain(row => row.BroadcasterId == LinkedYouTube);
        stored.Should().ContainSingle(row => !row.WasDryRun);
    }

    [Fact]
    public async Task AYouTubeChannelWithoutALinkedOwner_KeepsItsOwnSettings()
    {
        await SaveTwitchSettingsAsync(new SpamDefenseSettings { DryRun = true });

        await YouTubeChatAsync(UnlinkedYouTube, "yt-other");

        // Another streamer's watch-only choice does not hold here: certain spam is still removed.
        (await StoredDetectionAsync())
            .WasDryRun.Should()
            .BeFalse();
        await _origin
            .Received(1)
            .DeleteMessageAsync(
                UnlinkedYouTube,
                AuthEnums.Platform.YouTube,
                "msg-yt-other",
                Arg.Any<CancellationToken>()
            );
    }

    public void Dispose()
    {
        _services.Dispose();
        _moderatedCache.Dispose();
        _connection.Dispose();
    }
}
