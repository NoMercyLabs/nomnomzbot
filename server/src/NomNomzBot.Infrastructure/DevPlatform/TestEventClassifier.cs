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

using System.Text.Json.Nodes;
using NomNomzBot.Application.DevPlatform.Services;
using NomNomzBot.Domain.Identity.Enums;

namespace NomNomzBot.Infrastructure.DevPlatform;

/// <summary>
/// Sorts a catalog event into the browsing category and platform of the test-event library. Both come from the
/// event's own domain module (the namespace segment after <c>NomNomzBot.Domain.</c>, the same segment the wire
/// name starts with), never from a list of events.
/// </summary>
internal static class TestEventClassifier
{
    public const string Other = "other";

    // A module lists its category once; an unlisted module is "other".
    private static readonly IReadOnlyDictionary<string, string> CategoryByModule = new Dictionary<
        string,
        string
    >(StringComparer.Ordinal)
    {
        ["chat"] = "chat",
        ["commands"] = "chat",
        ["quotes"] = "chat",
        ["community"] = "community",
        ["engagement"] = "community",
        ["identity"] = "community",
        ["rewards"] = "money",
        ["economy"] = "money",
        ["billing"] = "money",
        ["supporters"] = "money",
        ["giveaways"] = "money",
        ["marketplace"] = "money",
        ["moderation"] = "moderation",
        ["stream"] = "stream",
        ["music"] = "stream",
        ["obs"] = "stream",
        ["vts"] = "stream",
        ["tts"] = "stream",
        ["mediashare"] = "stream",
        ["widgets"] = "stream",
        ["customevents"] = "custom",
        ["customcode"] = "custom",
        ["webhooks"] = "custom",
    };

    public static string CategoryOf(EventDescriptor descriptor) =>
        CategoryByModule.GetValueOrDefault(ModuleOf(descriptor), Other);

    /// <summary>
    /// The platform that delivers the event. A provider-scoped event names it in its own sample; a Discord event
    /// is Discord's; an event with a real EventSub fixture is Twitch's; the rest the bot raises itself.
    /// </summary>
    public static string PlatformOf(EventDescriptor descriptor, JsonObject officialSample)
    {
        if (
            officialSample["provider"] is JsonValue provider
            && provider.TryGetValue(out string? named)
            && !string.IsNullOrEmpty(named)
        )
            return named.ToLowerInvariant();
        if (ModuleOf(descriptor) == "discord")
            return "discord";
        return EventSamplePayloads.ByWireName.ContainsKey(descriptor.WireName) switch
        {
            true => AuthEnums.Platform.Twitch,
            false => "bot",
        };
    }

    private static string ModuleOf(EventDescriptor descriptor)
    {
        int dot = descriptor.WireName.IndexOf('.', StringComparison.Ordinal);
        return dot < 0 ? descriptor.WireName : descriptor.WireName[..dot];
    }
}
