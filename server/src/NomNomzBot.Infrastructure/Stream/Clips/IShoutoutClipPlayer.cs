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

using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Twitch;

namespace NomNomzBot.Infrastructure.Stream.Clips;

/// <summary>Plays a random clip of a shoutout target on the channel's <c>shoutout_clip</c> overlay widget.</summary>
public interface IShoutoutClipPlayer
{
    /// <summary>
    /// Picks a clip of <paramref name="target"/> and sends it to the open overlay. Fails with
    /// <see cref="ShoutoutClipPlayer.OverlayAbsent"/> (no clip is read) or <see cref="ShoutoutClipPlayer.NoClips"/>.
    /// </summary>
    Task<Result<ShoutoutClip>> PlayAsync(
        Guid broadcasterId,
        TwitchUser target,
        CancellationToken ct
    );

    /// <summary>True while the channel's clip widget is installed, enabled and open in a browser source.</summary>
    Task<bool> IsAvailableAsync(Guid broadcasterId, CancellationToken ct);
}

/// <summary>The clip that was sent to the overlay.</summary>
public sealed record ShoutoutClip(string ClipId, string Title, string CreatorName);
