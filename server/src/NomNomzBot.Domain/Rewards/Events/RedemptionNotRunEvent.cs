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

namespace NomNomzBot.Domain.Rewards.Events;

/// <summary>
/// A channel point redemption the bot could not run: the reward has nothing to run, its run failed, or the text
/// it only reads aloud was refused. The redemption was refunded (or the refund failed) and the streamer gets a
/// notice.
/// </summary>
[Event(visibility: EventVisibility.Internal)]
public sealed class RedemptionNotRunEvent : DomainEventBase
{
    /// <summary>The reason does not name a run: the reward has no pipeline, command, action or reply.</summary>
    public const string NothingToRun = "nothing_to_run";

    /// <summary>The reason names a run that failed.</summary>
    public const string RunFailed = "run_failed";

    /// <summary>The reward only reads text aloud, and the channel's text-to-speech characters are used up.</summary>
    public const string SpeechAllowanceSpent = "speech_allowance_spent";

    /// <summary>The reward only reads text aloud, and the text-to-speech service refused the line.</summary>
    public const string SpeechRefused = "speech_refused";

    /// <summary>The title of the reward.</summary>
    public required string RewardTitle { get; init; }

    /// <summary>The Twitch id of the redemption.</summary>
    public required string RedemptionId { get; init; }

    /// <summary>The name of the viewer who redeemed it.</summary>
    public required string ViewerDisplayName { get; init; }

    /// <summary>Why it did not run: one of the reason constants on this event.</summary>
    public required string Reason { get; init; }

    /// <summary>Whether Twitch accepted the refund, so the viewer has the points back.</summary>
    public required bool Refunded { get; init; }
}
