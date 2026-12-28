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
using NomNomzBot.Application.Abstractions.Auth;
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
using NomNomzBot.Infrastructure.Moderation.EventHandlers;
using NomNomzBot.Infrastructure.Platform.Auth;
using NomNomzBot.Infrastructure.Platform.Persistence;
using NomNomzBot.Infrastructure.Platform.Security;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Moderation;

/// <summary>
/// A channel that never signed up, where a moderator turned on "remove spam in my name": spam the bot is sure
/// of is removed in that moderator's name, everything less sure is only recorded. Proven on the live chat path:
/// real handler, spam defence, acting-identity resolver and executor over a database; only the platform edges
/// are fakes.
/// </summary>
public class SpamDefenseModeratorYesTests : IDisposable
{
    private static readonly Guid Channel = Guid.Parse("0199c000-0000-7000-8000-0000000000f1");
    private static readonly Guid Owner = Guid.Parse("0199c000-0000-7000-8000-0000000000f2");
    private static readonly Guid Moderator = Guid.Parse("0199c000-0000-7000-8000-0000000000f3");
    private static readonly DateTimeOffset T0 = new(2026, 12, 15, 12, 0, 0, TimeSpan.Zero);
    private const string BroadcasterTwitchId = "700400";

    /// <summary>High confidence from the content, and not a seller's advert: invisible characters.</summary>
    private const string SureSpam = "f\u200Br\u200Bee f\u200Bollows";
    private const string SellerAdvert = "Best viewers with streamboo .com";
    private const string WeakSpam = "promo @someone";

    public enum Yes
    {
        None,
        ForThisChannel,
        ForEveryChannel,
        FromTheStreamer,
    }

    private readonly SqliteConnection _connection;
    private readonly FakeTimeProvider _time = new(T0);
    private readonly IModerationService _moderation = Substitute.For<IModerationService>();
    private readonly ITwitchModerationApi _twitch = Substitute.For<ITwitchModerationApi>();
    private readonly IMemoryCache _moderatedCache = new MemoryCache(new MemoryCacheOptions());
    private readonly ServiceProvider _services;
    private readonly SpamDefenseHandler _handler;

    public SpamDefenseModeratorYesTests()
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
                    IsOnboarded = false,
                    Name = "chan",
                    NameNormalized = "chan",
                }
            );
            db.SaveChanges();
        }

        IModeratorChatReaders readers = Substitute.For<IModeratorChatReaders>();
        readers
            .Snapshot()
            .Returns(_ =>
                [
                    new ModeratorChatReaderStatus(
                        BroadcasterTwitchId,
                        ModeratorChatReaderState.Reading,
                        Moderator,
                        null
                    ),
                ]
            );
        readers.ModeratorsOf(Arg.Any<string>()).Returns(_ => []);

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
        services.AddSingleton(_moderatedCache);
        services.AddSingleton(Substitute.For<ITwitchUsersApi>());
        services.AddSingleton(Substitute.For<IFollowStateService>());
        services.AddSingleton(Substitute.For<IModerationQueueService>());
        services.AddSingleton(Substitute.For<IInboundOriginModerator>());
        services.AddSingleton(SpamDefenseServiceTests.NoModeratedChannels());
        services.AddSingleton(ViolationEscalationDoubles.NotHandled());
        services.AddSingleton(readers);
        services.AddSingleton<IOutboundSanctionAccessor>(new OutboundSanctionAccessor());
        services.AddSingleton<Infrastructure.Moderation.ChatSafety.ChatSafetyMeter>();
        services.AddDbContext<AppDbContext>(o => o.UseSqlite(_connection));
        services.AddScoped<IApplicationDbContext>(sp => sp.GetRequiredService<AppDbContext>());
        services.AddScoped<ICurrentTenantService, CurrentTenantService>();
        services.AddScoped<StaffMessageEchoes>();
        services.AddScoped<OperatorModeratedSenders>();
        services.AddScoped<IActingModeratorResolverService, ActingModeratorResolverService>();
        services.AddScoped<SpamDefenseService>();
        services.AddScoped<ISpamDefenseService>(sp => sp.GetRequiredService<SpamDefenseService>());
        services.AddOwnBanUndo();
        services.AddScoped<SpamCampaignReversalExecutor>();
        services.AddScoped<SpamEnforcementExecutor>();
        services.AddScoped<AccountAgeGateExecutor>();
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

    private async Task SayAsync(Yes yes)
    {
        await using AppDbContext db = NewDbContext();
        switch (yes)
        {
            case Yes.ForThisChannel:
                db.ChannelMemberships.Add(
                    new ChannelMembership
                    {
                        BroadcasterId = Channel,
                        UserId = Moderator,
                        ManagementRole = ManagementRole.Moderator,
                        GrantedAt = T0.UtcDateTime,
                        RemovesSpamInOwnName = true,
                    }
                );
                break;
            case Yes.ForEveryChannel:
                db.Users.Add(
                    new User
                    {
                        Id = Moderator,
                        TwitchUserId = "900900",
                        Username = "amod",
                        UsernameNormalized = "amod",
                        DisplayName = "AMod",
                        RemovesSpamInOwnNameEverywhere = true,
                    }
                );
                break;
            case Yes.FromTheStreamer:
                db.ModeratorMassBanOptIns.Add(
                    new ModeratorMassBanOptIn
                    {
                        OperatorUserId = Moderator,
                        BroadcasterTwitchId = BroadcasterTwitchId,
                        BroadcasterLogin = "chan",
                        Note = "streamer said yes",
                        RecordedAt = T0.UtcDateTime,
                    }
                );
                break;
        }
        await db.SaveChangesAsync();
    }

    private async Task SavePolicyAsync(SpamDefenseSettings settings)
    {
        using IServiceScope scope = _services.CreateScope();
        Result<SpamDefenseSettings> saved = await scope
            .ServiceProvider.GetRequiredService<SpamDefenseService>()
            .UpdateSettingsAsync(Channel, settings);
        saved.IsSuccess.Should().BeTrue();
    }

    private Task ChatAsync(string userId, string text, bool isSubscriber = false) =>
        _handler.HandleAsync(
            new ChatMessageReceivedEvent
            {
                BroadcasterId = Channel,
                MessageId = $"msg-{userId}",
                TwitchBroadcasterId = "chan-ext",
                UserId = userId,
                UserDisplayName = userId,
                UserLogin = userId,
                Message = text,
                Fragments = [],
                Badges = [],
                IsSubscriber = isSubscriber,
                IsVip = false,
                IsModerator = false,
                IsBroadcaster = false,
            },
            CancellationToken.None
        );

    private async Task<SpamDetection> StoredDetectionAsync(string userId)
    {
        await using AppDbContext db = NewDbContext();
        return await db.SpamDetections.SingleAsync(d => d.SubjectPlatformUserId == userId);
    }

    private async Task AssertNothingWasDoneOnThePlatformAsync()
    {
        await _twitch
            .DidNotReceiveWithAnyArgs()
            .DeleteChatMessageAsOperatorAsync(default, default!, default!);
        await _moderation
            .DidNotReceiveWithAnyArgs()
            .TimeoutAsync(default!, default, default!, default);
        await _moderation.DidNotReceiveWithAnyArgs().BanAsync(default!, default, default!);
    }

    [Theory]
    [InlineData(Yes.ForThisChannel)]
    [InlineData(Yes.ForEveryChannel)]
    [InlineData(Yes.FromTheStreamer)]
    public async Task SureSpam_IsDeletedAndTimedOutInTheModeratorsName_ThoughNobodyConfiguredAnything(
        Yes yes
    )
    {
        await SayAsync(yes);

        await ChatAsync("spammer", SureSpam);

        SpamDetection stored = await StoredDetectionAsync("spammer");
        stored.Confidence.Should().Be(SpamConfidence.High);
        stored.Outcome.Should().Be(SpamOutcome.DeleteAndEscalate);
        stored.WasDryRun.Should().BeFalse();
        await _twitch
            .Received(1)
            .DeleteChatMessageAsOperatorAsync(
                Moderator,
                BroadcasterTwitchId,
                "msg-spammer",
                Arg.Any<CancellationToken>()
            );
        await _moderation
            .Received(1)
            .TimeoutAsync(
                Channel.ToString(),
                Moderator,
                "spammer",
                600,
                Arg.Any<string?>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            );
        // Not a ban on the first line: the escalation ladder decides what comes after.
        await _moderation.DidNotReceiveWithAnyArgs().BanAsync(default!, default, default!);
    }

    [Fact]
    public async Task ASellersAdvert_IsStillBannedInTheModeratorsName()
    {
        await SayAsync(Yes.ForThisChannel);

        await ChatAsync("seller", SellerAdvert);

        await _moderation
            .Received(1)
            .BanAsync(
                Channel.ToString(),
                Moderator,
                "seller",
                Arg.Any<string?>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            );
    }

    [Theory]
    [InlineData(SureSpam)]
    [InlineData(SellerAdvert)]
    public async Task WithNoYesOnRecord_NothingIsRemoved_AndTheRecordClaimsNoRemoval(string text)
    {
        await SayAsync(Yes.None);

        await ChatAsync("spammer", text);

        SpamDetection stored = await StoredDetectionAsync("spammer");
        stored.WasDryRun.Should().BeTrue();
        stored.Outcome.Should().Be(SpamOutcome.None);
        stored.WouldHaveBeen.Should().Be(SpamOutcome.DeleteAndEscalate);
        await AssertNothingWasDoneOnThePlatformAsync();
    }

    [Fact]
    public async Task AfterTheYesIsWithdrawn_TheNextSureSpamIsOnlyRecorded()
    {
        await SayAsync(Yes.ForThisChannel);
        await ChatAsync("first", SureSpam);
        await using (AppDbContext db = NewDbContext())
        {
            ChannelMembership membership = await db
                .ChannelMemberships.IgnoreQueryFilters()
                .SingleAsync();
            membership.RemovesSpamInOwnName = false;
            await db.SaveChangesAsync();
        }
        _twitch.ClearReceivedCalls();
        _moderation.ClearReceivedCalls();

        await ChatAsync("second", SureSpam);

        SpamDetection stored = await StoredDetectionAsync("second");
        stored.WasDryRun.Should().BeTrue();
        stored.Outcome.Should().Be(SpamOutcome.None);
        await AssertNothingWasDoneOnThePlatformAsync();
    }

    [Theory]
    [InlineData(WeakSpam, SpamConfidence.Low)]
    // A weak signal lifted to Medium by a link the sender has not earned.
    [InlineData("promo @someone https://example.com", SpamConfidence.Medium)]
    public async Task LessThanSureSpam_IsOnlyRecorded_EvenWithASavedPolicyThatActs(
        string text,
        SpamConfidence confidence
    )
    {
        await SayAsync(Yes.ForThisChannel);
        await SavePolicyAsync(new SpamDefenseSettings { DryRun = false });

        await ChatAsync("maybe", text);

        SpamDetection stored = await StoredDetectionAsync("maybe");
        stored.Confidence.Should().Be(confidence);
        stored.WasDryRun.Should().BeTrue();
        stored.Outcome.Should().Be(SpamOutcome.None);
        await AssertNothingWasDoneOnThePlatformAsync();
    }

    [Fact]
    public async Task AYoungAccountCaughtByTheAgeLimit_IsOnlyRecorded()
    {
        await SayAsync(Yes.ForThisChannel);
        await SavePolicyAsync(new SpamDefenseSettings { DryRun = false, AccountAgeGateDays = 7 });
        await using (AppDbContext db = NewDbContext())
        {
            db.Users.Add(
                new User
                {
                    TwitchUserId = "young",
                    Username = "young",
                    UsernameNormalized = "young",
                    DisplayName = "young",
                    AccountCreatedAt = T0.UtcDateTime.AddDays(-1),
                }
            );
            await db.SaveChangesAsync();
        }

        await ChatAsync("young", "hello everyone");

        SpamDetection stored = await StoredDetectionAsync("young");
        stored.Signals.Should().Be(nameof(ContentSignal.AccountAgeGate));
        stored.WasDryRun.Should().BeTrue();
        stored.Outcome.Should().Be(SpamOutcome.None);
        await AssertNothingWasDoneOnThePlatformAsync();
    }

    [Fact]
    public async Task ASavedWatchOnlyPolicy_IsKept()
    {
        await SayAsync(Yes.ForThisChannel);
        await SavePolicyAsync(new SpamDefenseSettings { DryRun = true });

        await ChatAsync("spammer", SureSpam);

        SpamDetection stored = await StoredDetectionAsync("spammer");
        stored.WasDryRun.Should().BeTrue();
        stored.Outcome.Should().Be(SpamOutcome.None);
        await AssertNothingWasDoneOnThePlatformAsync();
    }

    [Fact]
    public async Task ASignedUpChannelThatConfiguredNothing_StillOnlyWatches()
    {
        await SayAsync(Yes.ForThisChannel);
        await using (AppDbContext db = NewDbContext())
        {
            Channel channel = await db.Channels.SingleAsync();
            channel.IsOnboarded = true;
            await db.SaveChangesAsync();
        }

        await ChatAsync("spammer", SureSpam);

        SpamDetection stored = await StoredDetectionAsync("spammer");
        stored.WasDryRun.Should().BeTrue();
        await AssertNothingWasDoneOnThePlatformAsync();
    }

    [Fact]
    public async Task AViewerWithStanding_IsOnlyFlagged()
    {
        await SayAsync(Yes.ForThisChannel);

        await ChatAsync("subscriber", SureSpam, isSubscriber: true);

        SpamDetection stored = await StoredDetectionAsync("subscriber");
        stored.Outcome.Should().Be(SpamOutcome.Flag);
        await AssertNothingWasDoneOnThePlatformAsync();
    }

    public void Dispose()
    {
        _services.Dispose();
        _moderatedCache.Dispose();
        _connection.Dispose();
    }
}
