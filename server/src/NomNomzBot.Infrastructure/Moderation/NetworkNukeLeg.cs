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

using System.Text.Json;
using NomNomzBot.Domain.Moderation.Entities;
using RecordEntity = NomNomzBot.Domain.Platform.Entities.Record;

namespace NomNomzBot.Infrastructure.Moderation;

/// <summary>
/// What a network nuke did in one channel, with the stored record behind it. A change lands in the record; the
/// caller saves.
/// </summary>
internal sealed class NetworkNukeLeg(
    NetworkNukeBatch nuke,
    RecordEntity record,
    NetworkNukeService.NukeActionData data
)
{
    public NetworkNukeBatch Nuke => nuke;

    public NetworkNukeService.NukeActionData Data => data;

    public DateTime PlacedAt => data.PlacedAt ?? nuke.CreatedAt;

    /// <summary>What it did, as a <see cref="MassBanAction"/>.</summary>
    public string Action =>
        data.Action switch
        {
            NetworkNukeService.RestrictAction => MassBanAction.Restrict,
            _ => MassBanAction.Ban,
        };

    /// <summary>Whether the nuke still answers for this account here.</summary>
    public bool StillHolds => data.StillHolds(nuke.Status);

    /// <summary>
    /// Whether this leg can answer for a ban or restriction another request placed at that moment. One that came
    /// later met it. An older restriction counts too, because the bot may not know the channel; an older ban does
    /// not, because Twitch refuses a second one.
    /// </summary>
    public bool CanTakeOver(DateTime placedAt)
    {
        if (nuke.Status == NetworkNukeStatus.Reverted || data.TakenBack)
            return false;
        return PlacedAt >= placedAt
            || data is { Action: NetworkNukeService.RestrictAction, HeldBefore: not true };
    }

    public void TakeOver(DateTime placedAt)
    {
        // Only a note: a leg that acted itself has to stay in the action log.
        data.TookOver |= data.HeldBefore == true;
        data.HeldBefore = false;
        data.PlacedAt = placedAt;
        Store();
    }

    public void MarkTakenBack()
    {
        data.TakenBack = true;
        Store();
    }

    public void MarkTakeBackFailed()
    {
        data.TakenBack = false;
        data.TakeBackFailed = true;
        Store();
    }

    private void Store() => record.Data = JsonSerializer.Serialize(data);
}
