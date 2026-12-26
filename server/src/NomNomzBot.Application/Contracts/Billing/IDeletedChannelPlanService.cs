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

using NomNomzBot.Application.DTOs.Billing;

namespace NomNomzBot.Application.Contracts.Billing;

/// <summary>
/// Stops the paid plan of a deleted channel at Stripe. A plan without a Stripe subscription (a gift, an invite,
/// self-host) charges nobody, so it is left alone and never named.
/// </summary>
public interface IDeletedChannelPlanService
{
    /// <summary>
    /// The paid plan of each channel that has one, by channel id: a plan that is not over yet, or one that ended
    /// while the channel was deleted. Reads only our own rows.
    /// </summary>
    Task<IReadOnlyDictionary<Guid, PaidPlanEndDto>> ReadAsync(
        IReadOnlyCollection<Guid> channelIds,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// Ends the plan of this deleted channel after the paid period. When Stripe does not confirm it, the plan
    /// stays as it is, the operator gets a notice, and <see cref="StopAllAsync"/> tries again.
    /// </summary>
    Task StopAsync(Guid channelId, CancellationToken cancellationToken = default);

    /// <summary>The same for every deleted channel; the daily channel cleanup runs it.</summary>
    Task StopAllAsync(CancellationToken cancellationToken = default);
}
