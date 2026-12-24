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

namespace NomNomzBot.Infrastructure.Identity;

/// <summary>
/// The static registry mapping a feature key to the Twitch scopes it requires (identity-auth §3.4a). The
/// single source of truth for progressive, grant-aware scope decisions: enabling a feature consults this to
/// know whether the connection already holds what it needs (no OAuth) or must request a delta, and a
/// dropped scope disables exactly the features whose entry is no longer satisfied.
/// </summary>
public static class FeatureScopeMap
{
    private static readonly IReadOnlyDictionary<string, IReadOnlyList<string>> Map = new Dictionary<
        string,
        IReadOnlyList<string>
    >(StringComparer.OrdinalIgnoreCase)
    {
        ["subscriptions"] = ["channel:read:subscriptions"],
        ["bits"] = ["bits:read"],
        ["redemptions"] = ["channel:read:redemptions", "channel:manage:redemptions"],
        ["raids"] = ["channel:manage:raids"],
        ["broadcast"] = ["channel:manage:broadcast"],
        ["polls"] = ["channel:read:polls", "channel:manage:polls"],
        ["predictions"] = ["channel:read:predictions", "channel:manage:predictions"],
        ["followers"] = ["moderator:read:followers"],
        ["moderation"] = ["moderator:manage:banned_users", "moderator:manage:chat_messages"],
        ["announcements"] = ["moderator:manage:announcements"],
        ["automod"] = ["moderator:manage:automod"],
        ["vips"] = ["channel:read:vips", "channel:manage:vips"],
        ["chat_read"] = ["user:read:chat"],
        ["chat_send"] = ["user:write:chat"],
        // Broadcaster-side half of the chatbot badge: channel:bot lets the bot appear as a bot in this channel
        // (the bot-side half, user:bot, rides the bot's own grant, not the streamer's).
        ["bot_badge"] = ["channel:bot"],
        ["chat_emotes"] = ["user:read:emotes"],
        ["chat_color"] = ["user:manage:chat_color"],
        // Core proactive management jobs (roles-permissions §4): editor-role sync reads channel editors, and the
        // bot self-mod on join makes the bot a channel moderator. Both scopes ride the base streamer grant now,
        // so these entries mainly give a stale-token streamer a NAMED gap to grant rather than a raw scope row.
        ["management_roles"] = ["channel:read:editors"],
        ["bot_moderator"] = ["channel:manage:moderators"],
        // Not a toggle the operator enables — it names the gap behind the channel switcher's "channels you
        // moderate" list (aa506ff1 trimmed it out of the login base). Giving it a feature key here is what makes
        // the existing generic missing-scope banner describe the gap instead of showing a bare scope string.
        ["moderated_channels"] = ["user:read:moderated_channels"],
    };

    /// <summary>
    /// The full feature→scopes registry, for callers that need the whole matrix rather than one lookup (the
    /// scope-diagnostics endpoint flattens this into its per-feature requirement rows). Read-only.
    /// </summary>
    public static IReadOnlyDictionary<string, IReadOnlyList<string>> Features => Map;

    /// <summary>The scopes <paramref name="featureKey"/> needs, or an empty list when the feature is unknown.</summary>
    public static IReadOnlyList<string> RequiredScopesFor(string featureKey) =>
        Map.TryGetValue(featureKey, out IReadOnlyList<string>? scopes) ? scopes : [];

    /// <summary>
    /// The first feature whose required-scope set contains <paramref name="scope"/>, or null when no offered
    /// feature needs it (a raw Helix scope detected outside the feature registry). Used to attribute a
    /// runtime-detected gap to a feature for the dashboard grouping.
    /// </summary>
    public static string? FeatureForScope(string scope) =>
        Map.FirstOrDefault(kv => kv.Value.Contains(scope, StringComparer.OrdinalIgnoreCase)).Key;

    /// <summary>Every feature whose required scopes are a subset of <paramref name="grantedScopes"/>.</summary>
    public static IReadOnlyList<string> FeaturesSatisfiedBy(
        IReadOnlyCollection<string> grantedScopes
    )
    {
        HashSet<string> granted = new(grantedScopes, StringComparer.OrdinalIgnoreCase);
        return [.. Map.Where(kv => kv.Value.All(granted.Contains)).Select(kv => kv.Key)];
    }
}
