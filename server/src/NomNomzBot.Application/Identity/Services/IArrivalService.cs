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
using NomNomzBot.Application.Identity.Dtos;

namespace NomNomzBot.Application.Identity.Services;

/// <summary>Tells where a person who signed in belongs. It only reads roles; it never gives one.</summary>
public interface IArrivalService
{
    /// <summary>Fails with <c>NOT_FOUND</c> when the person does not exist.</summary>
    Task<Result<ArrivalDto>> GetAsync(Guid userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Stores what the person came to do and answers the new arrival. Fails with <c>VALIDATION_FAILED</c> for an
    /// unknown answer.
    /// </summary>
    Task<Result<ArrivalDto>> SetIntentAsync(
        Guid userId,
        string intent,
        CancellationToken cancellationToken = default
    );
}
