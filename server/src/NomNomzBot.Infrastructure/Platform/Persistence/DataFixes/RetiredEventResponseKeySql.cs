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

namespace NomNomzBot.Infrastructure.Platform.Persistence.DataFixes;

/// <summary>
/// The first event-response defaults said {amount}; the gift events name it {count} and the cheer event {bits}.
/// The key means a different thing per event, so the rewrite is scoped by event type. The same statements run in
/// both migration sets.
/// </summary>
public static class RetiredEventResponseKeySql
{
    private static readonly (string[] EventTypes, string Key)[] AmountBecame =
    [
        (["channel.subscription.gift", "channel.subscription.gift.anonymous"], "count"),
        (["channel.cheer"], "bits"),
    ];

    public static IReadOnlyList<string> Statements() => [.. AmountBecame.Select(Statement)];

    private static string Statement((string[] EventTypes, string Key) rename)
    {
        string rewritten = RetiredTemplateKeySql.RewriteExpression(
            "\"Message\"",
            [new("amount", rename.Key)]
        );
        string types = string.Join(", ", rename.EventTypes.Select(type => $"'{type}'"));

        return $"UPDATE \"EventResponses\" SET \"Message\" = {rewritten} "
            + $"WHERE \"EventType\" IN ({types}) AND {rewritten} <> \"Message\";";
    }
}
