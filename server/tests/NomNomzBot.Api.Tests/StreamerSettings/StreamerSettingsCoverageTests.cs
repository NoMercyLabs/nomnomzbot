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
using NomNomzBot.Api.Authorization;
using NomNomzBot.Api.Middleware;
using NomNomzBot.Api.Tests.Hosting;

namespace NomNomzBot.Api.Tests.StreamerSettings;

/// <summary>
/// Every endpoint of a channel has a verdict: it is served on the streamer's main channel, where the bot reads
/// its settings, or it stands in <see cref="SelectedChannelEndpoints"/> with the reason it does not.
/// </summary>
public sealed class StreamerSettingsCoverageTests
{
    private const string VersionPrefix = "api/v{version:apiVersion}/";

    [Fact]
    public void Every_channel_endpoint_uses_the_main_channel_or_says_why_not()
    {
        List<RouteEndpoint> ofChannel = [.. ApiEndpointSurface.All.Where(IsOfChannel)];

        ofChannel.Should().NotBeEmpty();
        ofChannel
            .Where(endpoint =>
                !IsMarked(endpoint) && !IsCovered(endpoint, SelectedChannelEndpoints.Reasons)
            )
            .Select(Describe)
            .Should()
            .BeEmpty("each of these needs [StreamerSettings] or a reason");
    }

    [Fact]
    public void Every_marked_endpoint_checks_a_right_or_says_why_not()
    {
        List<RouteEndpoint> marked = [.. ApiEndpointSurface.All.Where(IsMarked)];

        marked.Should().NotBeEmpty();
        marked
            .Where(endpoint =>
                !ChecksRight(endpoint)
                && !IsCovered(endpoint, SelectedChannelEndpoints.MarkedWithoutRight)
            )
            .Select(Describe)
            .Should()
            .BeEmpty();
    }

    [Fact]
    public void No_endpoint_has_two_verdicts()
    {
        ApiEndpointSurface
            .All.Where(endpoint =>
                IsMarked(endpoint) && IsCovered(endpoint, SelectedChannelEndpoints.Reasons)
            )
            .Select(Describe)
            .Should()
            .BeEmpty("a marked endpoint is served on the main channel, so its reason is wrong");
    }

    [Fact]
    public void Every_reason_still_covers_an_endpoint()
    {
        List<RouteEndpoint> selected = [.. ApiEndpointSurface.All.Where(row => !IsMarked(row))];
        List<RouteEndpoint> openMarked =
        [
            .. ApiEndpointSurface.All.Where(row => IsMarked(row) && !ChecksRight(row)),
        ];

        Unused(SelectedChannelEndpoints.Reasons, selected).Should().BeEmpty();
        Unused(SelectedChannelEndpoints.MarkedWithoutRight, openMarked).Should().BeEmpty();
    }

    // The operator pages name their channel themselves and never use the selected one.
    private static bool IsOfChannel(RouteEndpoint endpoint)
    {
        bool isOperatorPage =
            endpoint.Metadata.GetMetadata<PlatformPlaneAttribute>() is not null
            || PathOf(endpoint).StartsWith("admin/", StringComparison.Ordinal);
        return !isOperatorPage
            && (
                endpoint.RoutePattern.GetParameter("channelId") is not null || ChecksRight(endpoint)
            );
    }

    private static bool IsMarked(RouteEndpoint endpoint) =>
        endpoint.Metadata.GetMetadata<StreamerSettingsAttribute>() is not null;

    private static bool ChecksRight(RouteEndpoint endpoint) =>
        endpoint.Metadata.GetMetadata<RequireActionAttribute>() is not null;

    private static bool IsCovered(
        RouteEndpoint endpoint,
        IReadOnlyDictionary<string, string> reasons
    ) => reasons.Keys.Any(key => Covers(key, endpoint));

    private static List<string> Unused(
        IReadOnlyDictionary<string, string> reasons,
        List<RouteEndpoint> endpoints
    ) => [.. reasons.Keys.Where(key => !endpoints.Any(endpoint => Covers(key, endpoint)))];

    private static bool Covers(string key, RouteEndpoint endpoint) =>
        SelectedChannelEndpoints.Covers(key, MethodOf(endpoint), PathOf(endpoint));

    private static string MethodOf(RouteEndpoint endpoint) =>
        endpoint.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods[0] ?? string.Empty;

    /// <summary>The route without the version in front and without the types of its parameters.</summary>
    private static string PathOf(RouteEndpoint endpoint)
    {
        string route = (endpoint.RoutePattern.RawText ?? string.Empty).TrimStart('/');
        if (route.StartsWith(VersionPrefix, StringComparison.Ordinal))
            route = route[VersionPrefix.Length..];
        return route.Replace(":guid}", "}").Replace(":int}", "}").Replace(":long}", "}");
    }

    private static string Describe(RouteEndpoint endpoint) =>
        $"{MethodOf(endpoint)} {PathOf(endpoint)}";
}
