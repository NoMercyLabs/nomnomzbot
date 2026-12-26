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

/// <summary>
/// Plain text notices a platform operator sends to one channel. The channel sees them in its action-required
/// inbox until somebody there closes them; they never go to chat. Every send and take-back is audited.
/// </summary>
public interface IOperatorNoticeService
{
    Task<Result<OperatorNoticeDto>> SendAsync(
        Guid actingPrincipalId,
        Guid broadcasterId,
        string text,
        CancellationToken ct = default
    );

    /// <summary>The notices sent to the channel, newest first. A notice that was taken back is not listed.</summary>
    Task<Result<PagedList<OperatorNoticeDto>>> ListAsync(
        Guid actingPrincipalId,
        Guid broadcasterId,
        PaginationParams pagination,
        CancellationToken ct = default
    );

    /// <summary>Removes a notice nobody read yet. Fails <c>NOTICE_ALREADY_READ</c> when it was already read.</summary>
    Task<Result> TakeBackAsync(
        Guid actingPrincipalId,
        Guid broadcasterId,
        Guid noticeId,
        CancellationToken ct = default
    );
}
