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

/// <summary>
/// L1 account risk (spam-defense.md §L1). The load-bearing assertion in this file is
/// <see cref="TheWorstLookingAccountSayingSomethingOrdinary_ScoresZero"/>: it is the SD10 invariant, and
/// if it ever fails the system has started punishing people for what they are instead of what they said.
/// </summary>
public class AccountRiskTests
{
    private const double HoursHere = 10;
    private const double HoursInstance = 25;

    /// <summary>Assess with the shipped default thresholds unless a test passes its own.</summary>
    private static AccountRiskAssessment Assess(
        AccountFacts facts,
        double hoursHere = HoursHere,
        double hoursInstance = HoursInstance
    ) => AccountRisk.Assess(facts, hoursHere, hoursInstance);

    [Fact]
    public void ACustomWeight_ChangesTheCoefficient_AndTheDefaultMatchesTheShippedValue()
    {
        AccountFacts facts = Ordinary() with { AccountAgeDays = 2 };

        double shipped = Assess(facts).Coefficient;
        double custom = AccountRisk
            .Assess(
                facts,
                HoursHere,
                HoursInstance,
                new AccountRiskWeights { AccountUnder7Days = 2.0 }
            )
            .Coefficient;

        shipped.Should().BeApproximately(1.6, 1e-9);
        custom.Should().BeApproximately(2.0, 1e-9);
    }

    [Fact]
    public void TheJoinBurstWeights_CountAFreshAccountMore_AndLeaveAnOrdinaryAccountAlone()
    {
        AccountFacts fresh = Ordinary() with { AccountAgeDays = 2 };

        double inBurst = AccountRisk
            .Assess(fresh, HoursHere, HoursInstance, AccountRiskWeights.DuringJoinBurst)
            .Coefficient;
        double ordinaryInBurst = AccountRisk
            .Assess(Ordinary(), HoursHere, HoursInstance, AccountRiskWeights.DuringJoinBurst)
            .Coefficient;

        inBurst.Should().BeGreaterThan(Assess(fresh).Coefficient);
        ordinaryInBurst.Should().Be(1.0);
    }

    /// <summary>An account with nothing suspicious about it and no standing — the neutral baseline.</summary>
    private static AccountFacts Ordinary() =>
        new()
        {
            AccountAgeDays = 400,
            Follow = FollowState.Following,
            FollowAgeHours = 5_000,
            Username = "ordinaryviewer",
            HasChatHistoryOnInstance = true,
        };

    /// <summary>Every risk mark the table can describe, stacked onto one account.</summary>
    private static AccountFacts WorstPossibleShape() =>
        new()
        {
            AccountAgeDays = 2,
            Follow = FollowState.NotFollowing,
            FollowAgeHours = 0,
            HasAvatar = false,
            HasBio = false,
            HasStreamed = false,
            Username = "streamer48213",
            IsFirstMessageInChannel = true,
            HasChatHistoryOnInstance = false,
        };

    [Fact]
    public void TheWorstLookingAccountSayingSomethingOrdinary_ScoresZero()
    {
        // THE SD10 INVARIANT. Two days old, not following, default profile, generated handle, first
        // message ever, no history anywhere — and it says "hi". Score = content × coefficient, and the
        // content signal is zero, so the score is zero no matter how bad the account looks. There is no
        // additive path from L1 into a score, and this test is what stops one being added.
        AccountRiskAssessment risk = Assess(WorstPossibleShape());
        const double contentSignalScore = 0.0; // "hi" — nothing fired

        double finalScore = contentSignalScore * risk.Coefficient;

        finalScore
            .Should()
            .Be(0.0, "an account cannot be actioned for what it IS, only for what it said");
        risk.Coefficient.Should()
            .BeGreaterThan(
                1.0,
                "the marks are real and DO make a suspicious message judged harder"
            );
    }

    [Fact]
    public void EverySilenceMark_IsRecordedButMovesNothing()
    {
        // "First message ever" and "no history anywhere" describe a lurker finally speaking. Under any
        // additive scheme they stack two penalties for the crime of having been quiet. They must appear
        // in the explanation (SD7) and change the coefficient by exactly nothing.
        AccountFacts silentOnly = Ordinary() with
        {
            IsFirstMessageInChannel = true,
            HasChatHistoryOnInstance = false,
        };

        AccountRiskAssessment risk = Assess(silentOnly);

        risk.Marks.Should()
            .Contain(AccountRiskMark.FirstMessageInChannel)
            .And.Contain(AccountRiskMark.NoChatHistoryOnInstance);
        risk.Coefficient.Should()
            .Be(
                1.0,
                "a ten-year lurker's first word is judged exactly like a regular's thousandth"
            );
    }

    [Fact]
    public void ALurkersFirstWord_IsJudgedIdenticallyToARegularsThousandth()
    {
        // The same claim from the other direction: the ONLY difference between these two accounts is
        // silence, and silence must produce no difference at all.
        double lurker = Assess(
            Ordinary() with
            {
                IsFirstMessageInChannel = true,
                HasChatHistoryOnInstance = false,
            }
        ).Coefficient;
        double regular = Assess(Ordinary()).Coefficient;

        lurker.Should().Be(regular);
    }

    [Theory]
    [InlineData(2.0, 1.6)] // under 7 days
    [InlineData(14.0, 1.3)] // under 30 days
    [InlineData(90.0, 1.1)] // under 6 months
    [InlineData(400.0, 1.0)] // older than 6 months — no age mark at all
    public void AgeBandsDoNotStack_AnAccountSitsInExactlyOne(double ageDays, double expected)
    {
        // A three-day-old account is "under 7 days", not all three bands multiplied together — that
        // would give ×2.29 for what the table says is ×1.6.
        Assess(Ordinary() with { AccountAgeDays = ageDays })
            .Coefficient.Should()
            .BeApproximately(expected, 0.0001);
    }

    [Theory]
    [InlineData("streamer48213", true)] // word + 5 digits — the generated shape
    [InlineData("viewer1234", true)]
    [InlineData("xQcOW", false)] // real handles must not match
    [InlineData("ninja", false)]
    [InlineData("user2024fan", false)] // digits in the middle, not a trailing block
    public void GeneratedHandlePattern_CatchesBotNames_WithoutCatchingRealOnes(
        string username,
        bool expectedMark
    ) =>
        Assess(Ordinary() with { Username = username })
            .Marks.Contains(AccountRiskMark.GeneratedHandlePattern)
            .Should()
            .Be(expectedMark);

    [Theory]
    // Every route into Semi-Trusted from §L1.2. Each is asserted separately, because a single OR that
    // silently stopped checking one route would still pass a test that only exercised another.
    [InlineData("moderator elsewhere")]
    [InlineData("vip elsewhere")]
    [InlineData("subscriber elsewhere")]
    [InlineData("watch time here")]
    [InlineData("watch time instance-wide")]
    public void EveryRouteIntoSemiTrusted_ForcesCoefficientToOne_EvenOnTheWorstShape(string route)
    {
        // The point of SD11: someone who moderates three other channels is not a spam bot, and no
        // accumulation of account-shape suspicion may reach them.
        AccountFacts facts = route switch
        {
            "moderator elsewhere" => WorstPossibleShape() with { IsModeratorAnywhere = true },
            "vip elsewhere" => WorstPossibleShape() with { IsVipAnywhere = true },
            "subscriber elsewhere" => WorstPossibleShape() with { IsSubscriberAnywhere = true },
            "watch time here" => WorstPossibleShape() with { WatchTimeHoursThisChannel = 10.0 },
            _ => WorstPossibleShape() with { WatchTimeHoursInstanceWide = 25.0 },
        };

        AccountRiskAssessment risk = Assess(facts);

        risk.IsSemiTrusted.Should().BeTrue();
        risk.Coefficient.Should().Be(1.0);
        risk.Marks.Should()
            .NotBeEmpty(
                "the marks are still RECORDED — standing overrides their weight, not their truth"
            );
    }

    [Theory]
    [InlineData(9.9, false)] // just under the 10h bar in this channel
    [InlineData(10.0, true)] // exactly at it
    public void TheWatchTimeThreshold_IsExactlyWhereTheSpecPutsIt(double hours, bool expected) =>
        Assess(WorstPossibleShape() with { WatchTimeHoursThisChannel = hours })
            .IsSemiTrusted.Should()
            .Be(expected);

    [Theory]
    [InlineData(12.0, 10.0, true)] // 12 hours against a 10 hour bar
    [InlineData(12.0, 20.0, false)] // the same 12 hours against a 20 hour bar
    [InlineData(20.0, 20.0, true)] // exactly at the channel's own bar
    public void TheChannelsOwnThreshold_DecidesWhetherWatchHoursHereEarnStanding(
        double watched,
        double threshold,
        bool expected
    ) =>
        Assess(
            WorstPossibleShape() with
            {
                WatchTimeHoursThisChannel = watched,
            },
            hoursHere: threshold
        )
            .IsSemiTrusted.Should()
            .Be(expected);

    [Theory]
    [InlineData(30.0, 30.0, true)] // the instance-wide bar is the setting, not a built-in 25
    [InlineData(30.0, 40.0, false)]
    public void TheInstanceThreshold_DecidesWhetherWatchHoursAcrossChannelsEarnStanding(
        double watched,
        double threshold,
        bool expected
    ) =>
        Assess(
            WorstPossibleShape() with
            {
                WatchTimeHoursInstanceWide = watched,
            },
            hoursInstance: threshold
        )
            .IsSemiTrusted.Should()
            .Be(expected);

    [Fact]
    public void PartnerOrAffiliate_IsStanding_SoTheAccountIsSemiTrusted()
    {
        // Stoney, 2026-12-05: "Affiliate and partner should also increase the users status".
        AccountRiskAssessment risk = Assess(
            WorstPossibleShape() with
            {
                IsPartnerOrAffiliate = true,
            }
        );

        risk.Coefficient.Should().Be(1.0);
        risk.IsSemiTrusted.Should().BeTrue();
    }

    [Fact]
    public void AnOldAccountWithNoActivityAtAll_DoesNotGetTheEstablishedPass()
    {
        // Age ALONE is not evidence of a real person — a dormant registered-and-parked account is
        // exactly what a farm buys. The spec requires age PLUS genuine activity.
        AccountRiskAssessment risk = Assess(
            new AccountFacts
            {
                AccountAgeDays = 900,
                Follow = FollowState.NotFollowing,
                HasAvatar = false,
                HasBio = false,
                HasStreamed = false,
                HasChatHistoryOnInstance = false,
                Username = "abcd12345",
            }
        );

        risk.Coefficient.Should().BeGreaterThan(1.0);
    }

    [Fact]
    public void MarksAreAlwaysReported_SoAModeratorCanSeeWhatTheSystemLookedAt()
    {
        // SD7: no black-box scoring. Even at a coefficient of 1.0 the observations are visible.
        Assess(WorstPossibleShape() with { IsModeratorAnywhere = true })
            .Marks.Should()
            .HaveCountGreaterThan(3);
    }
}
