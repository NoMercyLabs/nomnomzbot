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

using NomNomzBot.Application.Contracts.Tts;

namespace NomNomzBot.Api.Hubs;

/// <summary>
/// Sends a speech command to the channel's TTS page through the <see cref="IWidgetNotifier"/> SignalR hub, and
/// refunds the paid lines a clear dropped before they played.
/// </summary>
internal sealed class TtsPlaybackControlAdapter(
    IWidgetNotifier notifier,
    ITtsClearedQueueRefund clearedQueueRefund
) : ITtsPlaybackControl
{
    public async Task SendAsync(Guid broadcasterId, string command, CancellationToken ct = default)
    {
        await notifier.TtsQueueControlAsync(broadcasterId.ToString(), command, ct);
        if (command == TtsPlaybackCommands.Clear)
            await clearedQueueRefund.RefundClearedAsync(broadcasterId, ct);
    }
}
