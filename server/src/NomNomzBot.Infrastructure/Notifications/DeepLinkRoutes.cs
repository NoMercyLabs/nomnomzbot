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

using NomNomzBot.Domain.Platform;

namespace NomNomzBot.Infrastructure.Notifications;

/// <summary>
/// Every place an inbox notice can open. The dashboard maps each value to a page, and a dashboard test reads this
/// file, so a value without a page fails there.
/// </summary>
public static class DeepLinkRoutes
{
    /// <summary>For a notice that opens nothing: the dashboard then shows no Open button.</summary>
    public const string NoPage = "";
    public const string Home = "home";
    public const string Overlays = "overlays";
    public const string Scripts = "scripts";
    public const string Obs = "obs";
    public const string Music = "music/now-playing";
    public const string SongRequests = "music/song-requests";
    public const string Tts = "tts";
    public const string TtsKeys = "tts?view=keys";
    public const string Economy = "economy";
    public const string ChannelPoints = "channel-points";
    public const string Settings = "settings";
    public const string Integrations = "integrations";
    public const string GrantPermissions = "integrations?grant=permissions";
    public const string Discord = "discord";
    public const string Webhooks = "webhooks";
    public const string ApiDevices = "api-devices";
    public const string Timers = "triggers-timers/timers";
    public const string EventResponses = "event-responses/responses";
    public const string Pipelines = "pipelines";
    public const string PeopleOverview = "people/overview";
    public const string Roles = "people/roles";
    public const string Reports = "reports";
    public const string Banned = "banned";
    public const string UnbanRequests = "unban-requests";
    public const string ChatOneChannel = "chat/one-channel";

    // The dashboard knows ids in their wire form, so the address carries that form.
    public static string Widget(Guid widgetId) => $"overlays?id={OwnedIdCodec.Encode(widgetId)}";

    public static string Script(Guid scriptId) => $"scripts?script={OwnedIdCodec.Encode(scriptId)}";
}
