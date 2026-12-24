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

namespace NomNomzBot.Domain.Commands.ValueObjects;

/// <summary>What one song request did: the track it queued, or the music service's refusal code.</summary>
/// <param name="Queued">True when the track went into the queue.</param>
/// <param name="RefusalCode">The music service's error code (QUEUE_FULL, NOT_FOUND, ...); null when queued.</param>
/// <param name="Title">The track title; null when the request was refused before a track was found.</param>
/// <param name="Artist">The track artist, as the provider names it.</param>
/// <param name="Provider">The music provider that resolved the track (spotify | youtube).</param>
/// <param name="Position">The one-based place in the queue; null when the queue does not show the request.</param>
/// <param name="Url">The track's web page at the provider; null when no track was found, or stored before this was kept.</param>
/// <param name="ImageUrl">The track's cover picture; null when the provider gave none.</param>
public sealed record SongRequestOutcome(
    bool Queued,
    string? RefusalCode,
    string? Title,
    string? Artist,
    string? Provider,
    int? Position,
    string? Url,
    string? ImageUrl
);
