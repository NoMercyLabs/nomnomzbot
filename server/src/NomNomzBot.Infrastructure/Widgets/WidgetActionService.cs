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
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Common.Interfaces;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Widgets.Dtos;
using NomNomzBot.Application.Widgets.Services;
using NomNomzBot.Infrastructure.Commands;

namespace NomNomzBot.Infrastructure.Widgets;

/// <inheritdoc cref="IWidgetActionService"/>
public sealed class WidgetActionService(
    IApplicationDbContext db,
    IOwnerActionService ownerActions,
    IRateLimiterPartitionStore rateLimiter
) : IWidgetActionService
{
    internal const int MaxClaimKeyLength = 200;

    // Every copy of an overlay receives an event within moments of the others; ten minutes outlasts any retry.
    private static readonly TimeSpan ClaimWindow = TimeSpan.FromMinutes(10);

    public async Task<Result<WidgetActionOutcome>> InvokeAsync(
        WidgetActionRequest request,
        CancellationToken cancellationToken = default
    )
    {
        var widget = await db
            .Widgets.AsNoTracking()
            .Where(w => w.Id == request.WidgetId && w.BroadcasterId == request.BroadcasterId)
            .Select(w => new
            {
                w.Name,
                w.IsEnabled,
                // The author of the code that is live now: a rollback brings its own author back with it.
                AuthorUserId = db
                    .WidgetVersions.Where(v => v.Id == w.ActiveVersionId)
                    .Select(v => v.AuthorUserId)
                    .FirstOrDefault(),
            })
            .FirstOrDefaultAsync(cancellationToken);
        if (widget is null)
            return Errors.NotFound<WidgetActionOutcome>("Widget", request.WidgetId.ToString());
        if (!widget.IsEnabled)
            return Result.Failure<WidgetActionOutcome>("This widget is turned off.", "FORBIDDEN");

        return await ownerActions.RunAsync(
            new(
                request.BroadcasterId,
                request.ActionType,
                request.Parameters,
                request.Variables is null ? null : ViewerStandingClaims.Without(request.Variables),
                widget.Name,
                $"widget-action:{request.WidgetId}",
                AuthorUserId: widget.AuthorUserId
            ),
            cancellationToken
        );
    }

    public async Task<Result<bool>> ClaimAsync(
        Guid broadcasterId,
        Guid widgetId,
        string key,
        CancellationToken cancellationToken = default
    )
    {
        if (string.IsNullOrWhiteSpace(key) || key.Length > MaxClaimKeyLength)
            return Result.Failure<bool>(
                $"A claim key is 1 to {MaxClaimKeyLength} characters.",
                "VALIDATION_FAILED"
            );

        bool inChannel = await db
            .Widgets.AsNoTracking()
            .AnyAsync(w => w.Id == widgetId && w.BroadcasterId == broadcasterId, cancellationToken);
        if (!inChannel)
            return Errors.NotFound<bool>("Widget", widgetId.ToString());

        // A one-permit window: the first copy takes the only permit, every later copy is refused it.
        RateLimitLease lease = await rateLimiter.AcquireAsync(
            $"widget-claim:{widgetId}:{key}",
            1,
            ClaimWindow,
            cancellationToken
        );
        return Result.Success(lease.IsAcquired);
    }
}
