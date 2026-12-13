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

namespace NomNomzBot.Infrastructure.Moderation.ViewerContentPurge;

/// <summary>
/// One place where a viewer puts content on the stream (song queue, TTS approval queue, media share queue,
/// redemption queue) or holds access to the channel. A ban runs every purge; a timeout runs those that
/// <see cref="AppliesToTimeout"/>, and only when the channel turned that on.
/// </summary>
public interface IViewerContentPurge
{
    /// <summary>A short name of the place, for the log line.</summary>
    string Place { get; }

    /// <summary>Whether an opted-in timeout also runs this purge. Access is only ever taken away by a ban.</summary>
    bool AppliesToTimeout { get; }

    /// <summary>Removes the viewer's content here. Returns how many items left.</summary>
    Task<int> PurgeAsync(PurgedViewer viewer, CancellationToken ct = default);
}
