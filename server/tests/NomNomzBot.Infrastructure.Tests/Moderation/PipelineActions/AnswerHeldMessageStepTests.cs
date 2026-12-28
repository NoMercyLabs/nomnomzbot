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
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Domain.Moderation.Entities;
using NomNomzBot.Domain.Moderation.Enums;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Moderation;
using NomNomzBot.Infrastructure.Moderation.PipelineActions;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Moderation.PipelineActions;

/// <summary>
/// The step answers the one held message of the named viewer through the real queue. A message nobody looked at is
/// never released, and a denied message never leads to a ban.
/// </summary>
public sealed class AnswerHeldMessageStepTests : IDisposable
{
    private readonly PersonStepChannel _channel = new();
    private readonly ITwitchModerationApi _twitch = Substitute.For<ITwitchModerationApi>();

    public AnswerHeldMessageStepTests() =>
        _twitch
            .ManageHeldAutoModMessageAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<bool>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success());

    public void Dispose() => _channel.Dispose();

    [Theory]
    [InlineData("approve", true, ModerationQueueStatus.Approved)]
    [InlineData("deny", false, ModerationQueueStatus.Denied)]
    public async Task TheStep_AnswersTheHeldMessageOfTheNamedViewerOnly(
        string answer,
        bool approve,
        ModerationQueueStatus status
    )
    {
        ModerationQueueItem ofViewer = Hold(PersonStepChannel.ViewerId, "held-1");
        ModerationQueueItem ofCaller = Hold(PersonStepChannel.CallerId, "held-2");

        ActionResult result = await StepAsync("@viewer", answer);

        result.Succeeded.Should().BeTrue(result.ErrorMessage);
        await _twitch
            .Received(1)
            .ManageHeldAutoModMessageAsync(
                PersonStepChannel.Tenant,
                "held-1",
                approve,
                Arg.Any<CancellationToken>()
            );
        ofViewer.Status.Should().Be(status);
        ofViewer.ResolvedByUserId.Should().Be(PersonStepChannel.Owner);
        ofCaller.Status.Should().Be(ModerationQueueStatus.Pending);
        _channel.Moderation.ReceivedCalls().Should().BeEmpty("a step never bans on a denied line");
    }

    [Fact]
    public async Task WithTwoHeldMessages_NoneIsReleased()
    {
        ModerationQueueItem first = Hold(PersonStepChannel.ViewerId, "held-1");
        ModerationQueueItem second = Hold(PersonStepChannel.ViewerId, "held-2");

        ActionResult result = await StepAsync("@viewer", "approve");

        result.Succeeded.Should().BeFalse();
        result.ErrorMessage.Should().Contain("more than one held message");
        _twitch.ReceivedCalls().Should().BeEmpty();
        first.Status.Should().Be(ModerationQueueStatus.Pending);
        second.Status.Should().Be(ModerationQueueStatus.Pending);
    }

    [Theory]
    [InlineData("", "approve")]
    [InlineData("{args.1}", "approve")]
    [InlineData("@nobody", "approve")]
    [InlineData("@mod", "approve")]
    [InlineData("@viewer", "yes")]
    [InlineData("@viewer", null)]
    public async Task WithoutAViewerWithAHeldMessage_OrAClearAnswer_NothingIsReleased(
        string typed,
        string? answer
    )
    {
        ModerationQueueItem held = Hold(PersonStepChannel.ViewerId, "held-1");

        ActionResult result = await StepAsync(typed, answer);

        result.Succeeded.Should().BeFalse();
        _twitch.ReceivedCalls().Should().BeEmpty();
        held.Status.Should().Be(ModerationQueueStatus.Pending);
    }

    private ModerationQueueItem Hold(string userId, string messageId)
    {
        ModerationQueueItem item = new()
        {
            BroadcasterId = PersonStepChannel.Tenant,
            Source = ModerationQueueSource.AutoMod,
            TargetTwitchUserId = userId,
            AutoModMessageId = messageId,
            MessageContentSnapshot = "a held line",
        };
        _channel.Db.ModerationQueueItems.Add(item);
        _channel.Db.SaveChanges();
        return item;
    }

    private Task<ActionResult> StepAsync(string typed, string? answer)
    {
        ModerationQueueService queue = new(
            _channel.Db,
            Substitute.For<IUserService>(),
            _twitch,
            _channel.Moderation,
            Substitute.For<IEventBus>(),
            TimeProvider.System,
            NullLogger<ModerationQueueService>.Instance
        );
        PipelineHeldAnswerService answers = new(
            _channel.Db,
            _channel.Moderation,
            queue,
            _channel.ActingModerator
        );
        return PersonStepChannel.RunAsync(
            new AnswerHeldMessageAction(_channel.People, answers),
            PersonStepChannel.Run(),
            ("user_id", typed),
            ("answer", answer)
        );
    }
}
