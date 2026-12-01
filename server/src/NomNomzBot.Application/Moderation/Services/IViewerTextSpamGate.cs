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

namespace NomNomzBot.Application.Moderation.Services;

/// <summary>
/// Text a viewer typed anywhere other than chat: a reward's input, a cheer or resub message, a song request,
/// a media share note. <paramref name="SourceId"/> is the id of the thing that carried it (the redemption id,
/// for example); it is never a chat message id, so nothing is deleted on the platform.
/// </summary>
public sealed record ViewerTextEntry(
    Guid BroadcasterId,
    string Provider,
    string SourceId,
    string PlatformUserId,
    string UserLogin,
    string DisplayName,
    string Text
);

/// <summary>
/// The spam check for every entry point that takes a viewer's text (Stoney, 2026-12-01: "run the spam at
/// every user facing entry point"). Chat has its own handler; everything else asks here before it speaks,
/// shows or forwards the text. One call evaluates the text, carries out the verdict against the account, and
/// answers whether the caller must stop.
/// </summary>
public interface IViewerTextSpamGate
{
    /// <summary>
    /// True when the text is spam that the channel's settings act on. The sender has then already been
    /// actioned, and the caller must not speak, show or forward the text. False when the text passed, when
    /// the channel observes in dry run, when spam defense is off, and when the sender is the streamer or a
    /// moderator.
    /// </summary>
    Task<bool> BlocksAsync(ViewerTextEntry entry, CancellationToken ct = default);
}
