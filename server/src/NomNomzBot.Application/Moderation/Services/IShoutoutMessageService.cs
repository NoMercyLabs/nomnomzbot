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
using NomNomzBot.Domain.Commands.ValueObjects;

namespace NomNomzBot.Application.Moderation.Services;

/// <summary>Saves what a shoutout does on a channel: the message it posts, or the target it runs instead.</summary>
public interface IShoutoutMessageService
{
    /// <summary>
    /// Saves the channel's own message; an empty one goes back to the default. A null target leaves the stored
    /// target as it is.
    /// </summary>
    Task<Result> SaveTemplateAsync(
        Guid broadcasterId,
        string? template,
        BindingTarget? target,
        CancellationToken ct = default
    );
}
