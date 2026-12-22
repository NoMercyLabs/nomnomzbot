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
using NomNomzBot.Domain.Moderation.SpamDefense;

namespace NomNomzBot.Domain.Tests.Moderation.SpamDefense;

public class SpamEnforcementCampaignTests
{
    public static TheoryData<SpamTrustTier> UnshieldedTiers() =>
        [SpamTrustTier.Untrusted, SpamTrustTier.Newcomer, SpamTrustTier.Known];

    // A long-time follower pasting the spam as a joke is a person, not a seller (Stoney, 2026-12-13).
    public static TheoryData<SpamTrustTier> ShieldedTiers() =>
        [
            SpamTrustTier.Regular,
            SpamTrustTier.SemiTrusted,
            SpamTrustTier.Trusted,
            SpamTrustTier.Established,
        ];

    [Theory]
    [MemberData(nameof(ShieldedTiers))]
    public void ACertainSellerAdvert_FromAViewerWithStanding_NeverTouchesTheAccount(
        SpamTrustTier tier
    )
    {
        SpamDecision decision = SpamEnforcement.Decide(
            SpamConfidence.High,
            tier,
            dryRun: false,
            certain: true
        );

        decision.TouchesAccount.Should().BeFalse();
    }

    [Theory]
    [MemberData(nameof(UnshieldedTiers))]
    public void ACampaignMember_BelowStanding_IsEscalated_EvenWhenTheMessageAloneIsHarmless(
        SpamTrustTier tier
    )
    {
        SpamDecision perMessage = SpamEnforcement.Decide(SpamConfidence.Zero, tier, dryRun: false);

        SpamDecision escalated = SpamEnforcement.EscalateForCampaign(perMessage, tier);

        escalated.Outcome.Should().Be(SpamOutcome.DeleteAndEscalate);
        escalated.WouldHaveBeen.Should().Be(SpamOutcome.DeleteAndEscalate);
        escalated.IsDryRun.Should().BeFalse();
        escalated.TouchesAccount.Should().BeTrue();
        escalated.Certain.Should().BeTrue("a confirmed campaign's own message is banned at once");
        escalated.Reason.Should().Contain("campaign").And.Contain("banned");
    }

    [Theory]
    [MemberData(nameof(UnshieldedTiers))]
    public void ADryRunCampaignEscalation_ActsOnNothing_ButRecordsWhatWouldHaveHappened(
        SpamTrustTier tier
    )
    {
        SpamDecision perMessage = SpamEnforcement.Decide(SpamConfidence.Zero, tier, dryRun: true);

        SpamDecision escalated = SpamEnforcement.EscalateForCampaign(perMessage, tier);

        escalated.Outcome.Should().Be(SpamOutcome.None);
        escalated.WouldHaveBeen.Should().Be(SpamOutcome.DeleteAndEscalate);
        escalated.IsDryRun.Should().BeTrue();
        escalated.TouchesAccount.Should().BeFalse();
    }

    [Theory]
    [MemberData(nameof(ShieldedTiers))]
    public void AViewerWithStanding_IsNeverEscalatedByACampaign(SpamTrustTier tier)
    {
        SpamDecision perMessage = SpamEnforcement.Decide(SpamConfidence.Zero, tier, dryRun: false);

        SpamDecision escalated = SpamEnforcement.EscalateForCampaign(perMessage, tier);

        escalated.Should().Be(perMessage);
        escalated.TouchesAccount.Should().BeFalse();
    }

    [Fact]
    public void ADecisionThatAlreadyEscalates_IsRaisedToAConfirmedBan()
    {
        SpamDecision perMessage = SpamEnforcement.Decide(
            SpamConfidence.High,
            SpamTrustTier.Untrusted,
            dryRun: false
        );

        SpamDecision escalated = SpamEnforcement.EscalateForCampaign(
            perMessage,
            SpamTrustTier.Untrusted
        );

        escalated.Outcome.Should().Be(SpamOutcome.DeleteAndEscalate);
        escalated.Certain.Should().BeTrue("the campaign confirms what the line alone suspected");
        escalated.Reason.Should().Contain("campaign");
    }
}
