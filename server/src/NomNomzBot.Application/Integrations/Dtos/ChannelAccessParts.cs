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

namespace NomNomzBot.Application.Integrations.Dtos;

/// <summary>
/// The names <see cref="ChannelTokenRevocationDto"/> uses for the parts that are not a provider or a supporter
/// source; those two go by their own key. The dashboard turns every name into words.
/// </summary>
public static class ChannelAccessParts
{
    public const string Obs = "obs";
    public const string VTubeStudio = "vts";
    public const string SupporterSources = "supporters";
    public const string OutboundWebhooks = "outbound_webhooks";
    public const string InboundWebhooks = "inbound_webhooks";
    public const string CustomFeeds = "custom_feeds";
    public const string StoredConnections = "connections";
    public const string OwnBot = "own_bot";
    public const string StoredServiceDetails = "service_details";
    public const string ApiKeys = "api_keys";
    public const string AzureVoiceKey = "azure_tts";
    public const string ElevenLabsVoiceKey = "elevenlabs";
    public const string OwnSpotifyApp = "spotify_app";
    public const string DiscordServerMember = "discord_server";
}
