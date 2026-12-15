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
using NomNomzBot.Infrastructure.Moderation.PipelineActions;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Moderation.PipelineActions;

/// <summary>The pipeline "warn" action hands the target and the reason to the pipeline moderation service.</summary>
public sealed class WarnActionTests
{
    private static ActionDefinition ActionWith(string? reason)
    {
        ActionDefinition definition = new()
        {
            Type = "warn",
            Parameters = new() { ["user_id"] = JsonSerializer.SerializeToElement("target-123") },
        };
        if (reason is not null)
            definition.Parameters["reason"] = JsonSerializer.SerializeToElement(reason);
        return definition;
    }

    private static PipelineExecutionContext NewContext() =>
        new()
        {
            BroadcasterId = Guid.NewGuid(),
            TriggeredByUserId = "mod-1",
            TriggeredByDisplayName = "Mod",
            MessageId = "msg-1",
            RawMessage = "!warn target-123",
        };

    [Fact]
    public async Task ExecuteAsync_WithTargetAndReason_CallsModerationWithThatTargetAndReason()
    {
        IPipelineModerationService moderation = Substitute.For<IPipelineModerationService>();
        moderation
            .WarnAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success(new ModerationActionResult(true, null)));
        WarnAction action = new(moderation);

        ActionResult result = await action.ExecuteAsync(NewContext(), ActionWith("Keep it civil"));

        result.Succeeded.Should().BeTrue();
        await moderation
            .Received(1)
            .WarnAsync(
                Arg.Any<Guid>(),
                "target-123",
                "Keep it civil",
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task ExecuteAsync_WithoutAReason_FailsAndNeverCallsModeration()
    {
        IPipelineModerationService moderation = Substitute.For<IPipelineModerationService>();
        WarnAction action = new(moderation);

        ActionResult result = await action.ExecuteAsync(NewContext(), ActionWith(null));

        result.Succeeded.Should().BeFalse();
        await moderation
            .Received(0)
            .WarnAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            );
    }
}
