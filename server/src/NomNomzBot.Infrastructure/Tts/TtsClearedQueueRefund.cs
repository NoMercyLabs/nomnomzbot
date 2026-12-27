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

using Microsoft.Extensions.Logging;
using NomNomzBot.Application.Contracts.Tts;
using NomNomzBot.Application.Rewards.Services;

namespace NomNomzBot.Infrastructure.Tts;

/// <summary>Refunds the paid lines a cleared overlay queue dropped unheard (see <see cref="ITtsClearedQueueRefund"/>).</summary>
public sealed class TtsClearedQueueRefund(
    TtsPaidLineLedger ledger,
    TtsPlaybackReports reports,
    IRewardService rewards,
    ILogger<TtsClearedQueueRefund> logger
) : ITtsClearedQueueRefund
{
    public TtsQueueClear Begin(Guid broadcasterId) =>
        new(reports.OpenClear(broadcasterId), broadcasterId, ledger.SentAndWaiting(broadcasterId));

    // No cancellation: the queue is empty by now, so a closed dashboard tab must not cost viewers their points.
    public async Task<int> FinishAsync(TtsQueueClear clear, bool pageIsOpen)
    {
        // The page reports a started line before it answers the clear, so after the answer every heard line is known.
        IReadOnlyList<int> dropped = await reports.AnswerAsync(
            clear,
            wait: pageIsOpen && ledger.HasWaiting(clear.BroadcasterId)
        );
        int refunded = 0;
        foreach (
            TtsRequestSource source in ledger.TakeUnheard(
                clear.BroadcasterId,
                clear.WaitingLineIds.Concat(dropped)
            )
        )
            if (
                await TtsRedemptionRefund.RefundAsync(
                    rewards,
                    logger,
                    clear.BroadcasterId,
                    source,
                    "overlay queue cleared",
                    CancellationToken.None
                )
            )
                refunded++;

        return refunded;
    }
}
