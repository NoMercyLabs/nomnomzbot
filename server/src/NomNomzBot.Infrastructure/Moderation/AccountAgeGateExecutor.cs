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
using NomNomzBot.Application.Chat.Services;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Moderation.Enums;
using NomNomzBot.Domain.Moderation.SpamDefense;

namespace NomNomzBot.Infrastructure.Moderation;

/// <summary>
/// Carries out a newcomer-gate verdict (<see cref="AccountAgeGate"/>): the message is removed, and when
/// the channel chose to hold rather than remove, it also lands in the moderation queue where a moderator
/// reads it and decides.
///
/// <para>Never touches the account. The gate measures how new a viewer is, not what they did, so it has
/// no business timing anyone out — and it stays out of the escalation heat for the same reason.</para>
/// </summary>
public sealed class AccountAgeGateExecutor
{
    private readonly ITwitchModerationApi _twitch;
    private readonly IActingModeratorResolverService _actingModerator;
    private readonly IModerationQueueService _queue;
    private readonly IInboundOriginModerator _origin;
    private readonly ILogger<AccountAgeGateExecutor> _logger;

    public AccountAgeGateExecutor(
        ITwitchModerationApi twitch,
        IActingModeratorResolverService actingModerator,
        IModerationQueueService queue,
        IInboundOriginModerator origin,
        ILogger<AccountAgeGateExecutor> logger
    )
    {
        _twitch = twitch;
        _actingModerator = actingModerator;
        _queue = queue;
        _origin = origin;
        _logger = logger;
    }

    public async Task<SpamEnforcementOutcome> ExecuteAsync(
        Guid broadcasterId,
        string provider,
        string messageId,
        string userId,
        string login,
        string message,
        SpamDecision decision,
        AccountAgeGateVerdict verdict,
        CancellationToken ct = default
    )
    {
        // The second lock on the door, as in SpamEnforcementExecutor: a decision that disagrees with
        // dry run must not act.
        if (decision.IsDryRun)
            return new SpamEnforcementOutcome(false, false, "dry run");

        // A message acts on the platform it came from. Twitch rides Helix; any other platform goes through
        // the inbound-origin seam, which answers honestly when it cannot act.
        bool isTwitch = string.Equals(
            provider,
            AuthEnums.Platform.Twitch,
            StringComparison.OrdinalIgnoreCase
        );
        bool deleted;
        string? skipped = null;
        if (isTwitch)
            deleted = await DeleteMessageAsync(broadcasterId, messageId, ct);
        else
            (deleted, skipped) = await DeleteViaOriginAsync(broadcasterId, provider, messageId, ct);

        // Queue only what was really removed: a held row for a message still on screen would offer the
        // moderator an approval that changes nothing.
        if (deleted && verdict.HoldsForReview)
            await QueueForReviewAsync(
                broadcasterId,
                provider,
                messageId,
                userId,
                login,
                message,
                verdict,
                ct
            );

        return new SpamEnforcementOutcome(deleted, false, skipped);
    }

    private async Task<(bool Deleted, string? Reason)> DeleteViaOriginAsync(
        Guid broadcasterId,
        string provider,
        string messageId,
        CancellationToken ct
    )
    {
        if (string.IsNullOrWhiteSpace(messageId))
            return (false, "no message id to delete");

        InboundModerationOutcome outcome = await _origin.DeleteMessageAsync(
            broadcasterId,
            provider,
            messageId,
            ct
        );
        if (outcome.Status == InboundModerationStatus.Done)
            return (true, null);

        _logger.LogWarning(
            "Newcomer gate could not delete message {MessageId} on {Provider} in {BroadcasterId}: {Status} {Reason}",
            messageId,
            provider,
            broadcasterId,
            outcome.Status,
            outcome.Reason
        );
        return (false, outcome.Reason ?? $"{provider} did not delete the message");
    }

    private async Task<bool> DeleteMessageAsync(
        Guid broadcasterId,
        string messageId,
        CancellationToken ct
    )
    {
        if (string.IsNullOrWhiteSpace(messageId))
            return false;

        // Signed as the channel owner when the channel is onboarded, otherwise as whichever signed-in
        // moderator is live on the channel right now (Stoney 2026-11-05: a non-onboarded channel's
        // automated actions act in the present moderator's own name, never silently nothing).
        Result<ActingModerator> actor = await _actingModerator.ResolveAsync(broadcasterId, ct);
        if (actor.IsFailure)
        {
            _logger.LogWarning(
                "Newcomer gate could not delete message {MessageId} in {BroadcasterId}: {Error}",
                messageId,
                broadcasterId,
                actor.ErrorMessage
            );
            return false;
        }

        Result result = await _twitch.DeleteChatMessageAsOperatorAsync(
            actor.Value.OperatorUserId,
            actor.Value.BroadcasterTwitchId,
            messageId,
            ct
        );
        if (result.IsFailure)
            _logger.LogWarning(
                "Newcomer gate could not delete message {MessageId} in {BroadcasterId}: {Error}",
                messageId,
                broadcasterId,
                result.ErrorMessage
            );

        return result.IsSuccess;
    }

    private async Task QueueForReviewAsync(
        Guid broadcasterId,
        string provider,
        string messageId,
        string userId,
        string login,
        string message,
        AccountAgeGateVerdict verdict,
        CancellationToken ct
    )
    {
        Result<Guid> queued = await _queue.EnqueueHeldMessageAsync(
            broadcasterId,
            messageId,
            userId,
            login,
            message,
            verdict.Kind.ToString(),
            ct,
            ModerationQueueSource.AccountAgeGate,
            provider
        );

        if (queued.IsFailure)
            _logger.LogWarning(
                "Newcomer gate could not queue message {MessageId} in {BroadcasterId} for review: {Error}",
                messageId,
                broadcasterId,
                queued.ErrorMessage
            );
    }
}
