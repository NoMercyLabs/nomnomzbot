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
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;
using NomNomzBot.Api.Tests.Hosting;
using NomNomzBot.Domain.Identity;

namespace NomNomzBot.Api.Tests.Capability;

/// <summary>
/// What a streamer can do in the dashboard can be done from a command, event, timer, reward, script or overlay.
/// One pipeline step reaches all of those, so every write route for a signed-in person needs a step or a reason.
/// </summary>
public sealed class ActionReachTests
{
    /// <summary>What the baseline leaves off a route: the first of these it starts with.</summary>
    private static readonly string[] Prefixes = ["/api/v{}/channels/{}/", "/api/v{}/", "/"];

    private static readonly HashSet<string> WriteVerbs = ["POST", "PUT", "PATCH", "DELETE"];

    [Fact]
    public void Every_write_route_of_a_signed_in_person_has_a_step_or_a_reason()
    {
        WriteRoutesOfASignedInPerson()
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
            .Routes.Keys.Except(WriteRoutesOfASignedInPerson())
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

    private static HashSet<string> WriteRoutesOfASignedInPerson() =>
        [.. ApiEndpointSurface.All.Where(IsForASignedInPerson).SelectMany(WritesOf)];

    /// <summary>
    /// Not the address decides, because many routes take the channel from the session. Out are the open routes
    /// (sign-in, viewers, other servers) and those that ask a platform operator's permission.
    /// </summary>
    private static bool IsForASignedInPerson(RouteEndpoint endpoint)
    {
        if (endpoint.Metadata.GetMetadata<IAllowAnonymous>() is not null)
            return false;

        return !endpoint
            .Metadata.GetOrderedMetadata<IAuthorizeData>()
            .Select(gate => gate.Policy)
            .OfType<string>()
            .Any(IamPermissionKeys.All.Contains);
    }

    private static IEnumerable<string> WritesOf(RouteEndpoint endpoint)
    {
        string route = OpenApiComparison.Normalize(endpoint.RoutePattern.RawText ?? string.Empty);
        string prefix = Prefixes.First(start => route.StartsWith(start, StringComparison.Ordinal));
        IReadOnlyList<string> verbs =
            endpoint.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods ?? [];
        return verbs.Where(WriteVerbs.Contains).Select(verb => $"{verb} {route[prefix.Length..]}");
    }
}
