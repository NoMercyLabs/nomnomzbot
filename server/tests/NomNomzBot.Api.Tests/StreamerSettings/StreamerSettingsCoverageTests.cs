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
using NomNomzBot.Api.Tests.Hosting;

namespace NomNomzBot.Api.Tests.StreamerSettings;

/// <summary>
/// Every endpoint for a streamer's shared safety settings goes through the one mechanism that finds the main
/// channel. A new endpoint without it would save where the bot never reads, or trust a right on the wrong channel.
/// </summary>
public sealed class StreamerSettingsCoverageTests
{
    private const string Marker = "StreamerSettingsAttribute";

    private static readonly string[] SettingsKeys =
    [
        "spam:policy:read",
        "spam:policy:manage",
        "moderation:filter:read",
        "moderation:filter:write",
        "moderation:automod:read",
        "moderation:automod:write",
        "moderation:escalation:read",
        "moderation:escalation:write",
    ];

    private static readonly string[] SettingsRoutes =
    [
        "/spam-defense/policy",
        "/spam-defense/defaults",
        "/moderation/chat-filters",
        "/moderation/rules",
        "/moderation/content-purge",
        "/moderation/escalation",
    ];

    /// <summary>Endpoints with a settings key that act on the selected channel, with the reason.</summary>
    private static readonly Dictionary<string, string> SelectedChannelActions = new()
    {
        ["/moderation/escalation/users/{userId:guid}/reset"] =
            "the offense count of a viewer belongs to one chat",
        ["/moderation/blocked-terms"] =
            "the blocked words are kept by the platform of that channel",
    };

    [Fact]
    public void Every_safety_setting_endpoint_uses_the_main_channel_of_the_streamer()
    {
        List<string> skipped =
        [
            .. ApiEndpointSurface
                .All.Where(endpoint => IsSetting(endpoint) && !IsMarked(endpoint))
                .Select(Describe),
        ];

        skipped.Should().BeEmpty($"each of these needs [{Marker}]");
    }

    [Fact]
    public void Every_marked_endpoint_names_a_channel_and_checks_a_right_on_it()
    {
        List<RouteEndpoint> marked = [.. ApiEndpointSurface.All.Where(IsMarked)];

        marked.Should().NotBeEmpty();
        marked
            .Where(endpoint =>
                endpoint.RoutePattern.GetParameter("channelId") is null
                || endpoint.Metadata.GetMetadata<RequireActionAttribute>() is null
            )
            .Select(Describe)
            .Should()
            .BeEmpty();
    }

    [Fact]
    public void Every_exception_still_exists()
    {
        foreach (string route in SelectedChannelActions.Keys)
            ApiEndpointSurface
                .All.Should()
                .Contain(endpoint => endpoint.RoutePattern.RawText!.EndsWith(route));
    }

    private static bool IsSetting(RouteEndpoint endpoint)
    {
        string route = endpoint.RoutePattern.RawText ?? string.Empty;
        if (!route.Contains("{channelId}") || SelectedChannelActions.Keys.Any(route.EndsWith))
            return false;

        string? key = endpoint.Metadata.GetMetadata<RequireActionAttribute>()?.ActionKey;
        return SettingsKeys.Contains(key) || SettingsRoutes.Any(route.Contains);
    }

    private static bool IsMarked(RouteEndpoint endpoint) =>
        endpoint.Metadata.Any(item => item.GetType().Name == Marker);

    private static string Describe(RouteEndpoint endpoint) =>
        endpoint.DisplayName ?? endpoint.RoutePattern.RawText ?? string.Empty;
}
