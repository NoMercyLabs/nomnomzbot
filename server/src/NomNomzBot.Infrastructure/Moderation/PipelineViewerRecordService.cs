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
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Moderation.Dtos;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Infrastructure.Community;
using NomNomzBot.Infrastructure.Identity;

namespace NomNomzBot.Infrastructure.Moderation;

/// <inheritdoc cref="IPipelineViewerRecordService"/>
public sealed class PipelineViewerRecordService(
    IApplicationDbContext db,
    IModerationService moderation,
    IModerationEscalationService escalation,
    ITwitchModeratorsApi moderators,
    IActingModeratorResolverService actingModerator
) : IPipelineViewerRecordService
{
    private const string SuspiciousFeature = "Marking a viewer as suspicious";

    public async Task<Result> AddNoteAsync(
        Guid broadcasterId,
        PipelinePerson person,
        CreateUserNoteRequest note,
        CancellationToken ct = default
    )
    {
        Result<Guid> signer = await MayChangeAsync(broadcasterId, person, "given a note", ct);
        if (signer.IsFailure)
            return signer;

        return await moderation.AddUserNoteAsync(
            broadcasterId.ToString(),
            person.UserId,
            note,
            signer.Value.ToString(),
            person.Provider,
            ct
        );
    }

    public async Task<Result> SetStandingAsync(
        Guid broadcasterId,
        PipelinePerson person,
        string standing,
        string? reason,
        CancellationToken ct = default
    )
    {
        Result<Guid> signer = await MayRestrictAsync(broadcasterId, person, ct);
        if (signer.IsFailure)
            return signer;

        return await moderation.SetModerationStandingAsync(
            broadcasterId.ToString(),
            signer.Value,
            person.UserId,
            person.Provider,
            standing,
            reason,
            ct
        );
    }

    public async Task<Result> ClearStandingAsync(
        Guid broadcasterId,
        PipelinePerson person,
        CancellationToken ct = default
    )
    {
        Result<Guid> signer = await SignerAsync(broadcasterId, person, ct);
        if (signer.IsFailure)
            return signer;

        return await moderation.ClearModerationStandingAsync(
            broadcasterId.ToString(),
            signer.Value,
            person.UserId,
            person.Provider,
            ct
        );
    }

    public async Task<Result> SetTrustAsync(
        Guid broadcasterId,
        PipelinePerson person,
        string level,
        CancellationToken ct = default
    )
    {
        Result<Guid> signer = await MayChangeAsync(
            broadcasterId,
            person,
            "given a trust level",
            ct
        );
        if (signer.IsFailure)
            return signer;

        bool isKnown = await db.UsersOnPlatform(person.Provider, person.UserId).AnyAsync(ct);
        if (!isKnown)
            return Result.Failure(
                $"the bot has not seen {person.DisplayName} yet. Try again after they chat",
                "NOT_FOUND"
            );

        await db.SetTrustLevelAsync(broadcasterId, person.Provider, person.UserId, level, ct);
        return Result.Success();
    }

    public async Task<Result> SetSuspiciousAsync(
        Guid broadcasterId,
        PipelinePerson person,
        string status,
        CancellationToken ct = default
    )
    {
        Result<Guid> signer = await SuspiciousSignerAsync(broadcasterId, ct);
        if (signer.IsFailure)
            return signer;

        Result<Guid> allowed = await MayRestrictAsync(broadcasterId, person, ct);
        if (allowed.IsFailure)
            return allowed;

        return await moderation.SetSuspiciousStatusAsync(
            broadcasterId.ToString(),
            signer.Value,
            person.UserId,
            status,
            ct
        );
    }

    public async Task<Result> ClearSuspiciousAsync(
        Guid broadcasterId,
        PipelinePerson person,
        CancellationToken ct = default
    )
    {
        Result<Guid> signer = await SuspiciousSignerAsync(broadcasterId, ct);
        if (signer.IsFailure)
            return signer;

        return await moderation.ClearSuspiciousStatusAsync(
            broadcasterId.ToString(),
            signer.Value,
            person.UserId,
            ct
        );
    }

    public async Task<Result> ResetEscalationAsync(
        Guid broadcasterId,
        PipelinePerson person,
        CancellationToken ct = default
    )
    {
        Guid? subject = await db.UsersOnPlatform(person.Provider, person.UserId)
            .Select(user => (Guid?)user.Id)
            .FirstOrDefaultAsync(ct);
        // Somebody the bot never saw has no offenses to forget.
        return subject switch
        {
            { } userId => await escalation.ResetUserAsync(broadcasterId, userId, ct),
            null => Result.Success(),
        };
    }

    private Task<Result<Guid>> SignerAsync(
        Guid broadcasterId,
        PipelinePerson person,
        CancellationToken ct
    ) => PipelineChannelOwner.SignerAsync(db, actingModerator, broadcasterId, person.Provider, ct);

    private Task<Result<Guid>> SuspiciousSignerAsync(Guid broadcasterId, CancellationToken ct) =>
        PipelineChannelOwner.TwitchOnlyAsync(
            db,
            actingModerator,
            broadcasterId,
            SuspiciousFeature,
            ct
        );

    // The streamer and the bot are never touched.
    private async Task<Result<Guid>> MayChangeAsync(
        Guid broadcasterId,
        PipelinePerson person,
        string done,
        CancellationToken ct
    )
    {
        Result unprotected = await ProtectedAccounts.EnsureNotProtectedAsync(
            db,
            broadcasterId,
            person.Provider,
            person.UserId,
            done,
            ct
        );
        return unprotected.IsFailure switch
        {
            true => unprotected.WithValue<Guid>(default),
            false => await SignerAsync(broadcasterId, person, ct),
        };
    }

    // A restriction also never hits a moderator.
    private async Task<Result<Guid>> MayRestrictAsync(
        Guid broadcasterId,
        PipelinePerson person,
        CancellationToken ct
    )
    {
        Result<Guid> signer = await MayChangeAsync(broadcasterId, person, "restricted", ct);
        if (signer.IsFailure)
            return signer;

        Result<bool> isModerator = await IsModeratorAsync(broadcasterId, person, ct);
        if (isModerator.IsFailure)
            return isModerator.WithValue<Guid>(default);

        return isModerator.Value switch
        {
            true => Result.Failure<Guid>(
                $"{person.DisplayName} is a moderator, and a step never restricts a moderator",
                ChannelModeratorQueries.RefusalCode
            ),
            false => signer,
        };
    }

    // The bot's own list can miss a new moderator, so Twitch is asked too. No answer means no restriction.
    private async Task<Result<bool>> IsModeratorAsync(
        Guid broadcasterId,
        PipelinePerson person,
        CancellationToken ct
    )
    {
        bool isListed = await db.IsChannelModeratorAsync(
            broadcasterId,
            person.Provider,
            person.UserId,
            ct
        );
        if (isListed || person.Provider != AuthEnums.Platform.Twitch)
            return Result.Success(isListed);

        Result<TwitchPage<TwitchModerator>> asked = await moderators.GetModeratorsByUserIdAsync(
            broadcasterId,
            [person.UserId],
            ct
        );
        return asked.IsSuccess switch
        {
            true => Result.Success(
                asked.Value.Items.Any(moderator => moderator.UserId == person.UserId)
            ),
            false => asked.WithValue(false),
        };
    }
}
