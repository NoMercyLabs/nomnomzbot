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
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Moderation.Dtos;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Infrastructure.Moderation;
using NomNomzBot.Infrastructure.Moderation.PipelineActions;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Moderation.PipelineActions;

/// <summary>The step answers the unban request of the named viewer, and never the request of somebody else.</summary>
public sealed class AnswerUnbanRequestStepTests : IDisposable
{
    private readonly PersonStepChannel _channel = new();

    public AnswerUnbanRequestStepTests()
    {
        _channel
            .Moderation.GetUnbanRequestsAsync(
                PersonStepChannel.Tenant.ToString(),
                PersonStepChannel.Owner,
                "pending",
                Arg.Any<CancellationToken>()
            )
            .Returns(
                Result.Success<List<UnbanRequestDto>>([
                    Request("request-of-caller", PersonStepChannel.CallerId),
                    Request("request-of-viewer", PersonStepChannel.ViewerId),
                ])
            );
        _channel
            .Moderation.ResolveUnbanRequestAsync(
                Arg.Any<string>(),
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<bool>(),
                Arg.Any<bool>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(call =>
                Result.Success(Request(call.ArgAt<string>(2), PersonStepChannel.ViewerId))
            );
    }

    public void Dispose() => _channel.Dispose();

    [Theory]
    [InlineData("approve", true)]
    [InlineData("deny", false)]
    public async Task TheStep_AnswersTheRequestOfTheNamedViewer(string answer, bool approve)
    {
        ActionResult result = await StepAsync("@viewer", answer);

        result.Succeeded.Should().BeTrue(result.ErrorMessage);
        await _channel
            .Moderation.Received(1)
            .ResolveUnbanRequestAsync(
                PersonStepChannel.Tenant.ToString(),
                PersonStepChannel.Owner,
                "request-of-viewer",
                approve,
                confirm: true,
                note: null,
                Arg.Any<CancellationToken>()
            );
        Answers().Should().Be(1);
    }

    [Theory]
    [InlineData("", "approve")]
    [InlineData("{args.1}", "approve")]
    [InlineData("@nobody", "approve")]
    [InlineData("@mod", "approve")]
    [InlineData("@viewer", "yes")]
    [InlineData("@viewer", null)]
    public async Task WithoutAViewerWhoAsked_OrAClearAnswer_NoRequestIsAnswered(
        string typed,
        string? answer
    )
    {
        ActionResult result = await StepAsync(typed, answer);

        result.Succeeded.Should().BeFalse();
        Answers().Should().Be(0);
    }

    private int Answers() =>
        _channel
            .Moderation.ReceivedCalls()
            .Count(call =>
                call.GetMethodInfo().Name == nameof(IModerationService.ResolveUnbanRequestAsync)
            );

    // The note holds a variable nobody filled in: the viewer must never read that.
    private Task<ActionResult> StepAsync(string typed, string? answer) =>
        PersonStepChannel.RunAsync(
            new AnswerUnbanRequestAction(
                _channel.People,
                new PipelineHeldAnswerService(
                    _channel.Db,
                    _channel.Moderation,
                    Substitute.For<IModerationQueueService>(),
                    _channel.ActingModerator
                )
            ),
            PersonStepChannel.Run(),
            ("user_id", typed),
            ("answer", answer),
            ("note", "{args.2+}")
        );

    private static UnbanRequestDto Request(string id, string userId) =>
        new(
            id,
            userId,
            UserLogin: "login",
            UserName: "name",
            Text: "Please let me back in",
            Status: "pending",
            CreatedAt: DateTime.UnixEpoch,
            ResolvedAt: null,
            ResolvedBy: null,
            ResolutionText: null
        );
}
