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

using NomNomzBot.Domain.Moderation.Enums;
using NomNomzBot.Domain.Platform;

namespace NomNomzBot.Domain.Moderation.Entities;

/// <summary>
/// One unban appeal a banned viewer filed on Twitch, kept so the spam check can mark it. The verdict is
/// information for the moderator only: nothing bans, times out or restricts anyone because of an appeal.
/// </summary>
public class UnbanAppeal : BaseEntity, ITenantScoped
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid BroadcasterId { get; set; }

    /// <summary>The Twitch id of the unban request. One appeal row per request.</summary>
    public string TwitchRequestId { get; set; } = string.Empty;

    /// <summary>The Twitch user id of the banned viewer who asked.</summary>
    public string RequesterTwitchId { get; set; } = string.Empty;

    public string RequesterLogin { get; set; } = string.Empty;

    /// <summary>The appeal message exactly as the viewer wrote it.</summary>
    public string Text { get; set; } = string.Empty;

    public UnbanAppealVerdict Verdict { get; set; }

    /// <summary>Why the check marked the appeal. Empty when the appeal is unmarked.</summary>
    public string VerdictReason { get; set; } = string.Empty;
}
