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

namespace NomNomzBot.Infrastructure.MediaPop;

/// <summary>The file a pop shows: the link the browser source loads, and whether it is an <c>image</c> or a <c>video</c>.</summary>
public sealed record MediaPopSource(string Url, string Kind);

/// <summary>
/// Turns what a pipeline step names into the one file a pop shows. A reference is the id of one of the channel's
/// uploaded assets, a link to a picture or clip file on a trusted GIF host, or the link of a Klipy page (its file is
/// read from the page).
/// </summary>
public interface IMediaPopSourceService
{
    Task<Result<MediaPopSource>> ResolveAsync(
        Guid broadcasterId,
        string reference,
        CancellationToken ct = default
    );
}
