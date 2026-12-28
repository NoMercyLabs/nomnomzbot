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

/// <summary>
/// Where and when a journal entry was written, to know whose platform id a value is. The numbers in a webhook of
/// another service are not platform ids.
/// </summary>
internal sealed record JournalMoment(
    string ChannelProvider,
    DateTime OccurredAt,
    bool HoldsPlatformIds
);

/// <summary>A name on one platform. The same name on another platform can be someone else.</summary>
internal sealed record PersonName(string Provider, string Text);

/// <summary>What the journal can know a person by. Their old names are learned from it.</summary>
internal sealed class JournalPerson
{
    private readonly IReadOnlyList<PersonAccount> _accounts;
    private readonly Dictionary<string, HashSet<string>> _names = new(
        StringComparer.OrdinalIgnoreCase
    );

    public JournalPerson(
        Guid userId,
        IReadOnlyList<PersonAccount> accounts,
        IEnumerable<PersonName> names
    )
    {
        UserId = userId;
        _accounts = accounts;
        AllIds = [.. accounts.Select(account => account.Id).Append(userId.ToString()).Distinct()];
        foreach (PersonName name in names)
            LearnName(name);
    }

    public Guid UserId { get; }

    public IReadOnlyList<string> AllIds { get; }

    public IReadOnlyList<string> Names =>
        [.. _names.Values.SelectMany(names => names).Distinct(StringComparer.Ordinal)];

    /// <summary>The ids that mean this person here.</summary>
    public HashSet<string> IdsAt(JournalMoment moment, string? namedProvider) =>
        new(
            _accounts
                .Where(account =>
                    account.HeldAt(moment.OccurredAt) && IsMeant(account, moment, namedProvider)
                )
                .Select(account => account.Id)
                .Append(UserId.ToString()),
            StringComparer.OrdinalIgnoreCase
        );

    public bool IsName(string provider, string text) =>
        _names.TryGetValue(provider, out HashSet<string>? names)
        && names.Contains(text.Trim().TrimStart('@'));

    public void LearnName(PersonName name)
    {
        // A user made from an id alone has that id as a name.
        if (!IsUsable(name.Text) || _accounts.Any(account => account.Id == name.Text.Trim()))
            return;
        if (!_names.TryGetValue(name.Provider, out HashSet<string>? names))
            _names[name.Provider] = names = new(StringComparer.OrdinalIgnoreCase);
        names.Add(name.Text.Trim());
    }

    /// <summary>For a name that someone else holds too: it no longer tells who is meant.</summary>
    public void ForgetName(PersonName name)
    {
        if (_names.TryGetValue(name.Provider, out HashSet<string>? names))
            names.Remove(name.Text.Trim());
    }

    public static bool IsNumber(string text) => text.Length > 0 && text.All(char.IsAsciiDigit);

    // Without a named platform the channel's own counts. An id that is not a number cannot be mistaken for one
    // of another platform.
    private static bool IsMeant(PersonAccount account, JournalMoment moment, string? namedProvider)
    {
        if (namedProvider is not null)
            return IsOn(account, namedProvider);
        return !IsNumber(account.Id)
            || (moment.HoldsPlatformIds && IsOn(account, moment.ChannelProvider));
    }

    private static bool IsOn(PersonAccount account, string provider) =>
        account.Provider.Equals(provider, StringComparison.OrdinalIgnoreCase);

    // The name that an earlier erasure wrote is the name of every erased person.
    private static bool IsUsable(string name) =>
        !string.IsNullOrWhiteSpace(name)
        && name.Trim() is not (PersonTableEraser.ErasedId or PersonTableEraser.ErasedDisplayName);
}
