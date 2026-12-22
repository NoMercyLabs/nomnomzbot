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
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Tts;
using NomNomzBot.Application.Rewards.Services;
using NomNomzBot.Domain.Tts.Entities;

namespace NomNomzBot.Infrastructure.Tts;

/// <summary>
/// Cancels the Twitch redemption behind a paid TTS line so the viewer gets the points back. One place for every
/// path that drops a paid line: a refusal, a rejection, an expiry and a cleared overlay queue.
/// </summary>
internal static class TtsRedemptionRefund
{
    /// <summary>Refunds the paid line an approval row holds; a chat line (no redemption on the row) has nothing to refund.</summary>
    public static async Task RefundHeldLineAsync(
        IRewardService? rewards,
        ILogger logger,
        TtsApprovalQueueEntry entry,
        string reason,
        CancellationToken ct
    )
    {
        if (entry is { RewardId: not null, RedemptionId: not null })
            await RefundAsync(
                rewards,
                logger,
                entry.BroadcasterId,
                new TtsRequestSource(entry.RewardId, entry.RedemptionId),
                reason,
                ct
            );
    }

    /// <summary>A failed cancel is logged, never thrown: a refund problem must not break the caller's own work.</summary>
    public static async Task<bool> RefundAsync(
        IRewardService? rewards,
        ILogger logger,
        Guid broadcasterId,
        TtsRequestSource source,
        string? reason,
        CancellationToken ct
    )
    {
        if (rewards is null)
            return false;

        try
        {
            Result refunded = await rewards.SetRedemptionStatusAsync(
                broadcasterId.ToString(),
                source.RedemptionId,
                "CANCELED",
                source.RewardId,
                ct
            );
            if (refunded.IsSuccess)
                return true;

            logger.LogWarning(
                "Redemption {RedemptionId} in {Channel} was not refunded after its TTS line was dropped ({Reason}): {Error}",
                source.RedemptionId,
                broadcasterId,
                reason,
                refunded.ErrorMessage
            );
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            logger.LogError(
                ex,
                "Refund of redemption {RedemptionId} in {Channel} failed after its TTS line was dropped ({Reason})",
                source.RedemptionId,
                broadcasterId,
                reason
            );
        }

        return false;
    }
}
