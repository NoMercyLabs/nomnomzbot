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

using System.Collections.Concurrent;
using NomNomzBot.Application.MediaShare.Dtos;

namespace NomNomzBot.Infrastructure.MediaShare.Playback;

/// <summary>What each channel's media-share player last reported. A channel with no report is idle.</summary>
public interface IMediaPlayerStateStore
{
    MediaPlayerStateDto Get(Guid broadcasterId);

    void Set(Guid broadcasterId, MediaPlayerStateDto state);

    /// <summary>Whether a lockdown paused the player, so it goes on by itself after the lockdown.</summary>
    bool IsHeld(Guid broadcasterId);

    void SetHeld(Guid broadcasterId, bool held);
}

public sealed class MediaPlayerStateStore : IMediaPlayerStateStore
{
    private readonly ConcurrentDictionary<Guid, MediaPlayerStateDto> _states = new();
    private readonly ConcurrentDictionary<Guid, bool> _held = new();

    public MediaPlayerStateDto Get(Guid broadcasterId) =>
        _states.GetValueOrDefault(broadcasterId, MediaPlayerStateDto.Idle);

    public void Set(Guid broadcasterId, MediaPlayerStateDto state) =>
        _states[broadcasterId] = state;

    public bool IsHeld(Guid broadcasterId) => _held.GetValueOrDefault(broadcasterId);

    public void SetHeld(Guid broadcasterId, bool held) => _held[broadcasterId] = held;
}
