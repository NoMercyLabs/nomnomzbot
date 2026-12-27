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

using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Kick;
using NomNomzBot.Application.Contracts.Platform;
using NomNomzBot.Domain.Identity.Enums;

namespace NomNomzBot.Infrastructure.Platform.ChannelOps;

/// <summary>
/// The Kick half of the channel-ops seam (S027): title/category writes ride the streamer's own vaulted
/// Kick token via <c>PATCH /public/v1/channels</c>. Kick changes a category by its id, so the name is looked
/// up first (<see cref="IKickApiClient.FindCategoryAsync"/>) and an unknown name is rejected.
/// A request carrying tags is rejected (<c>VALIDATION_FAILED</c>), mirroring how <see cref="YouTubePlatformApi"/> rejects fields its platform cannot represent.
/// </summary>
public sealed class KickPlatformApi : IPlatformApi
{
    private readonly IKickAccessTokenProvider _tokens;
    private readonly IKickApiClient _client;

    public KickPlatformApi(IKickAccessTokenProvider tokens, IKickApiClient client)
    {
        _tokens = tokens;
        _client = client;
    }

    public string Provider => AuthEnums.Platform.Kick;

    public async Task<Result<PlatformStreamInfoApplied>> UpdateStreamInfoAsync(
        Guid broadcasterId,
        PlatformStreamInfoUpdate update,
        CancellationToken cancellationToken = default
    )
    {
        if (update.Tags is { Count: > 0 })
            return Result.Failure<PlatformStreamInfoApplied>(
                "Kick channels have no stream tags to set.",
                "VALIDATION_FAILED"
            );
        if (update.Language is not null)
            return Result.Failure<PlatformStreamInfoApplied>(
                "Kick channels have no stream language to set here.",
                "VALIDATION_FAILED"
            );
        if (update.IsBrandedContent is not null)
            return Result.Failure<PlatformStreamInfoApplied>(
                "Kick channels have no branded content setting.",
                "VALIDATION_FAILED"
            );
        if (update.ContentLabels is not null || update.ContentLabelChanges is not null)
            return Result.Failure<PlatformStreamInfoApplied>(
                "Kick channels have no content labels to set.",
                "VALIDATION_FAILED"
            );
        if (update.Title is null && update.CategoryName is null)
            return Result.Failure<PlatformStreamInfoApplied>(
                "Nothing to update.",
                "VALIDATION_FAILED"
            );

        KickAccess? access = await _tokens.GetAsync(broadcasterId, cancellationToken);
        if (access is null)
            return Result.Failure<PlatformStreamInfoApplied>(
                "No usable Kick token for this channel.",
                "MISSING_SCOPE"
            );

        KickCategoryMatch? category = null;
        if (update.CategoryName is not null)
        {
            Result<KickCategoryMatch> found = await _client.FindCategoryAsync(
                access.AccessToken,
                update.CategoryName,
                cancellationToken
            );
            if (found.ErrorCode == "NOT_FOUND")
                return Result.Failure<PlatformStreamInfoApplied>(
                    $"Kick has no category named '{update.CategoryName}'. Use the exact name from Kick.",
                    "VALIDATION_FAILED"
                );
            if (found.IsFailure)
                return Result.Failure<PlatformStreamInfoApplied>(
                    found.ErrorMessage!,
                    found.ErrorCode,
                    found.ErrorDetail
                );
            category = found.Value;
        }

        Result applied = await _client.UpdateChannelAsync(
            access.AccessToken,
            update.Title,
            category?.Id,
            cancellationToken
        );
        if (applied.IsFailure)
            return Result.Failure<PlatformStreamInfoApplied>(
                applied.ErrorMessage!,
                applied.ErrorCode,
                applied.ErrorDetail
            );

        return Result.Success(
            new PlatformStreamInfoApplied(update.Title, category?.Name, Tags: null)
        );
    }
}
