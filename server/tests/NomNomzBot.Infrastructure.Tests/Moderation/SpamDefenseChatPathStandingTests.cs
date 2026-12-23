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

    private readonly SqliteConnection _connection;
    private readonly FakeTimeProvider _time = new(T0);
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
            db.SaveChanges();
        }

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
        services.AddSingleton(Substitute.For<IInboundOriginModerator>());
        services.AddSingleton(ViolationEscalationDoubles.NotHandled());
        services.AddSingleton(readers);
        services.AddSingleton<IOutboundSanctionAccessor>(new OutboundSanctionAccessor());
        services.AddSingleton<Infrastructure.Moderation.ChatSafety.ChatSafetyMeter>();
        services.AddDbContext<AppDbContext>(o => o.UseSqlite(_connection));
        services.AddScoped<IApplicationDbContext>(sp => sp.GetRequiredService<AppDbContext>());
        services.AddScoped<IActingModeratorResolverService, ActingModeratorResolverService>();
        services.AddScoped<SpamDefenseService>(sp =>
            NewSpamDefenseService(sp.GetRequiredService<IApplicationDbContext>())
        );
        services.AddScoped<ISpamDefenseService>(sp => sp.GetRequiredService<SpamDefenseService>());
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
            new ActingModeratorResolverService(db, Substitute.For<IModeratorChatReaders>())
        );

    private async Task TurnEnforcementOnAsync()
    {
        using IServiceScope scope = _services.CreateScope();
        Result<SpamDefenseSettings> saved = await scope
            .ServiceProvider.GetRequiredService<SpamDefenseService>()
            .UpdateSettingsAsync(Channel, new SpamDefenseSettings { DryRun = false });
        saved.IsSuccess.Should().BeTrue();
    }

    private Task ChatAsync(string userId, bool isSubscriber) =>
        _handler.HandleAsync(
            new ChatMessageReceivedEvent
            {
                BroadcasterId = Channel,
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

    public void Dispose()
    {
        _services.Dispose();
        _moderatedCache.Dispose();
        _connection.Dispose();
    }
}
