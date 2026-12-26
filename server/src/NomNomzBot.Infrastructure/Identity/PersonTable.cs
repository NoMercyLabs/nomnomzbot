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

using NomNomzBot.Domain.Identity.Enums;

namespace NomNomzBot.Infrastructure.Identity;

/// <summary>One table that holds data of a person: how a row is matched to them, and what export and erasure do.</summary>
internal sealed record PersonTable(string Table, ErasureOutcome Outcome)
{
    /// <summary>
    /// The columns that say whose row it is: a Guid is the bot's own user, a string is the id on a platform. Empty
    /// when no rule can name the person, or when <see cref="Reader"/> finds the rows.
    /// </summary>
    public IReadOnlyList<string> Keys { get; init; } = [];

    /// <summary>The column with the platform of a string key; null when every row is on <see cref="OnlyPlatform"/>.</summary>
    public string? Platform { get; init; }

    /// <summary>The navigation to the parent row that holds <see cref="Platform"/>; null when it is on the row.</summary>
    public string? PlatformParent { get; init; }

    public string OnlyPlatform { get; init; } = AuthEnums.Platform.Twitch;

    /// <summary>
    /// When the row was written, or last written when a new value replaces the old one. It decides who held an
    /// account at that moment, so a table without it is never matched on an account that changed hands.
    /// </summary>
    public string? WrittenAt { get; init; } = "CreatedAt";

    /// <summary>The columns with an id, login, name or picture of the person, next to the keys.</summary>
    public IReadOnlyList<string> Names { get; init; } = [];

    /// <summary>The columns with words of the person, or words about them.</summary>
    public IReadOnlyList<string> Texts { get; init; } = [];

    /// <summary>The columns that can name someone else or show the channel's own set-up. Never exported.</summary>
    public IReadOnlyList<string> Withheld { get; init; } = [];

    /// <summary>The person's own platform id, exported although the export leaves out every other user id.</summary>
    public string? OwnId { get; init; }

    /// <summary>The column with the channel of the row; null when the table has none.</summary>
    public string? Channel { get; init; }

    /// <summary>The export section that <see cref="ErasureService"/> writes itself; null for a section with the table's name.</summary>
    public string? Section { get; init; }

    /// <summary>The type that finds the rows when the keys alone cannot.</summary>
    public string? Reader { get; init; }

    /// <summary>Why the export leaves the table out; null when it is exported.</summary>
    public string? NotExported { get; init; }

    /// <summary>Why the rows stay, for a table that keeps them.</summary>
    public string? KeptBecause { get; init; }

    /// <summary>The columns of <see cref="Names"/> and <see cref="Texts"/> that an erasure leaves filled.</summary>
    public IReadOnlyList<string> LeftByErasure { get; init; } = [];

    /// <summary>The columns that an erasure empties next to the names, the words and the platform ids.</summary>
    public IReadOnlyList<string> AlsoCleared { get; init; } = [];

    /// <summary>The type that erases the rows when <see cref="PersonTableEraser"/> alone does not cover them.</summary>
    public string? ErasedBy { get; init; }

    public bool IsExported => NotExported is null;

    /// <summary>The columns that an erasure empties in a row that stays.</summary>
    public IEnumerable<string> ClearedColumns =>
        Names.Concat(Texts).Concat(AlsoCleared).Except(LeftByErasure);

    /// <summary>
    /// A column stays out of the export when it names another person (an actor or moderator id; the person's own id
    /// is the document's owner) or holds a secret.
    /// </summary>
    public bool Exports(string column) =>
        column == OwnId
        || (
            !Withheld.Contains(column)
            && !column.EndsWith("UserId", StringComparison.Ordinal)
            && !column.EndsWith("PrincipalId", StringComparison.Ordinal)
            && !column.StartsWith("Moderator", StringComparison.Ordinal)
            && column != "DeletedBy"
            && !IsSecret(column)
        );

    public static bool IsSecret(string column) =>
        SecretMarks.Any(mark => column.Contains(mark, StringComparison.Ordinal));

    private static readonly string[] SecretMarks =
    [
        "Cipher",
        "Hash",
        "Secret",
        "Token",
        "Nonce",
        "Envelope",
    ];
}
