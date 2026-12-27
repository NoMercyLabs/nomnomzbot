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

using NomNomzBot.Application.Common.Consequences;

namespace NomNomzBot.Infrastructure.Commands;

/// <summary>
/// The surface keys of a <see cref="Application.Commands.Services.BindingUsage"/> and the delete-preview
/// category each one counts under.
/// </summary>
internal static class BindingSurfaces
{
    public const string Command = "command";
    public const string Pipeline = "pipeline";
    public const string Timer = "timers";
    public const string Reward = "reward";
    public const string EventResponse = "event-response";
    public const string ChatTrigger = "chat-trigger";
    public const string Giveaway = "giveaway";
    public const string CatalogItem = "catalog-item";
    public const string Webhook = "webhook";
    public const string ScheduledTask = "scheduled-task";
    public const string ChatFilter = "chat-filter";
    public const string Channel = "channel";

    public static string CategoryKeyOf(string surface) =>
        surface switch
        {
            Command => BlastRadiusCategoryKeys.Commands,
            Pipeline => BlastRadiusCategoryKeys.Pipelines,
            Reward => BlastRadiusCategoryKeys.Rewards,
            Timer => BlastRadiusCategoryKeys.Timers,
            EventResponse => BlastRadiusCategoryKeys.EventResponses,
            ChatTrigger => BlastRadiusCategoryKeys.ChatTriggers,
            Giveaway => BlastRadiusCategoryKeys.Giveaways,
            CatalogItem => BlastRadiusCategoryKeys.CatalogItems,
            _ => BlastRadiusCategoryKeys.OtherCommandBindings,
        };
}
