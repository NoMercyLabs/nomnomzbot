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
using NomNomzBot.Infrastructure.Platform.Persistence;
using NomNomzBot.Infrastructure.Platform.Security;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Moderation;

/// <summary>
/// The wiring between the chat handler, the enforcement arm and the campaign record: an account is
/// listed as actioned only when the bot's own ban or timeout succeeded at the platform. Everything else is the
/// real chain over an in-memory database; only the platform edges and the per-message verdict are fakes.
/// </summary>
public class SpamDefenseHandlerCampaignTests : IDisposable
{
    private static readonly Guid Channel = Guid.Parse("0199c000-0000-7000-8000-0000000000d1");
    private static readonly Guid Owner = Guid.Parse("0199c000-0000-7000-8000-0000000000d2");
    private static readonly DateTimeOffset T0 = new(2026, 9, 3, 23, 0, 0, TimeSpan.Zero);
    private const string Skeleton = "bestviewersonbigfollowscom";
    private const string BroadcasterTwitchId = "700200";

    private readonly SqliteConnection _connection;
    private readonly FakeTimeProvider _time = new(T0);
    private readonly IModerationService _moderation = Substitute.For<IModerationService>();
    private readonly ITwitchModerationApi _twitch = Substitute.For<ITwitchModerationApi>();
    private readonly ISpamDefenseService _spamDefense = Substitute.For<ISpamDefenseService>();
    private readonly IModeratorChatReaders _readers = Substitute.For<IModeratorChatReaders>();
    private readonly ServiceProvider _services;
    private readonly SpamDefenseHandler _handler;

    private readonly OutboundSanctionAccessor _sanctions = new();
    private OutboundSanction? _sanctionAtAccountAction;
    private OutboundSanction? _sanctionAtDelete;

    private SpamDecision _decision = new(SpamOutcome.None, SpamOutcome.None, false, "ordinary");
    private bool _accountActionSucceeds = true;
    private string _skeleton = Skeleton;

    public SpamDefenseHandlerCampaignTests()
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

        _readers.Snapshot().Returns(_ => []);

        _twitch
            .DeleteChatMessageAsOperatorAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(_ =>
            {
                _sanctionAtDelete = _sanctions.Current;
                return Task.FromResult(Result.Success());
            });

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
            .Returns(_ => AccountActionAsync());
        _moderation
            .BanAsync(
                Arg.Any<string>(),
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string?>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(_ => AccountActionAsync());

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

        _moderation
            .UnbanAsync(
                Arg.Any<string>(),
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(_ => Task.FromResult(Result.Success(new ModerationActionResult(true, null))));

        _spamDefense
            .EvaluateAsync(Arg.Any<SpamEvaluationRequest>(), Arg.Any<CancellationToken>())
            .Returns(_ =>
                Task.FromResult<SpamEvaluationResult?>(
                    new SpamEvaluationResult(
                        _decision,
                        SpamConfidence.Zero,
                        SpamTrustTier.Untrusted,
                        [],
                        null,
                        _skeleton,
                        new SpamDefenseSettings()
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
        services.AddSingleton(_spamDefense);
        services.AddSingleton(_readers);
        services.AddSingleton<IOutboundSanctionAccessor>(_sanctions);
        services.AddSingleton<Infrastructure.Moderation.ChatSafety.ChatSafetyMeter>();
        services.AddDbContext<AppDbContext>(o => o.UseSqlite(_connection));
        services.AddScoped<IApplicationDbContext>(sp => sp.GetRequiredService<AppDbContext>());
        services.AddScoped<IActingModeratorResolverService, ActingModeratorResolverService>();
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

    /// <summary>The platform's answer to a timeout or a ban, captured under the sanction it ran in.</summary>
    private Task<Result<ModerationActionResult>> AccountActionAsync()
    {
        _sanctionAtAccountAction = _sanctions.Current;
        return Task.FromResult(
            _accountActionSucceeds switch
            {
                true => Result.Success(new ModerationActionResult(true, null)),
                false => Result.Failure<ModerationActionResult>("twitch_unavailable"),
            }
        );
    }

    private async Task AssertNoAccountActionedAsync()
    {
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
    }

    private AppDbContext NewDbContext() =>
        new(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options);

    private Task ChatAsync(string userId) =>
        _handler.HandleAsync(
            new ChatMessageReceivedEvent
            {
                BroadcasterId = Channel,
                MessageId = $"msg-{userId}",
                TwitchBroadcasterId = "chan-ext",
                UserId = userId,
                UserDisplayName = userId,
                UserLogin = userId,
                Message = "best viewers on bigfollows . com",
                Fragments = [],
                Badges = [],
                IsSubscriber = false,
                IsVip = false,
                IsModerator = false,
                IsBroadcaster = false,
            },
            CancellationToken.None
        );

    /// <summary>Twenty strangers qualify the campaign; ten seconds later the action delay has passed.</summary>
    private async Task QualifyCampaignAsync()
    {
        for (int i = 0; i < 20; i++)
            await ChatAsync($"stranger{i}");
        _time.Advance(TimeSpan.FromSeconds(10));
    }

    private SpamCampaignRecord Stored()
    {
        using AppDbContext db = NewDbContext();
        return db.SpamCampaigns.Single();
    }

    [Fact]
    public async Task ADryRunChannel_NeverListsAnAccountAsActioned()
    {
        await QualifyCampaignAsync();
        _decision = new SpamDecision(
            SpamOutcome.None,
            SpamOutcome.DeleteAndEscalate,
            true,
            "would have timed out"
        );

        await ChatAsync("stranger0");

        SpamCampaignRecord record = Stored();
        record.ActionedAccountIds.Should().BeEmpty();
        record.ActionedCount.Should().Be(0);
    }

    /// <summary>
    /// Stoney, 2026-11-17, after anda had to ban a "Best viewers with streamboo .com" bot by hand: "why did anda
    /// have to ban this bot? TURN IT ON!". The verdict was right, but the outbound guard refused the delete and
    /// the ban because nothing named the spam defense as the basis for the write.
    /// </summary>
    [Fact]
    public async Task ASpamVerdict_IsCarriedOutUnderTheChannelsSpamDefenseSanction()
    {
        await QualifyCampaignAsync();
        _decision = new SpamDecision(
            SpamOutcome.DeleteAndEscalate,
            SpamOutcome.DeleteAndEscalate,
            false,
            "campaign member"
        );

        await ChatAsync("stranger0");

        _sanctionAtAccountAction.Should().NotBeNull();
        _sanctionAtDelete.Should().NotBeNull();
        _sanctions.Current.Should().BeNull();
    }

    [Fact]
    public async Task AFailedBan_NeverListsTheAccountAsActioned()
    {
        await QualifyCampaignAsync();
        _decision = new SpamDecision(
            SpamOutcome.DeleteAndEscalate,
            SpamOutcome.DeleteAndEscalate,
            false,
            "campaign member"
        );
        _accountActionSucceeds = false;

        await ChatAsync("stranger0");

        await _moderation
            .Received(1)
            .BanAsync(
                Channel.ToString(),
                Owner,
                "stranger0",
                Arg.Any<string?>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            );
        Stored().ActionedAccountIds.Should().BeEmpty("the platform refused the ban");
    }

    [Fact]
    public async Task ASuccessfulBan_IsTheOnlyThingTheClearedCampaignUndoes()
    {
        await QualifyCampaignAsync();
        _decision = new SpamDecision(
            SpamOutcome.DeleteAndEscalate,
            SpamOutcome.DeleteAndEscalate,
            false,
            "campaign member"
        );
        await ChatAsync("stranger0");

        // stranger1: a human moderator got there first, so the bot's ban is refused and nothing
        // the bot did is on record for them.
        _decision = new SpamDecision(
            SpamOutcome.None,
            SpamOutcome.None,
            false,
            "moderator got there"
        );
        _accountActionSucceeds = false;
        await ChatAsync("stranger1");
        _accountActionSucceeds = true;

        Stored().ActionedAccountIds.Should().Be("stranger0");

        // Fifteen regulars join: the campaign clears and restores what the bot did, nothing more.
        for (int i = 0; i < 15; i++)
            await ChatAsyncAs($"regular{i}", SpamTrustTier.Established);

        await _moderation
            .Received(1)
            .UnbanAsync(
                Channel.ToString(),
                Owner,
                "stranger0",
                SpamCampaignReversalExecutor.SystemActorId,
                Arg.Any<CancellationToken>()
            );
        await _moderation
            .DidNotReceive()
            .UnbanAsync(
                Arg.Any<string>(),
                Arg.Any<Guid>(),
                "stranger1",
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task AQualifiedCampaign_BansItsOwnMemberAtOnce_EvenWhenTheMessageAloneIsHarmless()
    {
        await QualifyCampaignAsync();
        _decision = new SpamDecision(SpamOutcome.None, SpamOutcome.None, false, "ordinary");

        await ChatAsync("stranger0");

        await _moderation
            .Received(1)
            .BanAsync(
                Channel.ToString(),
                Owner,
                "stranger0",
                Arg.Is<string?>(reason => (reason ?? string.Empty).Contains("campaign")),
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
            .Received(1)
            .DeleteChatMessageAsOperatorAsync(
                Owner,
                BroadcasterTwitchId,
                "msg-stranger0",
                Arg.Any<CancellationToken>()
            );
        Stored().ActionedAccountIds.Should().Be("stranger0");
        await _spamDefense
            .Received(1)
            .RecordCampaignEscalationAsync(
                Arg.Is<SpamEvaluationRequest>(r => r.PlatformUserId == "stranger0"),
                Arg.Any<SpamEvaluationResult>(),
                Arg.Is<SpamDecision>(d =>
                    d.Outcome == SpamOutcome.DeleteAndEscalate
                    && d.WouldHaveBeen == SpamOutcome.DeleteAndEscalate
                    && !d.IsDryRun
                    && d.Certain
                ),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task AnEstablishedMemberOfTheCohort_IsNeverEscalated()
    {
        for (int i = 0; i < 20; i++)
            await ChatAsync($"stranger{i}");
        await ChatAsyncAs("regular0", SpamTrustTier.Established);
        _time.Advance(TimeSpan.FromSeconds(10));

        await ChatAsyncAs("regular0", SpamTrustTier.Established);

        await AssertNoAccountActionedAsync();
        await _twitch
            .DidNotReceive()
            .DeleteChatMessageAsOperatorAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                "msg-regular0",
                Arg.Any<CancellationToken>()
            );
        await _spamDefense
            .DidNotReceive()
            .RecordCampaignEscalationAsync(
                Arg.Any<SpamEvaluationRequest>(),
                Arg.Any<SpamEvaluationResult>(),
                Arg.Any<SpamDecision>(),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task ADryRunChannel_RecordsTheCampaignEscalationButActsOnNothing()
    {
        await QualifyCampaignAsync();
        _decision = new SpamDecision(SpamOutcome.None, SpamOutcome.None, true, "dry run");

        await ChatAsync("stranger0");

        await AssertNoAccountActionedAsync();
        await _twitch
            .DidNotReceive()
            .DeleteChatMessageAsOperatorAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                "msg-stranger0",
                Arg.Any<CancellationToken>()
            );
        Stored().ActionedAccountIds.Should().BeEmpty();
        await _spamDefense
            .Received(1)
            .RecordCampaignEscalationAsync(
                Arg.Any<SpamEvaluationRequest>(),
                Arg.Any<SpamEvaluationResult>(),
                Arg.Is<SpamDecision>(d =>
                    d.IsDryRun
                    && d.Outcome == SpamOutcome.None
                    && d.WouldHaveBeen == SpamOutcome.DeleteAndEscalate
                ),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task AMemberWhoPostsSomethingElse_IsNotEscalated_PresenceIsNotEvidence()
    {
        await QualifyCampaignAsync();
        _skeleton = "somethingelseentirely";

        await ChatAsync("stranger0");

        await AssertNoAccountActionedAsync();
        await _spamDefense
            .DidNotReceive()
            .RecordCampaignEscalationAsync(
                Arg.Any<SpamEvaluationRequest>(),
                Arg.Any<SpamEvaluationResult>(),
                Arg.Any<SpamDecision>(),
                Arg.Any<CancellationToken>()
            );
    }

    private Task ChatAsyncAs(string userId, SpamTrustTier tier)
    {
        _spamDefense
            .EvaluateAsync(
                Arg.Is<SpamEvaluationRequest>(r => r.PlatformUserId == userId),
                Arg.Any<CancellationToken>()
            )
            .Returns(_ =>
                Task.FromResult<SpamEvaluationResult?>(
                    new SpamEvaluationResult(
                        new SpamDecision(SpamOutcome.None, SpamOutcome.None, false, "regular"),
                        SpamConfidence.Zero,
                        tier,
                        [],
                        null,
                        Skeleton,
                        new SpamDefenseSettings()
                    )
                )
            );
        return ChatAsync(userId);
    }

    public void Dispose()
    {
        _services.Dispose();
        _connection.Dispose();
    }
}
