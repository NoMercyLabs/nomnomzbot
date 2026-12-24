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

using NomNomzBot.Application.Commands.Builtin;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Domain.PlatformContent.Events;

namespace NomNomzBot.Infrastructure.Commands.EventHandlers;

/// <summary>A published or retired command version changes the default replies, so the cached ones go.</summary>
public sealed class PublishedReplyCacheHandler(IPlatformBuiltinReplyDefaults replies)
    : IEventHandler<PlatformContentChangedEvent>
{
    public Task HandleAsync(
        PlatformContentChangedEvent @event,
        CancellationToken cancellationToken = default
    ) => replies.InvalidateAsync(cancellationToken);
}
