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

namespace NomNomzBot.Application.Identity.Dtos;

/// <summary>The text a platform operator sends to the dashboard of one channel.</summary>
public sealed record SendOperatorNoticeRequest(string Text);

/// <summary>
/// One notice an operator sent. <c>SentBy</c> is empty when the operator is no longer known. <c>ReadAt</c> is
/// the moment somebody on the channel closed it, and null while nobody did.
/// </summary>
public sealed record OperatorNoticeDto(
    Guid Id,
    string Text,
    string SentBy,
    DateTime SentAt,
    DateTime? ReadAt
);
