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
using NomNomzBot.Application.Widgets.Services;

namespace NomNomzBot.Api.Hubs;

/// <summary>
/// Sends a speech command to the channel's TTS page through the <see cref="IWidgetNotifier"/> SignalR hub, and
/// refunds the paid lines a clear dropped before anybody heard them.
/// </summary>
internal sealed class TtsPlaybackControlAdapter(
    IWidgetNotifier notifier,
    ITtsClearedQueueRefund clearedQueueRefund,
    IOverlayPresenceRegistry presence
) : ITtsPlaybackControl
{
    public async Task SendAsync(Guid broadcasterId, string command, CancellationToken ct = default)
    {
        if (command != TtsPlaybackCommands.Clear)
        {
            await notifier.TtsQueueControlAsync(broadcasterId.ToString(), command, ct: ct);
            return;
        }

        bool pageIsOpen = presence.GetTtsTarget(broadcasterId) is not null;
        TtsQueueClear clear = clearedQueueRefund.Begin(broadcasterId);
        await notifier.TtsQueueControlAsync(broadcasterId.ToString(), command, clear.Id, ct);
        await clearedQueueRefund.FinishAsync(clear, pageIsOpen);
    }
}
