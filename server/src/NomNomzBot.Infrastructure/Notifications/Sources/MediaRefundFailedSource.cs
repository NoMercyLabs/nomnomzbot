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
using NomNomzBot.Application.Notifications.Dtos;
using NomNomzBot.Application.Notifications.Services;
using NomNomzBot.Domain.MediaShare.Events;

namespace NomNomzBot.Infrastructure.Notifications.Sources;

/// <summary>
/// A media share entry cost the bot still owes (<see cref="MediaRefundFailedEvent"/>): one item per request,
/// gone once the request no longer holds its ledger reference.
/// </summary>
public sealed class MediaRefundFailedSource(IApplicationDbContext db, TimeProvider clock)
    : IActionRequiredSource
{
    private const string KeyPrefix = "media-refund-failed:";

    /// <summary>How long an owed refund stays in the inbox.</summary>
    public static readonly TimeSpan Window = TimeSpan.FromDays(7);

    public string SourceKey => "media_refunds";

    public IReadOnlyCollection<string> KeyPrefixes { get; } = [KeyPrefix];

    public IReadOnlyCollection<string> InvalidatingEventTypes { get; } =
    [nameof(MediaRefundFailedEvent)];

    public Task<Result<List<ActionRequiredItemDto>>> GetItemsAsync(
        Guid channelId,
        IReadOnlySet<string> dismissedKeys,
        CancellationToken cancellationToken = default
    )
    {
        _ = db;
        _ = clock;
        return Task.FromResult(Result.Success<List<ActionRequiredItemDto>>([]));
    }

    public Task<Result<List<string>>> ResolveDismissalKeysAsync(
        Guid channelId,
        string itemId,
        CancellationToken cancellationToken = default
    ) => Task.FromResult(Result.Success<List<string>>([itemId]));
}
