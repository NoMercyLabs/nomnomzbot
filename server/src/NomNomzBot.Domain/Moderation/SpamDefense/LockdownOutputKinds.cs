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

namespace NomNomzBot.Domain.Moderation.SpamDefense;

/// <summary>
/// Which stream output an overlay event belongs to. Null means a raid cannot drive it (music, goals, polls,
/// games) or it only takes something away (deletes and clears), so a lockdown leaves it alone.
/// </summary>
public static class LockdownOutputKinds
{
    private const string SupporterPrefix = "supporter.";

    private static readonly Dictionary<string, LockdownOutput> Kinds = new(StringComparer.Ordinal)
    {
        ["ChatMessage"] = LockdownOutput.OverlayChat,
        ["ChatMessageEnriched"] = LockdownOutput.OverlayChat,
        ["tts_speak"] = LockdownOutput.Tts,
        ["follow"] = LockdownOutput.Alerts,
        ["subscription"] = LockdownOutput.Alerts,
        ["resub"] = LockdownOutput.Alerts,
        ["gift"] = LockdownOutput.Alerts,
        ["cheer"] = LockdownOutput.Alerts,
        ["raid"] = LockdownOutput.Alerts,
        ["raid_recap.show"] = LockdownOutput.Alerts,
        ["reward_redeemed"] = LockdownOutput.Alerts,
        ["hype_train_begin"] = LockdownOutput.Alerts,
        ["hype_train_progress"] = LockdownOutput.Alerts,
        ["hype_train_end"] = LockdownOutput.Alerts,
        ["shoutout_received"] = LockdownOutput.Alerts,
        ["shoutout_sent"] = LockdownOutput.Alerts,
        ["shoutout_clip_play"] = LockdownOutput.Alerts,
        ["ban"] = LockdownOutput.Alerts,
        ["timeout"] = LockdownOutput.Alerts,
        ["unban"] = LockdownOutput.Alerts,
        ["moderator_added"] = LockdownOutput.Alerts,
        ["moderator_removed"] = LockdownOutput.Alerts,
        ["vip_added"] = LockdownOutput.Alerts,
        ["vip_removed"] = LockdownOutput.Alerts,
        ["event_response"] = LockdownOutput.Alerts,
        ["media_pop_show"] = LockdownOutput.Alerts,
        ["stage_effect"] = LockdownOutput.Alerts,
    };

    public static LockdownOutput? Of(string eventType) =>
        eventType.StartsWith(SupporterPrefix, StringComparison.Ordinal) switch
        {
            true => LockdownOutput.Alerts,
            false => Kinds.TryGetValue(eventType, out LockdownOutput kind) ? kind : null,
        };
}
