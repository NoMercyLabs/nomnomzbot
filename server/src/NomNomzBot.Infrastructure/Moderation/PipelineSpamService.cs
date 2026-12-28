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
using NomNomzBot.Domain.Moderation.Entities;
using NomNomzBot.Domain.Moderation.SpamDefense;

namespace NomNomzBot.Infrastructure.Moderation;

/// <inheritdoc cref="IPipelineSpamService"/>
public sealed class PipelineSpamService(
    IApplicationDbContext db,
    ISpamDefenseService spamDefense,
    IActingModeratorResolverService actingModerator
) : IPipelineSpamService
{
    public async Task<Result<PipelinePerson>> UndoCatchAsync(
        Guid broadcasterId,
        PipelinePerson? viewer,
        CancellationToken ct = default
    )
    {
        Result<Guid> signer = await SignerAsync(broadcasterId, ct);
        if (signer.IsFailure)
            return signer.WithValue<PipelinePerson>(default!);

        IQueryable<SpamDetection> standing = db
            .SpamDetections.IgnoreQueryFilters()
            .AsNoTracking()
            .Where(caught =>
                caught.BroadcasterId == broadcasterId
                && caught.DeletedAt == null
                && caught.OverturnedAt == null
                && caught.WouldHaveBeen != SpamOutcome.None
            );
        if (viewer is not null)
            standing = standing.Where(caught =>
                caught.Provider == viewer.Provider && caught.SubjectPlatformUserId == viewer.UserId
            );

        SpamDetection? newest = await standing
            .OrderByDescending(caught => caught.DetectedAt)
            .ThenByDescending(caught => caught.Id)
            .FirstOrDefaultAsync(ct);
        if (newest is null)
            return Result.Failure<PipelinePerson>(
                $"{viewer?.DisplayName ?? "This channel"} has no spam catch to undo",
                "NOT_FOUND"
            );

        Result undone = await spamDefense.OverturnDetectionAsync(
            broadcasterId,
            newest.Id,
            signer.Value,
            ct
        );
        if (undone.IsFailure)
            return undone.WithValue<PipelinePerson>(default!);

        return Result.Success(
            new PipelinePerson(
                newest.SubjectPlatformUserId,
                newest.SubjectDisplayName,
                newest.Provider
            )
        );
    }

    public async Task<Result<FollowBotRestoreDto>> RestoreLastFollowBotsAsync(
        Guid broadcasterId,
        CancellationToken ct = default
    )
    {
        Result<Guid> signer = await SignerAsync(broadcasterId, ct);
        if (signer.IsFailure)
            return signer.WithValue<FollowBotRestoreDto>(default!);

        Guid? newest = await db
            .FollowBotBlocks.IgnoreQueryFilters()
            .Where(block =>
                block.BroadcasterId == broadcasterId
                && block.DeletedAt == null
                && block.RestoredAt == null
            )
            .OrderByDescending(block => block.BlockedAt)
            .Select(block => (Guid?)block.BatchId)
            .FirstOrDefaultAsync(ct);
        if (newest is not { } batch)
            return Result.Failure<FollowBotRestoreDto>(
                "there is no blocked group of follow bots to restore",
                "NOT_FOUND"
            );

        return await spamDefense.RestoreFollowBotBatchAsync(broadcasterId, batch, signer.Value, ct);
    }

    private async Task<Result<Guid>> SignerAsync(Guid broadcasterId, CancellationToken ct)
    {
        string provider = await PipelineChannelOwner.ProviderAsync(db, broadcasterId, ct);
        return await PipelineChannelOwner.SignerAsync(
            db,
            actingModerator,
            broadcasterId,
            provider,
            ct
        );
    }
}
