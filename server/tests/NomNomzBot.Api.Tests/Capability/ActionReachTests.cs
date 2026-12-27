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
using Microsoft.AspNetCore.Routing;
using NomNomzBot.Api.Tests.Hosting;

namespace NomNomzBot.Api.Tests.Capability;

/// <summary>
/// What a streamer can do in the dashboard can be done from a command, event, timer, reward, script or overlay.
/// One pipeline step reaches all of those, so every write route of a channel needs a step or a written reason.
/// </summary>
public sealed class ActionReachTests
{
    private const string VersionPrefix = "/api/v{}/";
    private const string ChannelPrefix = VersionPrefix + "channels/{}/";

    private static readonly HashSet<string> WriteVerbs = ["POST", "PUT", "PATCH", "DELETE"];

    [Fact]
    public void Every_write_route_of_a_channel_has_a_step_or_a_reason()
    {
        WriteRoutesOfAChannel()
            .Except(ActionReachBaseline.Routes.Keys)
            .Should()
            .BeEmpty(
                "a new route needs a pipeline step (ICommandAction), and a line in ActionReachBaseline "
                    + "with that step or with the reason why it has none"
            );
    }

    [Fact]
    public void Every_route_in_the_baseline_exists()
    {
        ActionReachBaseline
            .Routes.Keys.Except(WriteRoutesOfAChannel())
            .Should()
            .BeEmpty("a line for a removed or renamed route must go");
    }

    [Fact]
    public void Every_step_in_the_baseline_is_registered()
    {
        ActionReachBaseline
            .Routes.Values.Select(reach => reach.Step)
            .OfType<string>()
            .Except(CapabilityContainer.RegisteredActionTypes())
            .Should()
            .BeEmpty("a route counts as reachable only through a step that exists");
    }

    [Fact]
    public void The_number_of_missing_steps_only_goes_down()
    {
        ActionReachBaseline
            .Routes.Values.Count(reach => reach.Reason == NoStepReason.NotBuiltYet)
            .Should()
            .Be(
                ActionReachBaseline.MissingStepCeiling,
                "a built step lowers MissingStepCeiling to the new number, and nothing raises it"
            );
    }

    private static HashSet<string> WriteRoutesOfAChannel() =>
        [
            .. ApiEndpointSurface
                .All.Where(endpoint => endpoint.RoutePattern.GetParameter("channelId") is not null)
                .SelectMany(WritesOf),
        ];

    /// <summary>The writes of one endpoint, or none when it has no part below <c>channels/{}/</c>.</summary>
    private static IEnumerable<string> WritesOf(RouteEndpoint endpoint)
    {
        string route = OpenApiComparison.Normalize(endpoint.RoutePattern.RawText ?? string.Empty);
        if (!route.Contains("/channels/{}/", StringComparison.Ordinal))
            return [];

        string prefix = route.StartsWith(ChannelPrefix, StringComparison.Ordinal) switch
        {
            true => ChannelPrefix,
            false => VersionPrefix,
        };
        IReadOnlyList<string> verbs =
            endpoint.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods ?? [];
        return verbs.Where(WriteVerbs.Contains).Select(verb => $"{verb} {route[prefix.Length..]}");
    }
}
