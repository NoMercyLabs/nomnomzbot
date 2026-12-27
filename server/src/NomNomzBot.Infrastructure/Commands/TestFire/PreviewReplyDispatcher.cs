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

using NomNomzBot.Application.Chat.Services;
using NomNomzBot.Infrastructure.Platform;

namespace NomNomzBot.Infrastructure.Commands.TestFire;

/// <summary>
/// The reply dispatcher of a preview: nothing is sent. It reports the line as not sent to chat, so nothing is
/// read aloud either, and as shown, so the recorder keeps the line.
/// </summary>
[RegisteredByHand]
internal sealed class PreviewReplyDispatcher : IReplyDispatcher
{
    public Task<ReplyOutcome> DispatchAsync(
        ReplyRequest request,
        CancellationToken cancellationToken = default
    ) => Task.FromResult(new ReplyOutcome(false, true, false));
}
