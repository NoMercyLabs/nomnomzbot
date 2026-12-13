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
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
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
using NomNomzBot.Domain.Moderation.Enums;
using NomNomzBot.Domain.Moderation.Events;
using NomNomzBot.Domain.Moderation.SpamDefense;
using NomNomzBot.Infrastructure.Moderation;
using NomNomzBot.Infrastructure.Moderation.EventHandlers;
using NomNomzBot.Infrastructure.Platform.Persistence;
using NomNomzBot.Infrastructure.Platform.Security;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Moderation;

/// <summary>
/// Live hole, 2026-12-12 21:59 UTC: a second "Best viewers with streamboo .com" bot, flagged by Twitch as a
/// suspected ban evader (restricted), arrived only as <c>channel.suspicious_user.message</c>. No spam check ran
/// and a human had to ban it. The suspicious-user message now goes through the same defence as chat.
/// </summary>
public sealed class SuspiciousUserSpamDefenseTests : IDisposable
{
    private static readonly Guid Channel = Guid.Parse("0199c000-0000-7000-8000-0000000000e1");
    private static readonly Guid Owner = Guid.Parse("0199c000-0000-7000-8000-0000000000e2");
    private const string BroadcasterTwitchId = "710200";
    private const string SpamText = "Best viewers with streamboo .com";
    private const string BotUserId = "9100771";
    private const string HarmlessUserId = "9100772";

    private readonly SqliteConnection _connection;
    private readonly IModerationService _moderation = Substitute.For<IModerationService>();
    private readonly ITwitchModerationApi _twitch = Substitute.For<ITwitchModerationApi>();
    private readonly ISpamDefenseService _spamDefense = Substitute.For<ISpamDefenseService>();
    private readonly ILowTrustStatusService _statuses = Substitute.For<ILowTrustStatusService>();
    private readonly IModerationQueueService _queue = Substitute.For<IModerationQueueService>();
    private readonly ServiceProvider _services;
    private readonly SuspiciousUserMessageHandler _handler;

    public SuspiciousUserSpamDefenseTests()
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

        _twitch
            .DeleteChatMessageAsOperatorAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Task.FromResult(Result.Success()));
        _moderation
            .BanAsync(
                Arg.Any<string>(),
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string?>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Task.FromResult(Result.Success(new ModerationActionResult(true, null))));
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

        _spamDefense
            .EvaluateAsync(Arg.Any<SpamEvaluationRequest>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                SpamEvaluationRequest request = call.Arg<SpamEvaluationRequest>();
                SpamDecision decision = request.Message switch
                {
                    SpamText => new SpamDecision(
                        SpamOutcome.DeleteAndEscalate,
                        SpamOutcome.DeleteAndEscalate,
                        false,
                        "viewer seller"
                    )
                    {
                        Certain = true,
                    },
                    _ => new SpamDecision(SpamOutcome.None, SpamOutcome.None, false, "ordinary"),
                };
                return Task.FromResult<SpamEvaluationResult?>(
                    new SpamEvaluationResult(
                        decision,
                        SpamConfidence.Zero,
                        SpamTrustTier.Untrusted,
                        [],
                        null,
                        "bestviewerswithstreambooscom",
                        new SpamDefenseSettings()
                    )
                );
            });

        ServiceCollection services = new();
        services.AddLogging();
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton(_moderation);
        services.AddSingleton(_twitch);
        services.AddSingleton(Substitute.For<IInboundOriginModerator>());
        services.AddSingleton(ViolationEscalationDoubles.NotHandled());
        services.AddSingleton(_spamDefense);
        services.AddSingleton(Substitute.For<IModeratorChatReaders>());
        services.AddSingleton<IOutboundSanctionAccessor>(new OutboundSanctionAccessor());
        services.AddSingleton<Infrastructure.Moderation.ChatSafety.ChatSafetyMeter>();
        services.AddDbContext<AppDbContext>(o => o.UseSqlite(_connection));
        services.AddScoped<IApplicationDbContext>(sp => sp.GetRequiredService<AppDbContext>());
        services.AddScoped<IActingModeratorResolverService, ActingModeratorResolverService>();
        services.AddScoped<SpamCampaignReversalExecutor>();
        services.AddScoped<SpamEnforcementExecutor>();
        services.AddScoped<SpamCorrelationService>();
        _services = services.BuildServiceProvider();

        _handler = new SuspiciousUserMessageHandler(
            _statuses,
            _queue,
            new SpamDefenseRunner(
                _services.GetRequiredService<IServiceScopeFactory>(),
                NullLogger<SpamDefenseRunner>.Instance
            )
        );
    }

    public void Dispose()
    {
        _services.Dispose();
        _connection.Dispose();
    }

    private AppDbContext NewDbContext() =>
        new(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options);

    private static SuspiciousUserMessageEvent Restricted(string userId, string text) =>
        new()
        {
            BroadcasterId = Channel,
            UserId = userId,
            UserDisplayName = $"viewer{userId}",
            UserLogin = $"viewer{userId}",
            LowTrustStatus = LowTrustStatuses.Restricted,
            MessageId = $"msg-{userId}",
            Text = text,
            BanEvasionEvaluation = "likely",
        };

    [Fact]
    public async Task ARestrictedChattersSpamLine_IsBannedAndNotLeftForTheModQueue()
    {
        await _handler.HandleAsync(Restricted(BotUserId, SpamText));

        await _moderation
            .Received(1)
            .BanAsync(
                Channel.ToString(),
                Owner,
                BotUserId,
                "viewer seller",
                (string?)null,
                Arg.Any<CancellationToken>()
            );
        await _spamDefense
            .Received(1)
            .EvaluateAsync(
                Arg.Is<SpamEvaluationRequest>(r =>
                    r.PlatformUserId == BotUserId
                    && r.BroadcasterId == Channel
                    && r.Message == SpamText
                    && !r.IsBroadcaster
                    && !r.IsModerator
                    && !r.IsVip
                    && !r.IsSubscriber
                ),
                Arg.Any<CancellationToken>()
            );
        await _queue
            .DidNotReceiveWithAnyArgs()
            .EnqueueHeldMessageAsync(
                default,
                default!,
                default!,
                default!,
                default!,
                default!,
                default,
                default
            );
    }

    private SpamDefenseRunner Runner() =>
        new(
            _services.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<SpamDefenseRunner>.Instance
        );

    private static ChatNotificationEvent Notice(string userId, string text, string type) =>
        new()
        {
            BroadcasterId = Channel,
            ChatterUserId = userId,
            ChatterDisplayName = $"viewer{userId}",
            ChatterLogin = $"viewer{userId}",
            IsAnonymous = false,
            NoticeType = type,
            SystemMessage = "viewer subscribed",
            MessageText = text,
            MessageId = $"notice-{userId}",
        };

    private static ChatUserMessageHeldEvent Held(string userId, string text) =>
        new()
        {
            BroadcasterId = Channel,
            UserId = userId,
            UserDisplayName = $"viewer{userId}",
            UserLogin = $"viewer{userId}",
            MessageId = $"held-{userId}",
            Text = text,
        };

    private async Task AssertBannedAsync(string userId, string reason = "viewer seller") =>
        await _moderation
            .Received(1)
            .BanAsync(
                Channel.ToString(),
                Owner,
                userId,
                reason,
                (string?)null,
                Arg.Any<CancellationToken>()
            );

    private async Task AssertNoBanAsync() =>
        await _moderation
            .DidNotReceiveWithAnyArgs()
            .BanAsync(default!, default, default!, default, default, default);

    [Fact]
    public async Task AResubNoticeCarryingSpamText_IsBanned()
    {
        await new SpamDefenseNoticeHandler(Runner()).HandleAsync(
            Notice(BotUserId, SpamText, "resub")
        );

        await AssertBannedAsync(BotUserId);
    }

    [Fact]
    public async Task AHarmlessResubNotice_AndAnAnnouncement_AreNeverBanned()
    {
        SpamDefenseNoticeHandler handler = new(Runner());

        await handler.HandleAsync(Notice(HarmlessUserId, "thanks for the stream", "resub"));
        await handler.HandleAsync(Notice(BotUserId, SpamText, "announcement"));

        await AssertNoBanAsync();
        handler.Order.Should().BeLessThan(0, "it must run before the feed handlers");
    }

    [Fact]
    public async Task AHeldSpamLine_IsBannedAndNotQueued()
    {
        await new ChatUserMessageHeldQueueHandler(_queue, Runner()).HandleAsync(
            Held(BotUserId, SpamText)
        );

        await AssertBannedAsync(BotUserId);
        await _queue
            .DidNotReceiveWithAnyArgs()
            .EnqueueHeldMessageAsync(
                default,
                default!,
                default!,
                default!,
                default!,
                default!,
                default,
                default
            );
    }

    [Fact]
    public async Task AHeldHarmlessLine_IsNotBannedAndIsQueued()
    {
        await new ChatUserMessageHeldQueueHandler(_queue, Runner()).HandleAsync(
            Held(HarmlessUserId, "good evening everyone")
        );

        await AssertNoBanAsync();
        await _queue
            .Received(1)
            .EnqueueHeldMessageAsync(
                Channel,
                $"held-{HarmlessUserId}",
                HarmlessUserId,
                $"viewer{HarmlessUserId}",
                "good evening everyone",
                "channel_chat",
                Arg.Any<CancellationToken>(),
                ModerationQueueSource.AutoMod
            );
    }

    [Fact]
    public async Task AnAutoModHeldSpamLine_IsBannedDeniedAndNotQueued()
    {
        ITwitchModerationApi twitch = Substitute.For<ITwitchModerationApi>();
        twitch
            .ManageHeldAutoModMessageAsync(default, default!, default)
            .ReturnsForAnyArgs(Result.Success());

        await new AutoModMessageHeldQueueHandler(_queue, Runner(), twitch).HandleAsync(
            AutoModHeld(BotUserId, SpamText)
        );

        await AssertBannedAsync(BotUserId);
        await twitch
            .Received(1)
            .ManageHeldAutoModMessageAsync(
                Channel,
                $"automod-{BotUserId}",
                false,
                Arg.Any<CancellationToken>()
            );
        await _queue
            .DidNotReceiveWithAnyArgs()
            .EnqueueHeldMessageAsync(
                default,
                default!,
                default!,
                default!,
                default!,
                default!,
                default,
                default
            );
    }

    [Fact]
    public async Task AnAutoModHeldHarmlessLine_IsNotBannedNotDeniedAndIsQueued()
    {
        ITwitchModerationApi twitch = Substitute.For<ITwitchModerationApi>();

        await new AutoModMessageHeldQueueHandler(_queue, Runner(), twitch).HandleAsync(
            AutoModHeld(HarmlessUserId, "good evening everyone")
        );

        await AssertNoBanAsync();
        await twitch
            .DidNotReceiveWithAnyArgs()
            .ManageHeldAutoModMessageAsync(default, default!, default);
        await _queue
            .Received(1)
            .EnqueueHeldMessageAsync(
                Channel,
                $"automod-{HarmlessUserId}",
                HarmlessUserId,
                $"viewer{HarmlessUserId}",
                "good evening everyone",
                "swearing",
                Arg.Any<CancellationToken>(),
                ModerationQueueSource.AutoMod
            );
    }

    private static AutoModMessageHeldEvent AutoModHeld(string userId, string text) =>
        new()
        {
            BroadcasterId = Channel,
            UserId = userId,
            UserDisplayName = $"viewer{userId}",
            UserLogin = $"viewer{userId}",
            MessageId = $"automod-{userId}",
            Text = text,
            Category = "swearing",
            Level = 2,
            HeldAt = DateTimeOffset.UtcNow,
        };

    [Fact]
    public async Task ARestrictedChattersHarmlessLine_IsNotBannedAndStillGoesToTheModQueue()
    {
        await _handler.HandleAsync(Restricted(HarmlessUserId, "good evening everyone"));

        await _moderation
            .DidNotReceiveWithAnyArgs()
            .BanAsync(default!, default, default!, default, default, default);
        await _queue
            .Received(1)
            .EnqueueHeldMessageAsync(
                Channel,
                $"msg-{HarmlessUserId}",
                HarmlessUserId,
                $"viewer{HarmlessUserId}",
                "good evening everyone",
                LowTrustStatuses.Restricted,
                Arg.Any<CancellationToken>(),
                ModerationQueueSource.SuspiciousUser
            );
    }
}
