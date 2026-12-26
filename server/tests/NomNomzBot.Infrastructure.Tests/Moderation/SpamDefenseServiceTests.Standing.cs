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

using System.Text.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NomNomzBot.Application.Chat.Services;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Moderation.Dtos;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Domain.Chat.Entities;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Moderation.Entities;
using NomNomzBot.Domain.Moderation.SpamDefense;
using NomNomzBot.Infrastructure.Moderation;
using NomNomzBot.Infrastructure.Platform.Persistence;
using NSubstitute;
using Record = NomNomzBot.Domain.Platform.Entities.Record;

namespace NomNomzBot.Infrastructure.Tests.Moderation;

/// <summary>
/// What a person's past punishments, their standing and the age of their account do to a verdict.
/// </summary>
public partial class SpamDefenseServiceTests
{
    private const string Regular = "regular-1";
    private const string OwnerTwitchId = "owner-twitch";
    private const string WeakSignal = "promo @someone";

    private static readonly Guid StandingOwner = Guid.Parse("0199c000-0000-7000-8000-0000000000d2");

    private static readonly SpamTrustTier[] BelowRegular =
    [
        SpamTrustTier.Untrusted,
        SpamTrustTier.Newcomer,
        SpamTrustTier.Known,
    ];

    // ---- Upheld strikes -------------------------------------------------------------------------

    private Guid SeedRegular(
        string platformUserId = Regular,
        string provider = AuthEnums.Platform.Twitch
    )
    {
        SeedHistory(platformUserId, days: 40, perDay: 10);
        using AppDbContext db = NewDbContext();
        Channel channel = db.Channels.Single(row => row.Id == Channel);
        channel.TwitchChannelId = OwnerTwitchId;
        User user = new()
        {
            Id = Guid.CreateVersion7(),
            TwitchUserId = (provider == AuthEnums.Platform.Twitch) switch
            {
                true => platformUserId,
                false => null,
            },
            Username = platformUserId,
            UsernameNormalized = platformUserId,
            DisplayName = platformUserId,
        };
        db.Users.Add(user);
        if (provider != AuthEnums.Platform.Twitch)
        {
            db.UserIdentities.Add(
                new UserIdentity
                {
                    UserId = user.Id,
                    Provider = provider,
                    ProviderUserId = platformUserId,
                    ProviderUsername = platformUserId,
                }
            );
            foreach (ChatMessage line in db.ChatMessages.Where(m => m.UserId == platformUserId))
                line.Provider = provider;
        }

        db.SaveChanges();
        return user.Id;
    }

    private void SeedAction(
        Guid subject,
        string actionType,
        TimeSpan age,
        string moderator = "mod-twitch",
        Guid? broadcasterId = null,
        string platformUserId = Regular,
        string? provider = AuthEnums.Platform.Twitch
    )
    {
        using AppDbContext db = NewDbContext();
        db.ModerationHistoryEntries.Add(
            new ModerationHistoryEntry
            {
                BroadcasterId = broadcasterId ?? Channel,
                SubjectUserId = subject,
                SubjectTwitchUserId = platformUserId,
                Provider = provider,
                ActionType = actionType,
                ModeratorTwitchUserId = moderator,
                OccurredAt = Now.UtcDateTime - age,
            }
        );
        db.SaveChanges();
    }

    private void SeedRemoval(Action<SpamDetection>? change = null)
    {
        using AppDbContext db = NewDbContext();
        SpamDetection detection = AutomaticDetection(
            Channel,
            Regular,
            "Viewer",
            Now.UtcDateTime.AddDays(-1)
        );
        detection.Outcome = SpamOutcome.DeleteAndQueue;
        change?.Invoke(detection);
        db.SpamDetections.Add(detection);
        db.SaveChanges();
    }

    private async Task<SpamTrustTier> TierOfAsync(
        string platformUserId = Regular,
        string provider = AuthEnums.Platform.Twitch
    )
    {
        await using AppDbContext db = NewDbContext();
        return await NewService(db)
            .ResolveTrustTierAsync(Channel, provider, platformUserId, "Viewer", false, false);
    }

    [Theory]
    [InlineData("ban")]
    [InlineData("timeout")]
    [InlineData("automod_denied")]
    public async Task APunishmentByAModeratorYesterday_PutsARegularBelowRegular(string actionType)
    {
        Guid subject = SeedRegular();
        SeedAction(subject, actionType, TimeSpan.FromDays(1));

        (await TierOfAsync()).Should().BeOneOf(BelowRegular);
    }

    [Fact]
    public async Task ARegularStruckYesterday_IsTimedOutOrBannedForSpam_NotOnlyFlagged()
    {
        Guid subject = SeedRegular();
        SeedAction(subject, "ban", TimeSpan.FromDays(1));
        await ConfigureAsync(new SpamDefenseSettings { DryRun = false });

        SpamEvaluationResult result = await EvaluateAsync(Message(FlaggableText, Regular));

        result.Decision.Outcome.Should().Be(SpamOutcome.DeleteAndEscalate);
    }

    [Fact]
    public async Task ASpamRemovalByTheBotYesterday_PutsARegularBelowRegular()
    {
        SeedRegular();
        SeedRemoval();

        (await TierOfAsync()).Should().BeOneOf(BelowRegular);
    }

    [Fact]
    public async Task AMessageAModeratorDeletedOnTheDashboard_CountsAsAStrike()
    {
        SeedRegular();
        await using (AppDbContext db = NewDbContext())
        {
            ChatMessage line = await db.ChatMessages.FirstAsync(m => m.UserId == Regular);
            line.DeletedAt = Now.UtcDateTime.AddDays(-1);
            db.Records.Add(
                new Record
                {
                    BroadcasterId = Channel,
                    RecordType = "chat_action",
                    Data = JsonSerializer.Serialize(
                        new { Action = "message_deleted", MessageId = line.Id }
                    ),
                    UserId = Guid.NewGuid().ToString(),
                }
            );
            await db.SaveChangesAsync();
        }

        (await TierOfAsync()).Should().BeOneOf(BelowRegular);
    }

    [Fact]
    public async Task ADeletedMessageNobodyIsOnRecordFor_IsNoStrike()
    {
        SeedRegular();
        await using (AppDbContext db = NewDbContext())
        {
            ChatMessage line = await db.ChatMessages.FirstAsync(m => m.UserId == Regular);
            line.DeletedAt = Now.UtcDateTime.AddDays(-1);
            await db.SaveChangesAsync();
        }

        (await TierOfAsync()).Should().Be(SpamTrustTier.Established);
    }

    [Fact]
    public async Task ATimeoutSignedByTheChannelOwner_MayBeAGame_AndIsNoStrike()
    {
        Guid subject = SeedRegular();
        SeedAction(subject, "timeout", TimeSpan.FromDays(1), moderator: OwnerTwitchId);

        (await TierOfAsync()).Should().Be(SpamTrustTier.Established);
    }

    [Fact]
    public async Task ABanThatWasLifted_IsNoStrike()
    {
        Guid subject = SeedRegular();
        SeedAction(subject, "ban", TimeSpan.FromDays(2));
        SeedAction(subject, "unban", TimeSpan.FromDays(1));

        (await TierOfAsync()).Should().Be(SpamTrustTier.Established);
    }

    [Fact]
    public async Task AnUnban_LiftsOnlyTheLatestAction_AnEarlierPunishmentStillCounts()
    {
        Guid subject = SeedRegular();
        SeedAction(subject, "timeout", TimeSpan.FromDays(20));
        SeedAction(subject, "ban", TimeSpan.FromDays(2));
        SeedAction(subject, "unban", TimeSpan.FromDays(1));

        (await TierOfAsync()).Should().BeOneOf(BelowRegular);
    }

    [Fact]
    public async Task APunishmentInAnotherChannel_IsNoStrikeHere()
    {
        Guid subject = SeedRegular();
        SeedAction(subject, "ban", TimeSpan.FromDays(1), broadcasterId: Guid.NewGuid());

        (await TierOfAsync()).Should().Be(SpamTrustTier.Established);
    }

    [Fact]
    public async Task APunishmentOlderThanTheStrikeFreeWindow_NoLongerCounts()
    {
        Guid subject = SeedRegular();
        SeedAction(subject, "ban", TimeSpan.FromDays(181));

        (await TierOfAsync()).Should().Be(SpamTrustTier.Established);
    }

    [Theory]
    [InlineData("dry run")]
    [InlineData("overturned")]
    [InlineData("newcomer limit")]
    public async Task ARemovalThatDidNotStand_IsNoStrike(string kind)
    {
        SeedRegular();
        SeedRemoval(detection =>
        {
            detection.WasDryRun = kind == "dry run";
            detection.OverturnedAt = (kind == "overturned") switch
            {
                true => Now.UtcDateTime,
                false => null,
            };
            if (kind == "newcomer limit")
                detection.Signals = nameof(ContentSignal.AccountAgeGate);
        });

        (await TierOfAsync()).Should().Be(SpamTrustTier.Established);
    }

    [Fact]
    public async Task APunishmentWithoutAKnownPlatform_IsNoStrike()
    {
        Guid subject = SeedRegular();
        SeedAction(subject, "ban", TimeSpan.FromDays(1), provider: null);

        (await TierOfAsync()).Should().Be(SpamTrustTier.Established);
    }

    [Theory]
    [InlineData(AuthEnums.Platform.Kick, true)]
    [InlineData(AuthEnums.Platform.Twitch, false)]
    [InlineData(null, false)]
    public async Task AKickBan_IsLiftedOnlyByADashboardUnbanOfTheKickPerson(
        string? unbanPlatform,
        bool isLifted
    )
    {
        Guid subject = SeedRegular("4242", AuthEnums.Platform.Kick);
        SeedAction(
            subject,
            "ban",
            TimeSpan.FromDays(2),
            platformUserId: "4242",
            provider: AuthEnums.Platform.Kick
        );

        (await TierOfAsync("4242", AuthEnums.Platform.Kick)).Should().BeOneOf(BelowRegular);

        await using (AppDbContext db = NewDbContext())
        {
            db.Records.Add(
                new Record
                {
                    BroadcasterId = Channel,
                    RecordType = "moderation_action",
                    Data = JsonSerializer.Serialize(
                        new
                        {
                            Action = "unban",
                            TargetUserId = "4242",
                            Provider = unbanPlatform,
                        },
                        // Spaced as Postgres writes a row that its migration changed.
                        new JsonSerializerOptions { WriteIndented = true }
                    ),
                    UserId = Channel.ToString(),
                    CreatedAt = Now.UtcDateTime.AddDays(-1),
                }
            );
            await db.SaveChangesAsync();
        }

        ((await TierOfAsync("4242", AuthEnums.Platform.Kick)) == SpamTrustTier.Established)
            .Should()
            .Be(isLifted);
    }

    // ---- Standing for text outside chat ---------------------------------------------------------

    [Theory]
    [InlineData(CommunityStanding.Subscriber, null)]
    [InlineData(CommunityStanding.Vip, null)]
    [InlineData(CommunityStanding.Artist, "1000")]
    [InlineData(CommunityStanding.Everyone, null)]
    public async Task ASpamRewardText_BansOnlyASenderWithoutStanding(
        CommunityStanding standing,
        string? subTier
    )
    {
        await ConfigureAsync(new SpamDefenseSettings { DryRun = false });
        await using AppDbContext db = NewDbContext();
        Channel channel = await db.Channels.SingleAsync(row => row.Id == Channel);
        channel.OwnerUserId = StandingOwner;
        channel.IsOnboarded = true;
        channel.TwitchChannelId = OwnerTwitchId;
        User sender = new()
        {
            Id = Guid.CreateVersion7(),
            TwitchUserId = "sender-1",
            Username = "sender",
            UsernameNormalized = "sender",
            DisplayName = "Sender",
        };
        db.Users.Add(sender);
        db.ChannelCommunityStandings.Add(
            new ChannelCommunityStanding
            {
                BroadcasterId = Channel,
                UserId = sender.Id,
                Standing = standing,
                SubTier = subTier,
            }
        );
        await db.SaveChangesAsync();

        IModerationService moderation = Substitute.For<IModerationService>();
        moderation
            .BanAsync(
                Arg.Any<string>(),
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string?>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success(new ModerationActionResult(true, null)));
        IModeratorChatReaders readers = Substitute.For<IModeratorChatReaders>();
        readers.Snapshot().Returns(_ => []);
        ViewerTextSpamGate gate = new(
            db,
            NewService(db),
            new SpamEnforcementExecutor(
                new ActingModeratorResolverService(db, readers),
                moderation,
                Substitute.For<ITwitchModerationApi>(),
                Substitute.For<IInboundOriginModerator>(),
                ViolationEscalationDoubles.NotHandled(),
                NullLogger<SpamEnforcementExecutor>.Instance
            ),
            NullLogger<ViewerTextSpamGate>.Instance
        );

        bool blocked = await gate.BlocksAsync(
            new ViewerTextEntry(
                Channel,
                AuthEnums.Platform.Twitch,
                "redemption-1",
                "sender-1",
                "sender",
                "Sender",
                "best viewers on bigfollows . com"
            ),
            CancellationToken.None
        );

        bool hasStanding = standing != CommunityStanding.Everyone;
        blocked.Should().Be(!hasStanding);
        await moderation
            .Received(hasStanding ? 0 : 1)
            .BanAsync(
                Channel.ToString(),
                StandingOwner,
                "sender-1",
                Arg.Any<string?>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            );
        await moderation
            .DidNotReceiveWithAnyArgs()
            .TimeoutAsync(default!, default, default!, default);
    }

    // ---- Account age and join bursts ------------------------------------------------------------

    private void SeedReturningViewer(string userId, int accountAgeDays)
    {
        SeedChat(userId, "viewer", "hello", TimeSpan.FromDays(1));
        using AppDbContext db = NewDbContext();
        db.Users.Add(
            new User
            {
                Id = Guid.CreateVersion7(),
                TwitchUserId = userId,
                Username = userId,
                UsernameNormalized = userId,
                DisplayName = userId,
                AccountCreatedAt = Now.UtcDateTime.AddDays(-accountAgeDays),
            }
        );
        db.SaveChanges();
    }

    private async Task StartJoinBurstAsync(ChatterJoinBurstTracker joinBursts)
    {
        await WarmUpJoinBaselineAsync(joinBursts);
        for (int i = 0; i < 5; i++)
            await EvaluateNewcomerAsync(joinBursts, $"wave-{i}", "hello there");
    }

    [Fact]
    public async Task ANewAccountsWeakSignal_ScoresHigherDuringAJoinBurstThanOutsideOne()
    {
        await ConfigureAsync(new SpamDefenseSettings { DryRun = false });
        SeedReturningViewer("young", accountAgeDays: 20);
        SeedReturningViewer("old", accountAgeDays: 1100);
        ChatterJoinBurstTracker joinBursts = new();

        SpamEvaluationResult calm = await EvaluateNewcomerAsync(joinBursts, "young", WeakSignal);
        await StartJoinBurstAsync(joinBursts);
        SpamEvaluationResult young = await EvaluateNewcomerAsync(joinBursts, "young", WeakSignal);
        SpamEvaluationResult old = await EvaluateNewcomerAsync(joinBursts, "old", WeakSignal);

        calm.Confidence.Should().Be(SpamConfidence.Low);
        young.Confidence.Should().Be(SpamConfidence.Medium);
        young.Decision.Outcome.Should().Be(SpamOutcome.DeleteAndQueue);
        old.Confidence.Should().Be(SpamConfidence.Low);
    }

    [Fact]
    public async Task AVeryNewAccountsWeakSignal_IsHeld_AndNeverTouchesTheAccount()
    {
        await ConfigureAsync(new SpamDefenseSettings { DryRun = false });
        SeedReturningViewer("brand-new", accountAgeDays: 3);

        SpamEvaluationResult result = await EvaluateAsync(Message(WeakSignal, "brand-new"));

        result.Decision.Outcome.Should().Be(SpamOutcome.DeleteAndQueue);
        result.Decision.TouchesAccount.Should().BeFalse();
    }

    [Fact]
    public async Task ASubscriberOnANewAccount_KeepsAWeakSignalAsAFlag()
    {
        await ConfigureAsync(new SpamDefenseSettings { DryRun = false });
        SeedReturningViewer("new-sub", accountAgeDays: 3);

        SpamEvaluationResult result = await EvaluateAsync(
            Message(WeakSignal, "new-sub", isSubscriber: true)
        );

        result.Confidence.Should().Be(SpamConfidence.Low);
    }

    [Fact]
    public async Task ACleanLineFromANewAccountDuringABurst_ScoresNothing()
    {
        await ConfigureAsync(new SpamDefenseSettings { DryRun = false });
        SeedReturningViewer("brand-new", accountAgeDays: 3);
        ChatterJoinBurstTracker joinBursts = new();
        await StartJoinBurstAsync(joinBursts);

        SpamEvaluationResult result = await EvaluateNewcomerAsync(
            joinBursts,
            "brand-new",
            "what a nice stream"
        );

        result.Confidence.Should().Be(SpamConfidence.Zero);
        result.Decision.Outcome.Should().Be(SpamOutcome.None);
    }
}
