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

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Abstractions.Transport;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Domain.Identity.Enums;

namespace NomNomzBot.Infrastructure.Moderation;

/// <summary>
/// Deletes a chat message AS THE LOGGED-IN OPERATOR (chat-client.md §3.5). It resolves the tenant's Twitch channel id
/// (Guid → Twitch string id via the canonical <see cref="ITwitchIdentityResolver"/>, keeping the invariant that
/// Twitch never receives a Guid) and hands the raw Twitch id to
/// <see cref="ITwitchModerationApi.DeleteChatMessageAsOperatorAsync"/>, which rides the operator's OWN token
/// (<see cref="TwitchHelixAuth.Operator"/>) and sets <c>moderator_id</c> to the operator's Twitch id — so the removal
/// is attributed to the moderator, not the broadcaster. The bot's <see cref="Domain.Chat.Interfaces.IChatProvider"/>
/// stays the automation path (pipeline / AutoMod), which deletes under the tenant token.
/// </summary>
public sealed class OperatorMessageDeleter : IOperatorMessageDeleter
{
    private readonly ITwitchModerationApi _moderation;
    private readonly ITwitchIdentityResolver _identity;
    private readonly IApplicationDbContext _db;
    private readonly ILogger<OperatorMessageDeleter> _logger;
    private readonly IChannelPlatformModerator _platformModerator;

    private readonly IModerationProjectionService _history;
    private readonly TimeProvider _clock;

    public OperatorMessageDeleter(
        ITwitchModerationApi moderation,
        ITwitchIdentityResolver identity,
        IApplicationDbContext db,
        ILogger<OperatorMessageDeleter> logger,
        IChannelPlatformModerator platformModerator,
        IModerationProjectionService history,
        TimeProvider clock
    )
    {
        _history = history;
        _clock = clock;
        _moderation = moderation;
        _identity = identity;
        _db = db;
        _logger = logger;
        _platformModerator = platformModerator;
    }

    public async Task<Result> DeleteAsUserAsync(
        Guid operatorUserId,
        Guid broadcasterId,
        string messageId,
        CancellationToken ct = default
    )
    {
        // A YouTube or Kick channel deletes through its own chat platform; only Twitch has a per-operator token.
        string? provider = await _db
            .Channels.Where(c => c.Id == broadcasterId)
            .Select(c => c.Provider)
            .FirstOrDefaultAsync(ct);
        if (!string.IsNullOrEmpty(provider) && provider != AuthEnums.Platform.Twitch)
            return await DeleteOnPlatformAsync(
                operatorUserId,
                broadcasterId,
                provider,
                messageId,
                ct
            );

        string? targetChannelId = await _identity.GetTwitchChannelIdAsync(broadcasterId, ct);
        if (targetChannelId is null)
        {
            _logger.LogWarning(
                "OperatorMessageDeleter: no Twitch channel id for tenant {BroadcasterId}, skipping",
                broadcasterId
            );
            return Result.Failure("Channel is not known locally.", TwitchErrorCodes.NotFound);
        }

        // The operator's own Twitch id (moderator_id) and token are resolved inside the sub-client from operatorUserId;
        // a missing linked identity comes back as no_token, which the caller uses to fall back rather than mis-attribute.
        Result result = await _moderation.DeleteChatMessageAsOperatorAsync(
            operatorUserId,
            targetChannelId,
            messageId,
            ct
        );
        if (result.IsFailure)
        {
            _logger.LogWarning(
                "OperatorMessageDeleter: delete of {MessageId} in {BroadcasterId} by {OperatorUserId} failed: {Error}",
                messageId,
                broadcasterId,
                operatorUserId,
                result.ErrorMessage
            );
            return result;
        }

        // Record the deletion to the channel's audit trail only once Twitch actually deleted it — the same
        // enforce-then-record discipline ModerationService's ban/timeout/warn follow, so a rejected delete never
        // shows up as if it had happened.
        await RecordDeletionAsync(operatorUserId, broadcasterId, messageId, ct);
        return result;
    }

    private async Task<Result> DeleteOnPlatformAsync(
        Guid operatorUserId,
        Guid broadcasterId,
        string provider,
        string messageId,
        CancellationToken ct
    )
    {
        Result result = await _platformModerator.DeleteMessageAsync(
            broadcasterId,
            provider,
            messageId,
            ct
        );
        if (result.IsFailure)
        {
            _logger.LogWarning(
                "OperatorMessageDeleter: {Provider} delete of {MessageId} in {BroadcasterId} failed: {Error}",
                provider,
                messageId,
                broadcasterId,
                result.ErrorMessage
            );
            return result;
        }

        await RecordDeletionAsync(operatorUserId, broadcasterId, messageId, ct);
        return result;
    }

    private async Task RecordDeletionAsync(
        Guid operatorUserId,
        Guid broadcasterId,
        string messageId,
        CancellationToken ct
    )
    {
        _db.Records.Add(
            new()
            {
                BroadcasterId = broadcasterId,
                // Not a moderation_action row: that shape assumes a targeted viewer.
                RecordType = ChatAuditActionData.RecordType,
                Data = ChatAuditActionData.Deletion(messageId),
                UserId = operatorUserId.ToString(),
            }
        );
        await _db.SaveChangesAsync(ct);
        await RecordHistoryAsync(operatorUserId, broadcasterId, messageId, ct);
    }

    public async Task RecordHistoryAsync(
        Guid operatorUserId,
        Guid broadcasterId,
        string messageId,
        CancellationToken ct = default
    )
    {
        ModeratorActor actor = await ModeratorActor.ReadAsync(_db, operatorUserId, ct);
        await _history.ApplyDeletionAsync(
            broadcasterId,
            messageId,
            _clock.GetUtcNow().UtcDateTime,
            actor.TwitchUserId,
            actor.DisplayName,
            ct
        );
    }
}
