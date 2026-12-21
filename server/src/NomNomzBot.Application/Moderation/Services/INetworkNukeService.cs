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
using NomNomzBot.Application.Moderation.Dtos;

namespace NomNomzBot.Application.Moderation.Services;

/// <summary>
/// The SuperMod PLATFORM nuke (moderation.md §3.4, J.2a) — a cross-channel mass ban over TENANT channels,
/// executed on each channel's own token regardless of the actor's per-channel Twitch mod status (distinct
/// from <see cref="IOperatorNetworkBanService"/>, which rides the operator's own Twitch moderator rights).
/// The channel set = every enabled, onboarded tenant channel where the ACTOR's resolved effective level is
/// SuperMod(20)+ — re-checked in-process per channel, never the HTTP gate alone. No mass-reporting.
/// </summary>
public interface INetworkNukeService
{
    /// <summary>
    /// Issues a short-lived, one-use confirmation for a nuke of this target from this origin channel by this
    /// actor (SuperMod+ there, <c>FORBIDDEN</c> otherwise). It states the channel count the nuke reaches.
    /// </summary>
    Task<Result<NetworkNukeConfirmationDto>> ConfirmAsync(
        Guid originBroadcasterId,
        Guid actorUserId,
        NetworkNukeConfirmationRequest request,
        CancellationToken ct = default
    );

    /// <summary>
    /// Bans the target in the origin channel only: one <c>NetworkNukeBatch</c>, one
    /// <c>moderation_action(nuke, origin=network_nuke, NetworkNukeBatchId)</c> record for the leg. A failed leg
    /// gives <c>Status=partial</c>. The request must carry an unspent confirmation from <see cref="ConfirmAsync"/>
    /// for the same actor, origin and target (<c>VALIDATION_FAILED</c> otherwise).
    /// </summary>
    Task<Result<NetworkNukeBatchDto>> NukeAsync(
        Guid originBroadcasterId,
        Guid actorUserId,
        NetworkNukeRequest request,
        CancellationToken ct = default
    );

    /// <summary>The one-shot reversal (un-nuke): lifts the ban on every recorded leg, marks the batch reverted.</summary>
    Task<Result<NetworkNukeBatchDto>> RevertAsync(
        Guid actorUserId,
        Guid batchId,
        CancellationToken ct = default
    );

    /// <summary>The origin channel's batch history, newest first.</summary>
    Task<Result<PagedList<NetworkNukeBatchDto>>> ListBatchesAsync(
        Guid originBroadcasterId,
        PaginationParams pagination,
        CancellationToken ct = default
    );
}
