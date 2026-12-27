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
using NomNomzBot.Application.Platform.Dtos;
using NomNomzBot.Application.Platform.Services;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Commands.PipelineActions;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Commands;

/// <summary>A switch step changes only what is not right yet, and tells the next step the state.</summary>
public sealed class SwitchActionsTests
{
    private const string Feature = "use_link_preview";

    private static readonly Guid Channel = Guid.Parse("0192b200-0000-7000-8000-00000000c601");

    [Theory]
    [InlineData("on", true, null)]
    [InlineData("off", false, null)]
    [InlineData("on", false, true)]
    [InlineData("off", true, false)]
    [InlineData("toggle", true, false)]
    [InlineData("toggle", false, true)]
    public async Task A_switch_writes_only_when_the_state_is_not_right_yet(
        string state,
        bool isOn,
        bool? written
    )
    {
        List<bool> writes = [];
        IFeatureService features = Substitute.For<IFeatureService>();
        features
            .GetFeaturesAsync(Channel.ToString(), Arg.Any<CancellationToken>())
            .Returns(Result.Success(new List<FeatureStatusDto> { Status(isOn) }));
        features
            .SetFeatureAsync(
                Channel.ToString(),
                Feature,
                Arg.Do<bool>(writes.Add),
                Arg.Any<CancellationToken>()
            )
            .Returns(call => Result.Success(Status(call.ArgAt<bool>(2))));
        PipelineExecutionContext ctx = new()
        {
            BroadcasterId = Channel,
            TriggeredByUserId = "1001",
            TriggeredByDisplayName = "Viewer",
            MessageId = "m1",
            RawMessage = "",
        };

        ActionResult result = await new SwitchFeatureAction(
            Substitute.For<IChannelRegistry>(),
            features
        ).ExecuteAsync(
            ctx,
            new()
            {
                Type = "switch_feature",
                Parameters = new()
                {
                    ["feature"] = JsonSerializer.SerializeToElement(Feature),
                    ["state"] = JsonSerializer.SerializeToElement(state),
                },
            }
        );

        result.Succeeded.Should().BeTrue();
        writes.Should().Equal(written is { } expected ? [expected] : Array.Empty<bool>());
        ctx.Variables["switch.name"].Should().Be("Link Previews");
        ctx.Variables["switch.state"].Should().Be((written ?? isOn) ? "on" : "off");
    }

    private static FeatureStatusDto Status(bool isOn) =>
        new(
            Feature,
            "Link Previews",
            "Shows a preview.",
            isOn,
            EnabledAt: null,
            RequiredScopes: []
        );
}
