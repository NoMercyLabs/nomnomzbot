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

namespace NomNomzBot.Domain.Commands.ValueObjects;

/// <summary>The effects a command run names on its <see cref="CommandOutcome"/>.</summary>
public static class CommandEffects
{
    /// <summary>The bot answered in the platform chat.</summary>
    public const string ChatReply = "chat_reply";

    /// <summary>The reply went to the chat overlay.</summary>
    public const string OverlayReply = "overlay_reply";

    /// <summary>A sound played.</summary>
    public const string Sound = "sound";

    /// <summary>An overlay widget got an event.</summary>
    public const string Overlay = "overlay";

    /// <summary>A pipeline ran; its name is on <see cref="CommandOutcome.PipelineName"/>.</summary>
    public const string Pipeline = "pipeline";

    /// <summary>A song request was handled; the result is on <see cref="CommandOutcome.SongRequest"/>.</summary>
    public const string SongRequest = "song_request";
}
