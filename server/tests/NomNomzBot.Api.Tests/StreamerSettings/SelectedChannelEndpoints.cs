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

namespace NomNomzBot.Api.Tests.StreamerSettings;

/// <summary>
/// The endpoints that work on the channel the person selected, each with its reason. A path that ends in
/// <c>/*</c> covers itself and everything below it; any other path covers only itself. A method in front of
/// the path covers only that method.
/// </summary>
internal static class SelectedChannelEndpoints
{
    private const string Channel = "channels/{channelId}";
    private const string OneForAllPlatformsLater = "see WP-DOC-227";
    private const string RightsPerChannel = "roles and rights are given per channel";
    private const string PlatformThing = "it lives on the platform of that channel";
    private const string OneChat = "it is about the people and messages of one chat";
    private const string ChannelItself = "it is about the channel itself";
    private const string OwnRecords = "it shows what happened on that channel";
    private const string OwnConnection = "each connection works for its own channel";
    private const string OwnPerson = "it is about the signed-in person, not about a setting";

    public static IReadOnlyDictionary<string, string> Reasons { get; } =
        new Dictionary<string, string>
        {
            [$"{Channel}/action-permissions/*"] = RightsPerChannel,
            [$"{Channel}/permissions/*"] = RightsPerChannel,
            [$"{Channel}/permits/*"] = RightsPerChannel,
            [$"{Channel}/roles/*"] = RightsPerChannel,
            [$"{Channel}/trust/*"] = RightsPerChannel,
            [$"{Channel}/automation/*"] = RightsPerChannel,
            ["automation/*"] = RightsPerChannel,

            [$"{Channel}/rewards/*"] = PlatformThing,
            [$"{Channel}/live-ops/*"] = PlatformThing,
            [$"{Channel}/stream/*"] = PlatformThing,
            [$"{Channel}/guest-star/*"] = PlatformThing,
            [$"{Channel}/clips/*"] = PlatformThing,
            [$"{Channel}/eventsub/*"] = PlatformThing,
            [$"{Channel}/moderation/blocked-terms/*"] = PlatformThing,
            [$"{Channel}/moderation/automod/twitch"] = PlatformThing,
            [$"{Channel}/moderation/automod/queue/*"] = PlatformThing,
            ["twitch/diagnostics/*"] = PlatformThing,

            [$"{Channel}/chat/*"] = OneChat,
            [$"{Channel}/chat-identity/*"] = OneChat,
            [$"{Channel}/community/*"] = OneChat,
            [$"{Channel}/moderation/actions/*"] = OneChat,
            [$"{Channel}/moderation/bans/*"] = OneChat,
            [$"{Channel}/moderation/chat/clear"] = OneChat,
            [$"{Channel}/moderation/escalation/users/{{userId}}/reset"] = OneChat,
            [$"{Channel}/moderation/history/*"] = OneChat,
            [$"{Channel}/moderation/log"] = OneChat,
            [$"{Channel}/moderation/mass-ban-opt-in"] = OneChat,
            [$"{Channel}/moderation/moderators/*"] = OneChat,
            [$"{Channel}/moderation/network-block-opt-in"] = OneChat,
            [$"{Channel}/moderation/notes/*"] = OneChat,
            [$"{Channel}/moderation/nuke/*"] = OneChat,
            [$"{Channel}/moderation/protection-status"] = OneChat,
            [$"{Channel}/moderation/raid-assessments"] = OneChat,
            [$"{Channel}/moderation/raid-waves/*"] = OneChat,
            [$"{Channel}/moderation/reports/*"] = OneChat,
            [$"{Channel}/moderation/shared-bans/*"] = OneChat,
            [$"{Channel}/moderation/shared-restrictions/*"] = OneChat,
            [$"{Channel}/moderation/shield"] = OneChat,
            [$"{Channel}/moderation/shoutout"] = OneChat,
            [$"{Channel}/moderation/shoutout-suggestions/*"] = OneChat,
            [$"{Channel}/moderation/spam-defense/own-name-removal"] = OneChat,
            [$"{Channel}/moderation/stats"] = OneChat,
            [$"{Channel}/moderation/suspicious/*"] = OneChat,
            [$"{Channel}/moderation/unban-requests/*"] = OneChat,
            [$"{Channel}/moderation/users/*"] = OneChat,
            [$"{Channel}/moderation/warn"] = OneChat,
            [$"{Channel}/spam-defense/campaigns"] = OneChat,
            [$"{Channel}/spam-defense/detections/*"] = OneChat,
            [$"{Channel}/spam-defense/follow-bot-blocks/*"] = OneChat,
            [$"{Channel}/spam-defense/lockdown/*"] = OneChat,
            ["users"] = OneChat,

            [$"GET {Channel}"] = ChannelItself,
            [$"DELETE {Channel}"] = ChannelItself,
            [$"{Channel}/join"] = ChannelItself,
            [$"{Channel}/leave"] = ChannelItself,
            [$"{Channel}/delete-preview"] = ChannelItself,
            [$"{Channel}/restore"] = ChannelItself,
            [$"{Channel}/reset-preview"] = ChannelItself,
            [$"{Channel}/reset"] = ChannelItself,
            [$"{Channel}/render-manifest"] = ChannelItself,
            [$"{Channel}/billing/*"] = ChannelItself,
            [$"{Channel}/scopes"] = ChannelItself,
            [$"{Channel}/bot/*"] = ChannelItself,
            [$"auth/twitch/{Channel}/bot/*"] = ChannelItself,
            [$"{Channel}/federation/*"] = ChannelItself,
            [$"{Channel}/notifications/*"] = ChannelItself,
            ["channels/moderated/{twitchBroadcasterId}/enter"] = ChannelItself,

            [$"{Channel}/analytics/*"] = OwnRecords,
            [$"{Channel}/pipeline-executions/*"] = OwnRecords,
            [$"event-store/{Channel}/*"] = OwnRecords,
            ["dashboard/{channelId}/*"] = OwnRecords,

            [$"{Channel}/webhooks/*"] = OwnConnection,
            [$"{Channel}/integrations"] = OwnConnection,
            [$"{Channel}/integrations/status"] = OwnConnection,
            [$"{Channel}/integrations/spotify/*"] = OwnConnection,
            [$"{Channel}/integrations/{{integrationId}}/*"] = OwnConnection,
            [$"{Channel}/integrations/{{provider}}/*"] = OwnConnection,
            ["supporters/*"] = OwnConnection,

            [$"{Channel}/viewer/me/*"] = OwnPerson,

            [$"{Channel}/actions/run"] = "it runs one action in the chat that is open",
            [$"{Channel}/event-responses/{{eventType}}/test"] =
                "it reads the main channel's response itself and runs it in the open chat",
            [$"{Channel}/pipelines/{{id}}/test-run"] =
                "it reads the main channel's pipeline itself and runs it in the open chat",
            ["assets/file/{channelId}/{name}"] =
                "a saved file address names the channel that holds the file",

            [$"{Channel}/chat-polls/*"] = OneForAllPlatformsLater,
            [$"{Channel}/client-flags"] = OneForAllPlatformsLater,
            [$"{Channel}/egress-allowlist/*"] = OneForAllPlatformsLater,
            [$"{Channel}/features/*"] = OneForAllPlatformsLater,
            [$"{Channel}/moderation/shoutout-overrides/*"] = OneForAllPlatformsLater,
            [$"{Channel}/music/*"] = OneForAllPlatformsLater,
            [$"{Channel}/obs/*"] = OneForAllPlatformsLater,
            [$"{Channel}/tts/*"] = OneForAllPlatformsLater,
            [$"{Channel}/voice-triggers/*"] = OneForAllPlatformsLater,
            [$"{Channel}/vts/*"] = OneForAllPlatformsLater,
            ["engagement/*"] = OneForAllPlatformsLater,
            ["quotes/*"] = OneForAllPlatformsLater,
            ["viewers/{viewerId}/data/*"] = OneForAllPlatformsLater,
        };

    /// <summary>Marked endpoints without a RequireAction, each with the reason it has none.</summary>
    public static IReadOnlyDictionary<string, string> MarkedWithoutRight { get; } =
        new Dictionary<string, string>
        {
            [$"{Channel}/integrations/discord/callback/start"] =
                "the browser opens it as a plain link; Discord asks the server admin",
            [$"{Channel}/platform-templates/{{definitionId}}/install"] =
                "the service checks the write right of the kind it installs",
            [$"{Channel}/platform-templates/{{definitionId}}/copies/{{rowId}}/update"] =
                "the service checks the write right of the kind it updates",
            [$"{Channel}/economy/accounts/me"] = "a viewer reads only their own points",
        };

    /// <summary>Whether a key of these tables covers the endpoint.</summary>
    public static bool Covers(string key, string method, string path)
    {
        string[] parts = key.Split(' ');
        if (parts.Length == 2 && parts[0] != method)
            return false;

        string covered = parts[^1];
        if (!covered.EndsWith("/*"))
            return path == covered;

        string root = covered[..^2];
        return path == root || path.StartsWith($"{root}/", StringComparison.Ordinal);
    }
}
