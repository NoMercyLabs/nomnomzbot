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
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Moderation.Dtos;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Application.Rewards.Dtos;
using NomNomzBot.Application.Rewards.Services;
using NomNomzBot.Infrastructure.Rewards.PipelineActions;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Rewards.PipelineActions;

/// <summary>
/// Proves the redemption status actions operate on the TRIGGERING redemption through the SAME
/// <see cref="IRewardService.SetRedemptionStatusAsync"/> path the dashboard uses: fulfill sends FULFILLED,
/// refund sends CANCELED, the seeded <c>{redemption.id}</c> variable is honored when the context property is
/// absent (the generic event-response path), a non-redemption trigger is a typed failure that never reaches
/// the service, and a no-longer-pending redemption's service refusal surfaces as the action's failure.
/// </summary>
public sealed class RedemptionStatusActionsTests
{
    private static readonly Guid Channel = Guid.Parse("0192a000-0000-7000-8000-00000000b401");

    private static PipelineExecutionContext Ctx(
        string? redemptionId = null,
        string? seededVariable = null,
        string? rewardId = null,
        string? seededRewardVariable = null
    )
    {
        PipelineExecutionContext ctx = new()
        {
            BroadcasterId = Channel,
            TriggeredByUserId = "tw-1",
            TriggeredByDisplayName = "Viewer",
            MessageId = "m1",
            RedemptionId = redemptionId,
            RewardId = rewardId,
            RawMessage = "",
        };
        if (seededVariable is not null)
            ctx.Variables["redemption.id"] = seededVariable;
        if (seededRewardVariable is not null)
            ctx.Variables["reward.id"] = seededRewardVariable;
        return ctx;
    }

    private static ActionDefinition Definition(string type) => new() { Type = type };

    private static readonly IPipelinePersonService People = FindsAlice();

    private static IPipelinePersonService FindsAlice()
    {
        IPipelinePersonService people = Substitute.For<IPipelinePersonService>();
        people
            .FindAsync(Arg.Any<PipelineExecutionContext>(), "@alice", Arg.Any<CancellationToken>())
            .Returns(Result.Success(new PipelinePerson("5005", "Alice", "twitch")));
        return people;
    }

    [Fact]
    public async Task Refund_with_a_named_viewer_takes_their_redemption_and_not_the_one_that_started_the_run()
    {
        IRewardService rewards = Substitute.For<IRewardService>();
        rewards
            .FindWaitingRedemptionAsync(Channel, "5005", "twitch", Arg.Any<CancellationToken>())
            .Returns(Result.Success(new WaitingRedemption("redemption-alice", "reward-3")));
        rewards
            .SetRedemptionStatusAsync(
                Channel.ToString(),
                "redemption-alice",
                "CANCELED",
                "reward-3",
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success());
        ActionDefinition step = new()
        {
            Type = "redemption_refund",
            Parameters = new() { ["viewer"] = JsonSerializer.SerializeToElement("@alice") },
        };

        ActionResult result = await new RedemptionRefundAction(rewards, People).ExecuteAsync(
            Ctx(redemptionId: "redemption-9", rewardId: "reward-7"),
            step
        );

        result.Succeeded.Should().BeTrue();
        result.SettledRedemptionId.Should().Be("redemption-alice");
    }

    [Fact]
    public async Task Fulfill_marks_the_triggering_redemption_fulfilled_through_the_service()
    {
        IRewardService rewards = Substitute.For<IRewardService>();
        rewards
            .SetRedemptionStatusAsync(
                Channel.ToString(),
                "redemption-9",
                "FULFILLED",
                null,
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success());

        ActionResult result = await new RedemptionFulfillAction(rewards, People).ExecuteAsync(
            Ctx(redemptionId: "redemption-9"),
            Definition("redemption_fulfill")
        );

        result.Succeeded.Should().BeTrue();
        await rewards
            .Received(1)
            .SetRedemptionStatusAsync(
                Channel.ToString(),
                "redemption-9",
                "FULFILLED",
                null,
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task Refund_cancels_the_triggering_redemption_through_the_service()
    {
        IRewardService rewards = Substitute.For<IRewardService>();
        rewards
            .SetRedemptionStatusAsync(
                Channel.ToString(),
                "redemption-9",
                "CANCELED",
                null,
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success());

        ActionResult result = await new RedemptionRefundAction(rewards, People).ExecuteAsync(
            Ctx(redemptionId: "redemption-9"),
            Definition("redemption_refund")
        );

        result.Succeeded.Should().BeTrue();
        await rewards
            .Received(1)
            .SetRedemptionStatusAsync(
                Channel.ToString(),
                "redemption-9",
                "CANCELED",
                null,
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task The_seeded_redemption_variable_is_honored_when_the_context_property_is_absent()
    {
        // The generic event-response path carries the id only as the {redemption.id} variable
        // RewardRedeemedHandler seeds — the action must still find the triggering redemption.
        IRewardService rewards = Substitute.For<IRewardService>();
        rewards
            .SetRedemptionStatusAsync(
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                null,
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success());

        ActionResult result = await new RedemptionRefundAction(rewards, People).ExecuteAsync(
            Ctx(redemptionId: null, seededVariable: "redemption-var-3"),
            Definition("redemption_refund")
        );

        result.Succeeded.Should().BeTrue();
        await rewards
            .Received(1)
            .SetRedemptionStatusAsync(
                Channel.ToString(),
                "redemption-var-3",
                "CANCELED",
                null,
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task A_non_redemption_trigger_is_a_typed_failure_that_never_reaches_the_service()
    {
        IRewardService rewards = Substitute.For<IRewardService>();

        ActionResult fulfill = await new RedemptionFulfillAction(rewards, People).ExecuteAsync(
            Ctx(),
            Definition("redemption_fulfill")
        );
        ActionResult refund = await new RedemptionRefundAction(rewards, People).ExecuteAsync(
            Ctx(),
            Definition("redemption_refund")
        );

        fulfill.Succeeded.Should().BeFalse();
        fulfill.ErrorMessage.Should().Contain("redemption-triggered");
        refund.Succeeded.Should().BeFalse();
        refund.ErrorMessage.Should().Contain("redemption-triggered");
        await rewards
            .DidNotReceiveWithAnyArgs()
            .SetRedemptionStatusAsync(default!, default!, default!);
    }

    [Fact]
    public async Task A_no_longer_pending_redemption_surfaces_the_services_refusal()
    {
        IRewardService rewards = Substitute.For<IRewardService>();
        rewards
            .SetRedemptionStatusAsync(
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                null,
                Arg.Any<CancellationToken>()
            )
            .Returns(
                Result.Failure(
                    "Redemption is not pending (already FULFILLED).",
                    "VALIDATION_FAILED"
                )
            );

        ActionResult result = await new RedemptionFulfillAction(rewards, People).ExecuteAsync(
            Ctx(redemptionId: "redemption-9"),
            Definition("redemption_fulfill")
        );

        result.Succeeded.Should().BeFalse();
        result.ErrorMessage.Should().Contain("not pending");
    }

    [Theory]
    [InlineData("redemption_fulfill", "FULFILLED")]
    [InlineData("redemption_refund", "CANCELED")]
    public async Task The_triggers_reward_id_is_passed_so_the_service_needs_no_read_model_row(
        string type,
        string status
    )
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
        ICommandAction action = (type == "redemption_fulfill") switch
        {
            true => new RedemptionFulfillAction(rewards, People),
            false => new RedemptionRefundAction(rewards, People),
        };

        ActionResult result = await action.ExecuteAsync(
            Ctx(redemptionId: "redemption-9", rewardId: "reward-7"),
            Definition(type)
        );

        result.Succeeded.Should().BeTrue();
        await rewards
            .Received(1)
            .SetRedemptionStatusAsync(
                Channel.ToString(),
                "redemption-9",
                status,
                "reward-7",
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task The_seeded_reward_variable_is_honored_when_the_context_property_is_absent()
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

        ActionResult result = await new RedemptionFulfillAction(rewards, People).ExecuteAsync(
            Ctx(redemptionId: "redemption-9", seededRewardVariable: "reward-var-2"),
            Definition("redemption_fulfill")
        );

        result.Succeeded.Should().BeTrue();
        await rewards
            .Received(1)
            .SetRedemptionStatusAsync(
                Channel.ToString(),
                "redemption-9",
                "FULFILLED",
                "reward-var-2",
                Arg.Any<CancellationToken>()
            );
    }
}
