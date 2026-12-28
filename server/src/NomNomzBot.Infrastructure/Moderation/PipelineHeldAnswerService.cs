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
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Moderation.Dtos;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Domain.Moderation.Enums;

namespace NomNomzBot.Infrastructure.Moderation;

/// <inheritdoc cref="IPipelineHeldAnswerService"/>
public sealed class PipelineHeldAnswerService(
    IApplicationDbContext db,
    IModerationService moderation,
    IModerationQueueService queue,
    IActingModeratorResolverService actingModerator
) : IPipelineHeldAnswerService
{
    private const string UnbanRequestFeature = "Answering an unban request";
    private const string OpenRequests = "pending";

    public async Task<Result> AnswerUnbanRequestAsync(
        Guid broadcasterId,
        PipelinePerson person,
        bool approve,
        string? note,
        CancellationToken ct = default
    )
    {
        Result<Guid> signer = await PipelineChannelOwner.TwitchOnlyAsync(
            db,
            actingModerator,
            broadcasterId,
            UnbanRequestFeature,
            ct
        );
        if (signer.IsFailure)
            return signer;

        string channelId = broadcasterId.ToString();
        Result<List<UnbanRequestDto>> open = await moderation.GetUnbanRequestsAsync(
            channelId,
            signer.Value,
            OpenRequests,
            ct
        );
        if (open.IsFailure)
            return open;

        UnbanRequestDto? request = open.Value.Find(waiting => waiting.UserId == person.UserId);
        if (request is null)
            return Result.Failure($"{person.DisplayName} has no open unban request", "NOT_FOUND");

        // The streamer confirmed by choosing "approve" in the step.
        return await moderation.ResolveUnbanRequestAsync(
            channelId,
            signer.Value,
            request.Id,
            approve,
            confirm: true,
            note,
            ct
        );
    }

    public async Task<Result> AnswerHeldMessageAsync(
        Guid broadcasterId,
        PipelinePerson person,
        bool approve,
        CancellationToken ct = default
    )
    {
        Result<Guid> signer = await PipelineChannelOwner.SignerAsync(
            db,
            actingModerator,
            broadcasterId,
            person.Provider,
            ct
        );
        if (signer.IsFailure)
            return signer;

        List<Guid> held = await db
            .ModerationQueueItems.Where(item =>
                item.BroadcasterId == broadcasterId
                && item.Status == ModerationQueueStatus.Pending
                && item.Provider == person.Provider
                && item.TargetTwitchUserId == person.UserId
                && item.AutoModMessageId != null
            )
            .OrderBy(item => item.CreatedAt)
            .Select(item => item.Id)
            .Take(2)
            .ToListAsync(ct);
        if (held.Count == 0)
            return Result.Failure($"{person.DisplayName} has no held message", "NOT_FOUND");
        if (held.Count > 1)
            return Result.Failure(
                $"{person.DisplayName} has more than one held message. Answer them one by one in the dashboard",
                "VALIDATION_FAILED"
            );

        ResolveModerationQueueItemRequest answer = new() { Action = approve ? "approve" : "deny" };
        return await queue.ResolveAsync(
            broadcasterId.ToString(),
            held[0],
            answer,
            signer.Value.ToString(),
            ct
        );
    }
}
