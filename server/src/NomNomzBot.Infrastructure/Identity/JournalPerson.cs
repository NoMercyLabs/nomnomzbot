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

namespace NomNomzBot.Infrastructure.Identity;

/// <summary>Where and when a journal entry was written, to know whose platform id a value is.</summary>
internal sealed record JournalMoment(Guid? ChannelId, string ChannelProvider, DateTime OccurredAt);

/// <summary>What the journal can know a person by. Their old names and their words are learned from it.</summary>
internal sealed class JournalPerson(
    Guid userId,
    IReadOnlyList<PersonAccount> accounts,
    IEnumerable<string?> names
)
{
    // A user made from an id alone has that id as a name; as a name it would match on every platform.
    private readonly HashSet<string> _names = new(
        names.OfType<string>().Where(name => IsUsable(name) && !IsIdOf(accounts, name)),
        StringComparer.OrdinalIgnoreCase
    );
    private readonly HashSet<string> _messageIds = new(StringComparer.Ordinal);
    private readonly HashSet<(Guid? Channel, string Text)> _texts = [];

    public Guid UserId => userId;

    public IReadOnlyCollection<string> Names => _names;

    public IReadOnlyList<string> AllIds { get; } =
    [.. accounts.Select(account => account.Id).Append(userId.ToString()).Distinct()];

    /// <summary>
    /// The ids that mean this person here. Without a named platform the channel's own counts; an id that is not
    /// a number cannot be mistaken for one of another platform.
    /// </summary>
    public HashSet<string> IdsAt(JournalMoment moment, string? namedProvider) =>
        new(
            accounts
                .Where(account =>
                    account.HeldAt(moment.OccurredAt)
                    && (
                        account.Provider.Equals(
                            namedProvider ?? moment.ChannelProvider,
                            StringComparison.OrdinalIgnoreCase
                        ) || (namedProvider is null && !IsNumber(account.Id))
                    )
                )
                .Select(account => account.Id)
                .Append(userId.ToString()),
            StringComparer.OrdinalIgnoreCase
        );

    public bool IsName(string text) => _names.Contains(text.Trim().TrimStart('@'));

    public bool Sent(string messageId) => _messageIds.Contains(messageId);

    public bool Said(Guid? channelId, string text) => _texts.Contains((channelId, text));

    public void LearnName(string name)
    {
        if (IsUsable(name) && !IsIdOf(accounts, name))
            _names.Add(name.Trim());
    }

    public void LearnMessage(string messageId) => _messageIds.Add(messageId);

    public void LearnText(Guid? channelId, string text) => _texts.Add((channelId, text));

    public static bool IsNumber(string text) => text.Length > 0 && text.All(char.IsAsciiDigit);

    // The name that an earlier erasure wrote is the name of every erased person.
    private static bool IsUsable(string name) =>
        !string.IsNullOrWhiteSpace(name)
        && name.Trim() is not (PersonTableEraser.ErasedId or PersonTableEraser.ErasedDisplayName);

    private static bool IsIdOf(IReadOnlyList<PersonAccount> accounts, string name) =>
        accounts.Any(account => account.Id == name.Trim());
}
