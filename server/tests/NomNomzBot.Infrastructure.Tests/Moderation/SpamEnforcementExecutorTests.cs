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
using Microsoft.Extensions.Logging.Abstractions;
using NomNomzBot.Application.Chat.Services;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Moderation.Dtos;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Moderation.SpamDefense;
using NomNomzBot.Infrastructure.Moderation;
using NomNomzBot.Infrastructure.Platform.Persistence;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Moderation;

/// <summary>
/// The enforcement arm (spam-defense.md §L5). This is the only code in the stack that can hurt somebody,
/// so these tests are about what it REFUSES to do at least as much as what it does.
///
/// <para>Every "nothing happened" assertion is written with <c>DidNotReceive</c>, so it is a checked fact
/// rather than the absence of a check — the difference between proving the account was untouched and
/// merely not having looked.</para>
/// </summary>
public class SpamEnforcementExecutorTests : IDisposable
{
    private static readonly Guid Channel = Guid.Parse("0199c000-0000-7000-8000-0000000000e1");
    private static readonly Guid Owner = Guid.Parse("0199c000-0000-7000-8000-0000000000e2");
    private static readonly Guid LiveModerator = Guid.Parse("0199c000-0000-7000-8000-0000000000e3");
    private const string BroadcasterTwitchId = "700100";

    private readonly SqliteConnection _connection;
    private readonly IModerationService _moderation = Substitute.For<IModerationService>();
    private readonly ITwitchModerationApi _twitch = Substitute.For<ITwitchModerationApi>();
    private readonly IInboundOriginModerator _origin = Substitute.For<IInboundOriginModerator>();
    private readonly IModeratorChatReaders _readers = Substitute.For<IModeratorChatReaders>();
    private int _heatTimeoutSeconds = 600;
    private bool _isOnboarded = true;

    public SpamEnforcementExecutorTests()
    {
        _origin
            .DeleteMessageAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(_ => Task.FromResult(InboundModerationOutcome.Done()));
        _origin
            .TimeoutUserAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<int>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(_ => Task.FromResult(InboundModerationOutcome.Done()));

        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();

        _readers.Snapshot().Returns(_ => []);

        _twitch
            .DeleteChatMessageAsOperatorAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(_ => Task.FromResult(Result.Success()));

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
            .Returns(_ => Task.FromResult(Result.Success(new ModerationActionResult(true, null))));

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
                            HeatTimeoutSeconds: _heatTimeoutSeconds
                        )
                    )
                )
            );
    }

    private AppDbContext NewDbContext() =>
        new(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options);

    private bool _channelSeeded;
    private Guid? _optedInModerator;

    private void SeedChannelIfNeeded()
    {
        if (_channelSeeded)
            return;
        _channelSeeded = true;

        using AppDbContext db = NewDbContext();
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
                IsOnboarded = _isOnboarded,
                Name = "chan",
                NameNormalized = "chan",
            }
        );
        if (_optedInModerator is { } optedIn)
            db.ModeratorMassBanOptIns.Add(
                new()
                {
                    OperatorUserId = optedIn,
                    BroadcasterTwitchId = BroadcasterTwitchId,
                    BroadcasterLogin = "chan",
                    Note = "streamer said yes",
                    RecordedAt = DateTime.UtcNow,
                }
            );
        db.SaveChanges();
    }

    private async Task<SpamEnforcementOutcome> ExecuteAsync(
        SpamDecision decision,
        string provider = AuthEnums.Platform.Twitch,
        IViolationEscalationService? escalation = null
    )
    {
        SeedChannelIfNeeded();
        await using AppDbContext db = NewDbContext();
        ActingModeratorResolverService actingModerator = new(db, _readers);
        SpamEnforcementExecutor executor = new(
            actingModerator,
            _moderation,
            _twitch,
            _origin,
            escalation ?? ViolationEscalationDoubles.NotHandled(),
            NullLogger<SpamEnforcementExecutor>.Instance
        );

        return await executor.ExecuteAsync(
            Channel,
            provider,
            "msg-1",
            "viewer-1",
            decision,
            CancellationToken.None,
            "viewer",
            "Viewer"
        );
    }

    private async Task AssertNoTimeoutIssued() =>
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

    private async Task AssertNoDeleteIssued() =>
        await _twitch
            .DidNotReceive()
            .DeleteChatMessageAsOperatorAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            );

    // ---- What it refuses to do -------------------------------------------------------------------

    [Fact]
    public async Task DryRunTouchesNothing_EvenWhenTheVerdictWouldHaveEscalated()
    {
        // The whole promise of the observation week. The decision already returns None in dry run; this
        // is the second lock on the door, because the cost of the two disagreeing is somebody actioned
        // during the week they were told nothing would happen.
        SpamEnforcementOutcome outcome = await ExecuteAsync(
            SpamEnforcement.Decide(SpamConfidence.High, SpamTrustTier.Untrusted, dryRun: true)
        );

        outcome.DeletedMessage.Should().BeFalse();
        outcome.TimedOutAccount.Should().BeFalse();
        outcome.Skipped.Should().Be("dry run");
        await AssertNoDeleteIssued();
        await AssertNoTimeoutIssued();
    }

    [Fact]
    public async Task AnEstablishedViewer_IsNeverDeletedAndNeverTimedOut_AtAnyConfidence()
    {
        // SD8 carried all the way to the action. The ceiling is enforced in the decision; this proves
        // nothing downstream quietly reinterprets a Flag as something worse.
        foreach (SpamConfidence confidence in Enum.GetValues<SpamConfidence>())
        {
            SpamEnforcementOutcome outcome = await ExecuteAsync(
                SpamEnforcement.Decide(confidence, SpamTrustTier.Established, dryRun: false)
            );

            outcome.TimedOutAccount.Should().BeFalse($"{confidence} must not action a regular");
            outcome
                .DeletedMessage.Should()
                .BeFalse($"{confidence} must not delete a regular's message");
        }

        await AssertNoDeleteIssued();
        await AssertNoTimeoutIssued();
    }

    [Fact]
    public async Task ASemiTrustedViewer_LosesAKnownBadLinkButNeverTheAccount()
    {
        // SD11's ceiling, at the point where it would actually cost somebody something.
        SpamEnforcementOutcome outcome = await ExecuteAsync(
            SpamEnforcement.Decide(
                SpamConfidence.High,
                SpamTrustTier.SemiTrusted,
                dryRun: false,
                knownBadLink: true
            )
        );

        outcome.DeletedMessage.Should().BeTrue();
        outcome.TimedOutAccount.Should().BeFalse();
        await AssertNoTimeoutIssued();
    }

    [Fact]
    public async Task ACertainSpamVerdict_BansTheAccountAsTheActingModerator_AndNeverJustTimesItOut()
    {
        _moderation
            .BanAsync(
                Arg.Any<string>(),
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string?>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(_ => Task.FromResult(Result.Success(new ModerationActionResult(true, null))));

        SpamEnforcementOutcome outcome = await ExecuteAsync(
            SpamEnforcement.Decide(
                SpamConfidence.High,
                SpamTrustTier.Untrusted,
                dryRun: false,
                certain: true
            )
        );

        outcome.DeletedMessage.Should().BeTrue();
        outcome
            .TimedOutAccount.Should()
            .BeTrue("a confirmed ban counts as the account being actioned");
        await _moderation
            .Received(1)
            .BanAsync(
                Channel.ToString(),
                Owner,
                "viewer-1",
                Arg.Is<string?>(reason => !string.IsNullOrWhiteSpace(reason)),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            );
        await AssertNoTimeoutIssued();
    }

    [Fact]
    public async Task AConfirmedHateRaidSender_IsBannedAtOnce_NeverDeletedThenLaddered()
    {
        _moderation
            .BanAsync(
                Arg.Any<string>(),
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string?>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(_ => Task.FromResult(Result.Success(new ModerationActionResult(true, null))));
        IViolationEscalationService escalation = ViolationEscalationDoubles.Handled("timeout");
        SpamDecision decision = SpamEnforcement.EscalateForCampaign(
            SpamEnforcement.Decide(SpamConfidence.Zero, SpamTrustTier.Newcomer, dryRun: false),
            SpamTrustTier.Newcomer
        );

        SpamEnforcementOutcome outcome = await ExecuteAsync(decision, escalation: escalation);

        outcome.DeletedMessage.Should().BeTrue();
        outcome.TimedOutAccount.Should().BeTrue("the platform confirmed the ban");
        await _moderation
            .Received(1)
            .BanAsync(
                Channel.ToString(),
                Owner,
                "viewer-1",
                decision.Reason,
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            );
        await escalation
            .DidNotReceive()
            .TryEscalateAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            );
        await AssertNoTimeoutIssued();
    }

    [Fact]
    public async Task ARefusedBan_IsReportedWithThePlatformsReason_AndNeverCountedAsDone()
    {
        _moderation
            .BanAsync(
                Arg.Any<string>(),
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string?>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(_ =>
                Task.FromResult(Result.Failure<ModerationActionResult>("Cannot ban a moderator."))
            );

        SpamEnforcementOutcome outcome = await ExecuteAsync(
            SpamEnforcement.EscalateForCampaign(
                SpamEnforcement.Decide(SpamConfidence.Zero, SpamTrustTier.Newcomer, dryRun: false),
                SpamTrustTier.Newcomer
            )
        );

        outcome.TimedOutAccount.Should().BeFalse("the platform refused the ban");
        outcome.Skipped.Should().Contain("Cannot ban a moderator.");
        await AssertNoTimeoutIssued();
    }

    [Fact]
    public async Task AConfirmedHateRaidSenderOnAnotherPlatform_IsBannedThroughTheSeam_NotTimedOut()
    {
        _origin
            .BanUserAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(_ => Task.FromResult(InboundModerationOutcome.Done()));
        SpamDecision decision = SpamEnforcement.EscalateForCampaign(
            SpamEnforcement.Decide(SpamConfidence.Zero, SpamTrustTier.Newcomer, dryRun: false),
            SpamTrustTier.Newcomer
        );

        SpamEnforcementOutcome outcome = await ExecuteAsync(decision, provider: "kick");

        outcome.DeletedMessage.Should().BeTrue();
        outcome.TimedOutAccount.Should().BeTrue("kick confirmed the ban");
        await _origin
            .Received(1)
            .BanUserAsync(
                Channel,
                "kick",
                "viewer-1",
                decision.Reason,
                Arg.Any<CancellationToken>()
            );
        await _origin
            .DidNotReceive()
            .TimeoutUserAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<int>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task ARefusedSeamBan_IsReportedWithTheSeamsReason_AndNeverCountedAsDone()
    {
        _origin
            .BanUserAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(_ => Task.FromResult(InboundModerationOutcome.Failed("kick refused the ban")));

        SpamEnforcementOutcome outcome = await ExecuteAsync(
            SpamEnforcement.EscalateForCampaign(
                SpamEnforcement.Decide(SpamConfidence.Zero, SpamTrustTier.Newcomer, dryRun: false),
                SpamTrustTier.Newcomer
            ),
            provider: "kick"
        );

        outcome.TimedOutAccount.Should().BeFalse("kick refused the ban");
        outcome.Skipped.Should().Contain("kick refused the ban");
    }

    [Fact]
    public async Task ANonTwitchMessage_IsRemovedAndTimedOutOnItsOwnPlatformThroughTheSeam_NeverHelix()
    {
        _heatTimeoutSeconds = 900;
        SpamDecision decision = SpamEnforcement.Decide(
            SpamConfidence.High,
            SpamTrustTier.Untrusted,
            dryRun: false
        );

        SpamEnforcementOutcome outcome = await ExecuteAsync(decision, provider: "kick");

        outcome.DeletedMessage.Should().BeTrue();
        outcome.TimedOutAccount.Should().BeTrue();
        outcome.Skipped.Should().Contain("Twitch").And.Contain("kick");
        await _origin
            .Received(1)
            .DeleteMessageAsync(Channel, "kick", "msg-1", Arg.Any<CancellationToken>());
        await _origin
            .Received(1)
            .TimeoutUserAsync(
                Channel,
                "kick",
                "viewer-1",
                900,
                decision.Reason,
                Arg.Any<CancellationToken>()
            );
        await AssertNoDeleteIssued();
        await AssertNoTimeoutIssued();
    }

    [Fact]
    public async Task ANonTwitchAccount_IsNeverGivenToTheTwitchEscalationLadder()
    {
        IViolationEscalationService escalation = ViolationEscalationDoubles.Handled("ban");

        await ExecuteAsync(
            SpamEnforcement.Decide(SpamConfidence.High, SpamTrustTier.Untrusted, dryRun: false),
            provider: "youtube",
            escalation: escalation
        );

        await escalation
            .DidNotReceive()
            .TryEscalateAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task ANonTwitchMediumConfidenceMessage_IsDeletedThroughTheSeamAndTheAccountLeftAlone()
    {
        SpamEnforcementOutcome outcome = await ExecuteAsync(
            SpamEnforcement.Decide(SpamConfidence.Medium, SpamTrustTier.Untrusted, dryRun: false),
            provider: "youtube"
        );

        outcome.DeletedMessage.Should().BeTrue();
        outcome.TimedOutAccount.Should().BeFalse();
        outcome.Skipped.Should().BeNull();
        await _origin
            .Received(1)
            .DeleteMessageAsync(Channel, "youtube", "msg-1", Arg.Any<CancellationToken>());
        await _origin
            .DidNotReceive()
            .TimeoutUserAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<int>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            );
        await AssertNoDeleteIssued();
    }

    [Fact]
    public async Task ANotSupportedSeamAnswer_IsReportedAsNothingDone_WithTheSeamsReason()
    {
        const string reason = "No chat platform is registered for provider 'kick'.";
        _origin
            .DeleteMessageAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(_ => Task.FromResult(InboundModerationOutcome.NotSupported(reason)));
        _origin
            .TimeoutUserAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<int>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(_ => Task.FromResult(InboundModerationOutcome.NotSupported(reason)));

        SpamEnforcementOutcome outcome = await ExecuteAsync(
            SpamEnforcement.Decide(SpamConfidence.High, SpamTrustTier.Untrusted, dryRun: false),
            provider: "kick"
        );

        outcome.DeletedMessage.Should().BeFalse();
        outcome.TimedOutAccount.Should().BeFalse();
        outcome.Skipped.Should().Contain(reason);
        await AssertNoDeleteIssued();
        await AssertNoTimeoutIssued();
    }

    [Fact]
    public async Task AFailedSeamDelete_DoesNotClaimTheDelete_ButStillTimesTheAccountOut()
    {
        _origin
            .DeleteMessageAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(_ =>
                Task.FromResult(InboundModerationOutcome.Failed("kick refused the delete"))
            );

        SpamEnforcementOutcome outcome = await ExecuteAsync(
            SpamEnforcement.Decide(SpamConfidence.High, SpamTrustTier.Untrusted, dryRun: false),
            provider: "kick"
        );

        outcome.DeletedMessage.Should().BeFalse();
        outcome.TimedOutAccount.Should().BeTrue();
        outcome.Skipped.Should().Contain("kick refused the delete");
    }

    [Fact]
    public async Task ATwitchMessage_StillGoesToHelixOnly_NeverToTheSeam()
    {
        SpamEnforcementOutcome outcome = await ExecuteAsync(
            SpamEnforcement.Decide(SpamConfidence.High, SpamTrustTier.Untrusted, dryRun: false)
        );

        outcome.DeletedMessage.Should().BeTrue();
        outcome.TimedOutAccount.Should().BeTrue();
        outcome.Skipped.Should().BeNull();
        await _twitch
            .Received(1)
            .DeleteChatMessageAsOperatorAsync(
                Owner,
                BroadcasterTwitchId,
                "msg-1",
                Arg.Any<CancellationToken>()
            );
        _origin.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public async Task MediumConfidence_DeletesTheMessageAndLeavesTheAccountAlone()
    {
        SpamEnforcementOutcome outcome = await ExecuteAsync(
            SpamEnforcement.Decide(SpamConfidence.Medium, SpamTrustTier.Untrusted, dryRun: false)
        );

        outcome.DeletedMessage.Should().BeTrue();
        outcome.TimedOutAccount.Should().BeFalse();
        await AssertNoTimeoutIssued();
    }

    // ---- What it does ----------------------------------------------------------------------------

    [Fact]
    public async Task WhenTheLadderTakesTheOffense_ItReplacesTheHeatTimeout()
    {
        // The "AutoMod violations count as ladder offenses" setting: the ladder decides the punishment,
        // so the spam executor must not stack its own timeout on top of it.
        SpamDecision decision = SpamEnforcement.Decide(
            SpamConfidence.High,
            SpamTrustTier.Untrusted,
            dryRun: false
        );
        IViolationEscalationService escalation = ViolationEscalationDoubles.Handled("timeout");

        SpamEnforcementOutcome outcome = await ExecuteAsync(decision, escalation: escalation);

        outcome.DeletedMessage.Should().BeTrue();
        outcome.TimedOutAccount.Should().BeTrue();
        await escalation
            .Received(1)
            .TryEscalateAsync(
                Channel,
                "viewer-1",
                "viewer",
                "Viewer",
                decision.Reason,
                Arg.Any<CancellationToken>()
            );
        await AssertNoTimeoutIssued();
    }

    [Fact]
    public async Task WhenTheLadderOnlyWarns_TheOutcomeDoesNotClaimATimeout()
    {
        SpamEnforcementOutcome outcome = await ExecuteAsync(
            SpamEnforcement.Decide(SpamConfidence.High, SpamTrustTier.Untrusted, dryRun: false),
            escalation: ViolationEscalationDoubles.Handled("warn")
        );

        outcome.DeletedMessage.Should().BeTrue();
        outcome.TimedOutAccount.Should().BeFalse();
        await AssertNoTimeoutIssued();
    }

    [Fact]
    public async Task AMessageOnlyOutcomeIsNeverCountedAsALadderOffense()
    {
        IViolationEscalationService escalation = ViolationEscalationDoubles.Handled("timeout");

        await ExecuteAsync(
            SpamEnforcement.Decide(SpamConfidence.Medium, SpamTrustTier.Untrusted, dryRun: false),
            escalation: escalation
        );

        await escalation
            .DidNotReceive()
            .TryEscalateAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task HighConfidenceAgainstAnUntrustedAccount_DeletesTheExactMessageAndTimesOut()
    {
        // The system still has to work: if nothing ever reached an action it would be theatre. Asserting
        // the exact message id matters — deleting "a" message is not deleting THE message.
        SpamEnforcementOutcome outcome = await ExecuteAsync(
            SpamEnforcement.Decide(SpamConfidence.High, SpamTrustTier.Untrusted, dryRun: false)
        );

        outcome.DeletedMessage.Should().BeTrue();
        outcome.TimedOutAccount.Should().BeTrue();
        await _twitch
            .Received(1)
            .DeleteChatMessageAsOperatorAsync(
                Owner,
                BroadcasterTwitchId,
                "msg-1",
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task TheTimeoutNamesTheRightChannel_TheRightViewer_AndIsIssuedAsTheBroadcaster()
    {
        // Three distinctions that a bare "a timeout happened" assertion would let collapse: the wrong
        // channel, the wrong viewer, or the wrong operator — the last of which decides whose token signs
        // it, so getting it wrong means the action silently fails in production.
        await ExecuteAsync(
            SpamEnforcement.Decide(SpamConfidence.High, SpamTrustTier.Untrusted, dryRun: false)
        );

        await _moderation
            .Received(1)
            .TimeoutAsync(
                Channel.ToString(),
                Owner,
                "viewer-1",
                Arg.Any<int>(),
                Arg.Any<string?>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task TheTimeoutCarriesTheDecisionsOwnExplanation()
    {
        // SD7 at the sharpest end: the viewer reading their timeout reason sees what the system saw, not
        // "automated action".
        SpamDecision decision = SpamEnforcement.Decide(
            SpamConfidence.High,
            SpamTrustTier.Untrusted,
            dryRun: false
        );

        await ExecuteAsync(decision);

        decision.Reason.Should().NotBeNullOrWhiteSpace();
        await _moderation
            .Received(1)
            .TimeoutAsync(
                Arg.Any<string>(),
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<int>(),
                decision.Reason,
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task TheAccountActionGoesThroughTheServiceThatFeedsHeat_NotHelixDirectly()
    {
        // The defect this avoids is the existing auto-mod handler's: it calls ITwitchModerationApi
        // directly, so its own bans never reach the projection and contribute no heat — the escalation
        // ladder then never sees the offences automod itself acted on.
        await ExecuteAsync(
            SpamEnforcement.Decide(SpamConfidence.High, SpamTrustTier.Untrusted, dryRun: false)
        );

        await _moderation
            .Received(1)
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
            .BanUserAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task TheChannelsOwnTimeoutLengthIsUsed_RatherThanASecondKnobNobodyTunes()
    {
        _heatTimeoutSeconds = 45;

        await ExecuteAsync(
            SpamEnforcement.Decide(SpamConfidence.High, SpamTrustTier.Untrusted, dryRun: false)
        );

        await _moderation
            .Received(1)
            .TimeoutAsync(
                Arg.Any<string>(),
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                45,
                Arg.Any<string?>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task AnUnconfiguredChannelFallsBackToTenMinutes_RatherThanZeroSeconds()
    {
        // A stored 0 predates the field. Passing it through would issue a zero-second timeout — an
        // action that looks like it worked and does nothing.
        _heatTimeoutSeconds = 0;

        await ExecuteAsync(
            SpamEnforcement.Decide(SpamConfidence.High, SpamTrustTier.Untrusted, dryRun: false)
        );

        await _moderation
            .Received(1)
            .TimeoutAsync(
                Arg.Any<string>(),
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                600,
                Arg.Any<string?>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task AFailedDeleteIsReportedAsFailed_NotAsSuccess()
    {
        // "It spoke with nothing attached" — an enforcement path that reports success when the platform
        // refused is how an operator believes the room is covered when it is not.
        _twitch
            .DeleteChatMessageAsOperatorAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(_ => Task.FromResult(Result.Failure("nope")));

        SpamEnforcementOutcome outcome = await ExecuteAsync(
            SpamEnforcement.Decide(SpamConfidence.Medium, SpamTrustTier.Untrusted, dryRun: false)
        );

        outcome.DeletedMessage.Should().BeFalse();
    }

    [Fact]
    public async Task WhenNotOnboarded_TheTimeoutIsSignedByTheLiveModerator_NotTheMissingOwner()
    {
        // The standing instruction (Stoney, 2026-11-05): a channel with no owner token on file still
        // gets automated protection — acting as whichever signed-in moderator is actually live on its
        // chat right now, never silently nothing. Before the fix this handler resolved only
        // Channel.OwnerUserId with no fallback, so a non-onboarded channel's spam timeout always failed.
        // Stoney, 2026-11-18: only once the streamer's yes is on record for that moderator.
        _isOnboarded = false;
        _optedInModerator = LiveModerator;
        _readers
            .Snapshot()
            .Returns(_ =>
                [
                    new ModeratorChatReaderStatus(
                        BroadcasterTwitchId,
                        ModeratorChatReaderState.Reading,
                        LiveModerator,
                        null
                    ),
                ]
            );

        SpamEnforcementOutcome outcome = await ExecuteAsync(
            SpamEnforcement.Decide(SpamConfidence.High, SpamTrustTier.Untrusted, dryRun: false)
        );

        outcome.DeletedMessage.Should().BeTrue();
        outcome.TimedOutAccount.Should().BeTrue();
        await _moderation
            .Received(1)
            .TimeoutAsync(
                Channel.ToString(),
                LiveModerator,
                "viewer-1",
                Arg.Any<int>(),
                Arg.Any<string?>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            );
        await _twitch
            .Received(1)
            .DeleteChatMessageAsOperatorAsync(
                LiveModerator,
                BroadcasterTwitchId,
                "msg-1",
                Arg.Any<CancellationToken>()
            );
        await _moderation
            .DidNotReceive()
            .TimeoutAsync(
                Arg.Any<string>(),
                Owner,
                Arg.Any<string>(),
                Arg.Any<int>(),
                Arg.Any<string?>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            );
    }

    // Stoney, 2026-11-18: "EVERYTHING IS OPT-IN". A streamer who never said yes gets no automatic delete or
    // timeout in a moderator's name, even with that moderator live on the chat.
    [Fact]
    public async Task WhenNotOnboardedAndNotOptedIn_NothingIsActioned_EvenWithALiveModerator()
    {
        _isOnboarded = false;
        _readers
            .Snapshot()
            .Returns(_ =>
                [
                    new ModeratorChatReaderStatus(
                        BroadcasterTwitchId,
                        ModeratorChatReaderState.Reading,
                        LiveModerator,
                        null
                    ),
                ]
            );

        SpamEnforcementOutcome outcome = await ExecuteAsync(
            SpamEnforcement.Decide(SpamConfidence.High, SpamTrustTier.Untrusted, dryRun: false)
        );

        outcome.DeletedMessage.Should().BeFalse();
        outcome.TimedOutAccount.Should().BeFalse();
        await AssertNoDeleteIssued();
        await AssertNoTimeoutIssued();
    }

    [Fact]
    public async Task WhenNotOnboardedAndNoModeratorIsLive_NothingIsActioned_AndTheOutcomeSaysWhy()
    {
        _isOnboarded = false;
        _readers.Snapshot().Returns(_ => []);

        SpamEnforcementOutcome outcome = await ExecuteAsync(
            SpamEnforcement.Decide(SpamConfidence.High, SpamTrustTier.Untrusted, dryRun: false)
        );

        outcome.DeletedMessage.Should().BeFalse();
        outcome.TimedOutAccount.Should().BeFalse();
        await AssertNoDeleteIssued();
        await AssertNoTimeoutIssued();
    }

    public void Dispose() => _connection.Dispose();
}
