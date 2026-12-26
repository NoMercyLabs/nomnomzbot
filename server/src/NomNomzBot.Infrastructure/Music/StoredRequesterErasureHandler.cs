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

using NomNomzBot.Domain.Identity.Events;
using NomNomzBot.Domain.Platform.Interfaces;

namespace NomNomzBot.Infrastructure.Music;

/// <summary>
/// The now-playing read keeps the stored requester of a song it looked up. After an erasure it reads the
/// database again, where the name is gone.
/// </summary>
public sealed class StoredRequesterErasureHandler : IEventHandler<SubjectErasureCompletedEvent>
{
    public Task HandleAsync(
        SubjectErasureCompletedEvent @event,
        CancellationToken cancellationToken = default
    )
    {
        MusicService.ForgetStoredRequesters();

        return Task.CompletedTask;
    }
}
