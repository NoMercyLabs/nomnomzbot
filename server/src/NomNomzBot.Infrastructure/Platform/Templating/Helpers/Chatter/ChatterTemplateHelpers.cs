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

using Microsoft.Extensions.DependencyInjection;
using NomNomzBot.Application.Abstractions.Templating;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Identity;
using NomNomzBot.Infrastructure.Platform.Templating.Helpers.Composing;

namespace NomNomzBot.Infrastructure.Platform.Templating.Helpers.Chatter;

/// <summary>
/// The random chatter rows (catalog section 7.5): <c>random.chatter</c>, <c>random.chatter.notMe</c> and
/// <c>random.chatter.mention</c>, drawn from the viewers who chatted since the stream began
/// (<c>ChannelContext.SessionChatters</c>), leaving out viewers who opted out. The <c>random</c> namespace already
/// has a provider, so these rows live in a provider of their own; the registry keys rows, not namespaces. A render
/// without a channel prints the token as written; nobody to draw renders empty. The public constructor draws from
/// <see cref="Random.Shared"/>; a test hands the other one a seeded <see cref="Random"/>.
/// </summary>
public sealed class ChatterTemplateHelpers(IServiceScopeFactory scopes, Random random)
    : ITemplateHelperProvider
{
    public ChatterTemplateHelpers(IServiceScopeFactory scopes)
        : this(scopes, Random.Shared) { }

    public string Namespace => "chatter";

    public IReadOnlyList<TemplateHelperEntry> Entries { get; } =
    [
        Row("random.chatter", "ViewerOne"),
        Row("random.chatter.notMe", "ViewerTwo"),
        Row("random.chatter.mention", "@ViewerOne"),
    ];

    public ValueTask PrepareAsync(
        TemplateRenderScope scope,
        IReadOnlyCollection<HelperNode> nodes,
        CancellationToken cancellationToken
    ) => ValueTask.CompletedTask;

    public async ValueTask<string?> RenderAsync(
        TemplateRenderScope scope,
        HelperNode node,
        CancellationToken cancellationToken
    )
    {
        if (scope.Channel is null || node.Arguments.Count != 0)
            return null;

        string key = node.Key.ToLowerInvariant();
        IReadOnlyList<KeyValuePair<string, SessionChatter>> shown = await ShownAsync(
            scope,
            scope.Channel,
            cancellationToken
        );
        List<string> names = InDrawOrder(
            key == "random.chatter.notme" ? OthersOf(scope, shown) : shown
        );
        if (names.Count == 0)
            return string.Empty;

        string drawn = names[random.Next(names.Count)];
        return key == "random.chatter.mention" ? "@" + drawn : drawn;
    }

    private async Task<IReadOnlyList<KeyValuePair<string, SessionChatter>>> ShownAsync(
        TemplateRenderScope scope,
        ChannelContext channel,
        CancellationToken cancellationToken
    )
    {
        KeyValuePair<string, SessionChatter>[] chatters = channel.SessionChatters.ToArray();
        if (chatters.Length == 0)
            return chatters;

        HiddenPeople hidden = await HiddenViewers.ForAsync(
            scope,
            scopes,
            channel.BroadcasterId,
            cancellationToken
        );
        return [.. chatters.Where(pair => !hidden.HasAccount(pair.Value.Provider, pair.Key))];
    }

    /// <summary>The display names in a fixed order, so a seeded draw is repeatable.</summary>
    private static List<string> InDrawOrder(
        IEnumerable<KeyValuePair<string, SessionChatter>> chatters
    ) =>
        [
            .. chatters
                .Select(pair => pair.Value.DisplayName)
                .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
                .ThenBy(name => name, StringComparer.Ordinal),
        ];

    /// <summary>
    /// The chatters without the viewer who triggered the render: by platform id (<c>user.id</c>) when the render
    /// knows it, else by display name (<c>user</c>).
    /// </summary>
    private static IEnumerable<KeyValuePair<string, SessionChatter>> OthersOf(
        TemplateRenderScope scope,
        IEnumerable<KeyValuePair<string, SessionChatter>> chatters
    )
    {
        scope.Variables.TryGetValue("user.id", out string? userId);
        scope.Variables.TryGetValue("user", out string? display);

        return chatters.Where(pair =>
            (userId is not null) switch
            {
                true => !string.Equals(pair.Key, userId, StringComparison.OrdinalIgnoreCase),
                false => !string.Equals(
                    pair.Value.DisplayName,
                    display,
                    StringComparison.OrdinalIgnoreCase
                ),
            }
        );
    }

    private static TemplateHelperEntry Row(string key, string sample) =>
        ComposingRows.Row(key, sample, TemplateHelperFreshness.Memory);
}
