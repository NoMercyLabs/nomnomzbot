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

namespace NomNomzBot.Infrastructure.Commands;

/// <summary>
/// Which trigger answers when a line matches more than one, for typed and for spoken lines: the longest phrase
/// first, then the oldest, then the id; the first one in that order that is not waiting fires.
/// </summary>
internal static class TriggerOrder
{
    public static IReadOnlyList<TTrigger> Sort<TTrigger>(
        IEnumerable<TTrigger> matches,
        Func<TTrigger, string> phrase,
        Func<TTrigger, DateTime> createdAt,
        Func<TTrigger, Guid> id
    ) =>
        [
            .. matches
                .OrderByDescending(trigger => phrase(trigger).Length)
                .ThenBy(createdAt)
                .ThenBy(id),
        ];

    public static TTrigger? FirstReady<TTrigger>(
        IReadOnlyList<TTrigger> sorted,
        Func<TTrigger, bool> isWaiting
    )
        where TTrigger : class => sorted.FirstOrDefault(trigger => !isWaiting(trigger));
}
