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

namespace NomNomzBot.Api.Hubs.Access;

/// <summary>
/// One stored row an access decision rests on, reduced to what can change the answer. A sweep compares these
/// and asks the real permission check only where they differ. An empty id means "for every channel or user".
/// </summary>
public sealed class AccessMark
{
    public int Source { get; init; }
    public Guid ChannelId { get; init; }
    public Guid UserId { get; init; }
    public Guid RowId { get; init; }
    public int Level { get; init; }

    public static string Fingerprint(IEnumerable<AccessMark> marks) =>
        string.Join(
            ';',
            marks
                .Select(mark => $"{mark.Source}:{mark.RowId}:{mark.UserId}:{mark.Level}")
                .Order(StringComparer.Ordinal)
        );
}
