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

/// <summary>Refunds the paid lines a cleared overlay queue dropped before they played (see <see cref="ITtsClearedQueueRefund"/>).</summary>
public sealed class TtsClearedQueueRefund(
    TtsPaidLineLedger ledger,
    IRewardService rewards,
    TimeProvider clock,
    ILogger<TtsClearedQueueRefund> logger
) : ITtsClearedQueueRefund
{
    public async Task<int> RefundClearedAsync(Guid broadcasterId, CancellationToken ct = default)
    {
        IReadOnlyList<TtsRequestSource> dropped = ledger.TakeNotStarted(
            broadcasterId,
            clock.GetUtcNow()
        );
        int refunded = 0;
        foreach (TtsRequestSource source in dropped)
            if (
                await TtsRedemptionRefund.RefundAsync(
                    rewards,
                    logger,
                    broadcasterId,
                    source,
                    "overlay queue cleared",
                    ct
                )
            )
                refunded++;

        return refunded;
    }
}
