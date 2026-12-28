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

using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Moderation.Dtos;
using NomNomzBot.Application.Moderation.Services;

namespace NomNomzBot.Infrastructure.Moderation;

/// <inheritdoc cref="IPipelineHeldAnswerService"/>
public sealed class PipelineHeldAnswerService(
    IApplicationDbContext db,
    IModerationService moderation,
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
}
