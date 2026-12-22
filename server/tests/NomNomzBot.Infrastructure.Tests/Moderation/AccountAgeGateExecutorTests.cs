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
using Microsoft.Extensions.Logging.Abstractions;
using NomNomzBot.Application.Chat.Services;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Moderation.Enums;
using NomNomzBot.Domain.Moderation.SpamDefense;
using NomNomzBot.Infrastructure.Moderation;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Moderation;

/// <summary>
/// What the newcomer gate does once it has decided: remove the message, and for a hold, leave it where
/// a moderator can approve it.
/// </summary>
public class AccountAgeGateExecutorTests
{
    private static readonly Guid Channel = Guid.Parse("0199c000-0000-7000-8000-0000000000e1");
    private static readonly Guid OperatorUserId = Guid.Parse(
        "0199c000-0000-7000-8000-0000000000e2"
    );
    private const string BroadcasterTwitchId = "700100";

    private readonly ITwitchModerationApi _twitch = Substitute.For<ITwitchModerationApi>();
    private readonly IActingModeratorResolverService _actingModerator =
        Substitute.For<IActingModeratorResolverService>();
    private readonly IModerationQueueService _queue = Substitute.For<IModerationQueueService>();
    private readonly IInboundOriginModerator _origin = Substitute.For<IInboundOriginModerator>();

    public AccountAgeGateExecutorTests()
    {
        _actingModerator
            .ResolveAsync(Channel, Arg.Any<CancellationToken>())
            .Returns(Result.Success(new ActingModerator(OperatorUserId, BroadcasterTwitchId)));
        _twitch
            .DeleteChatMessageAsOperatorAsync(
                OperatorUserId,
                BroadcasterTwitchId,
                "msg-1",
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success());
        _queue
            .EnqueueHeldMessageAsync(
                Channel,
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>(),
                Arg.Any<ModerationQueueSource>(),
                Arg.Any<string>()
            )
            .Returns(Result.Success(Guid.NewGuid()));
    }

    private AccountAgeGateExecutor NewExecutor() =>
        new(
            _twitch,
            _actingModerator,
            _queue,
            _origin,
            NullLogger<AccountAgeGateExecutor>.Instance
        );

    private static SpamDecision Decision(bool dryRun) =>
        new(
            dryRun ? SpamOutcome.None : SpamOutcome.DeleteAndQueue,
            SpamOutcome.DeleteAndQueue,
            dryRun,
            "gate"
        );

    private static AccountAgeGateVerdict Verdict(bool holds) =>
        new(AccountAgeGateKind.AccountTooYoung, holds, "Account younger than 7 days.");

    private Task<SpamEnforcementOutcome> RunAsync(
        SpamDecision decision,
        AccountAgeGateVerdict verdict,
        string provider = AuthEnums.Platform.Twitch
    ) =>
        NewExecutor()
            .ExecuteAsync(
                Channel,
                provider,
                "msg-1",
                "viewer-1",
                "viewer_one",
                "buy followers",
                decision,
                verdict
            );

    [Fact]
    public async Task AHold_RemovesTheMessage_AndQueuesItWithTheGateAsSource()
    {
        SpamEnforcementOutcome outcome = await RunAsync(Decision(false), Verdict(holds: true));

        outcome.DeletedMessage.Should().BeTrue();
        await _twitch
            .Received(1)
            .DeleteChatMessageAsOperatorAsync(
                OperatorUserId,
                BroadcasterTwitchId,
                "msg-1",
                Arg.Any<CancellationToken>()
            );
        await _queue
            .Received(1)
            .EnqueueHeldMessageAsync(
                Channel,
                "msg-1",
                "viewer-1",
                "viewer_one",
                "buy followers",
                Arg.Any<string>(),
                Arg.Any<CancellationToken>(),
                ModerationQueueSource.AccountAgeGate
            );
    }

    [Fact]
    public async Task ARemove_DeletesTheMessage_AndQueuesNothing()
    {
        SpamEnforcementOutcome outcome = await RunAsync(Decision(false), Verdict(holds: false));

        outcome.DeletedMessage.Should().BeTrue();
        await _queue
            .DidNotReceiveWithAnyArgs()
            .EnqueueHeldMessageAsync(default, default!, default!, default!, default!, default!);
    }

    [Fact]
    public async Task InDryRun_NothingIsDeletedOrQueued()
    {
        SpamEnforcementOutcome outcome = await RunAsync(Decision(true), Verdict(holds: true));

        outcome.DeletedMessage.Should().BeFalse();
        outcome.Skipped.Should().Be("dry run");
        await _twitch
            .DidNotReceiveWithAnyArgs()
            .DeleteChatMessageAsOperatorAsync(default, default!, default!);
        await _queue
            .DidNotReceiveWithAnyArgs()
            .EnqueueHeldMessageAsync(default, default!, default!, default!, default!, default!);
    }

    [Fact]
    public async Task OnKick_AYoungAccountsMessageIsDeletedThroughTheSeam_AndNeverTimedOut()
    {
        _origin
            .DeleteMessageAsync(Channel, "kick", "msg-1", Arg.Any<CancellationToken>())
            .Returns(InboundModerationOutcome.Done());

        SpamEnforcementOutcome outcome = await RunAsync(
            Decision(false),
            Verdict(holds: true),
            provider: "kick"
        );

        outcome.DeletedMessage.Should().BeTrue();
        outcome.TimedOutAccount.Should().BeFalse();
        outcome.Skipped.Should().BeNull();
        await _origin
            .Received(1)
            .DeleteMessageAsync(Channel, "kick", "msg-1", Arg.Any<CancellationToken>());
        await _origin
            .DidNotReceiveWithAnyArgs()
            .TimeoutUserAsync(default, default!, default!, default);
        await _origin.DidNotReceiveWithAnyArgs().BanUserAsync(default, default!, default!);
        await _twitch
            .DidNotReceiveWithAnyArgs()
            .DeleteChatMessageAsOperatorAsync(default, default!, default!);
        await _queue
            .Received(1)
            .EnqueueHeldMessageAsync(
                Channel,
                "msg-1",
                "viewer-1",
                "viewer_one",
                "buy followers",
                Arg.Any<string>(),
                Arg.Any<CancellationToken>(),
                ModerationQueueSource.AccountAgeGate,
                "kick"
            );
    }

    [Fact]
    public async Task OnYouTube_InDryRun_NothingReachesTheSeam()
    {
        SpamEnforcementOutcome outcome = await RunAsync(
            Decision(true),
            Verdict(holds: false),
            provider: "youtube"
        );

        outcome.DeletedMessage.Should().BeFalse();
        outcome.Skipped.Should().Be("dry run");
        await _origin.DidNotReceiveWithAnyArgs().DeleteMessageAsync(default, default!, default!);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task WhenTheSeamRefuses_TheOutcomeCarriesTheReason_AndClaimsNothing(
        bool notSupported
    )
    {
        _origin
            .DeleteMessageAsync(Channel, "youtube", "msg-1", Arg.Any<CancellationToken>())
            .Returns(
                notSupported switch
                {
                    true => InboundModerationOutcome.NotSupported("youtube cannot delete here"),
                    false => InboundModerationOutcome.Failed("youtube cannot delete here"),
                }
            );

        SpamEnforcementOutcome outcome = await RunAsync(
            Decision(false),
            Verdict(holds: true),
            provider: "youtube"
        );

        outcome.DeletedMessage.Should().BeFalse();
        outcome.TimedOutAccount.Should().BeFalse();
        outcome.Skipped.Should().Be("youtube cannot delete here");
        await _twitch
            .DidNotReceiveWithAnyArgs()
            .DeleteChatMessageAsOperatorAsync(default, default!, default!);
        await _queue
            .DidNotReceiveWithAnyArgs()
            .EnqueueHeldMessageAsync(default, default!, default!, default!, default!, default!);
    }

    [Fact]
    public async Task OnKick_WithoutAMessageId_NothingIsDeleted_AndTheOutcomeSaysWhy()
    {
        SpamEnforcementOutcome outcome = await NewExecutor()
            .ExecuteAsync(
                Channel,
                "kick",
                "",
                "viewer-1",
                "viewer_one",
                "buy followers",
                Decision(false),
                Verdict(holds: true)
            );

        outcome.DeletedMessage.Should().BeFalse();
        outcome.Skipped.Should().Be("no message id to delete");
        await _origin.DidNotReceiveWithAnyArgs().DeleteMessageAsync(default, default!, default!);
    }

    [Fact]
    public async Task WhenNoActingIdentityResolves_NothingIsDeleted_RatherThanFailingTheHelixCall()
    {
        // A non-onboarded channel with no live moderator reader has no identity to sign a delete with.
        // The gate must report "nothing deleted" instead of attempting a Helix call that cannot succeed.
        _actingModerator
            .ResolveAsync(Channel, Arg.Any<CancellationToken>())
            .Returns(
                Result.Failure<ActingModerator>(
                    "This channel is not onboarded and no signed-in moderator is currently reading "
                        + "its chat, so there is no identity to moderate as.",
                    "NO_ACTING_IDENTITY"
                )
            );

        SpamEnforcementOutcome outcome = await RunAsync(Decision(false), Verdict(holds: true));

        outcome.DeletedMessage.Should().BeFalse();
        await _twitch
            .DidNotReceiveWithAnyArgs()
            .DeleteChatMessageAsOperatorAsync(default, default!, default!);
    }
}
