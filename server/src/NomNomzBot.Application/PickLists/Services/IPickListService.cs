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

using NomNomzBot.Application.Common.Consequences;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.PickLists.Dtos;

namespace NomNomzBot.Application.PickLists.Services;

/// <summary>
/// Manages a channel's generic named pick-lists — the reusable primitive behind the <c>{list.pick.&lt;name&gt;}</c>
/// template variable. Every read/write is scoped to a broadcaster and cross-tenant-safe (the global tenant
/// filter never blinds an operator acting on a channel they moderate).
/// </summary>
public interface IPickListService
{
    /// <summary>Lists the channel's pick-lists (by name), optionally filtered by a free-text term, paginated.</summary>
    Task<Result<PagedList<PickListDto>>> ListAsync(
        Guid broadcasterId,
        PickListSearch search,
        PaginationParams pagination,
        CancellationToken ct = default
    );

    /// <summary>Gets a pick-list by its id. Fails <c>NOT_FOUND</c> when absent.</summary>
    Task<Result<PickListDto>> GetAsync(Guid broadcasterId, Guid id, CancellationToken ct = default);

    /// <summary>Gets a pick-list by its unique name. Fails <c>NOT_FOUND</c> when absent.</summary>
    Task<Result<PickListDto>> GetByNameAsync(
        Guid broadcasterId,
        string name,
        CancellationToken ct = default
    );

    /// <summary>
    /// Creates a pick-list. Fails <c>ALREADY_EXISTS</c> if a live list of that name exists; a soft-deleted
    /// namesake is revived in place. Publishes <c>ChannelConfigChangedEvent</c>.
    /// </summary>
    Task<Result<PickListDto>> CreateAsync(
        Guid broadcasterId,
        CreatePickListRequest request,
        CancellationToken ct = default
    );

    /// <summary>Updates a pick-list's name/description/items. A rename that collides fails <c>ALREADY_EXISTS</c>.</summary>
    Task<Result<PickListDto>> UpdateAsync(
        Guid broadcasterId,
        Guid id,
        UpdatePickListRequest request,
        CancellationToken ct = default
    );

    /// <summary>
    /// Adds one entry to a list, or takes it out, and keeps every other entry, also when two viewers change the
    /// list at once. Capital letters do not count. Adding an entry that is there already changes nothing.
    /// </summary>
    Task<Result<PickListDto>> ChangeEntryAsync(
        Guid broadcasterId,
        string name,
        string entry,
        bool add,
        CancellationToken ct = default
    );

    /// <summary>Soft-deletes a pick-list; the name is freed for reuse. Publishes <c>ChannelConfigChangedEvent</c>.</summary>
    Task<Result> DeleteAsync(Guid broadcasterId, Guid id, CancellationToken ct = default);

    /// <summary>
    /// Returns a uniformly random entry from the named list. Fails <c>NOT_FOUND</c> when the list is missing and
    /// <c>PICKLIST_EMPTY</c> when it has no entries. This is the read the <c>{list.pick.&lt;name&gt;}</c> template
    /// variable rides on.
    /// </summary>
    Task<Result<string>> PickRandomAsync(
        Guid broadcasterId,
        string name,
        CancellationToken ct = default
    );

    /// <summary>
    /// The real, counted blast radius of deleting this pick-list (S-CONSEQ). A pick-list has NO foreign key —
    /// the <c>pick_from_list</c> action names it by <c>list</c> inside <c>PipelineStep.ConfigJson</c>, and a
    /// reply holds it as <c>{list.pick.name}</c> in step text or command reply text — so the count comes from a
    /// scan of the tenant's stored config and replies, flagged as a MINIMUM when some references resolve only
    /// at run time. Returns a failure when the list does not exist in this tenant.
    /// </summary>
    Task<Result<BlastRadiusDto>> GetDeleteBlastRadiusAsync(
        Guid broadcasterId,
        Guid id,
        CancellationToken ct = default
    );

    /// <summary>
    /// The same read for a RENAME: only the uses that hold the list's NAME break, so a step that holds the
    /// id is left out. Returns a failure when the list does not exist in this tenant.
    /// </summary>
    Task<Result<BlastRadiusDto>> GetRenameBlastRadiusAsync(
        Guid broadcasterId,
        Guid id,
        CancellationToken ct = default
    );
}
