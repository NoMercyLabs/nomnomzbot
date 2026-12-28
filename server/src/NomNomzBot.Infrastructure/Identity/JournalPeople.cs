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

using Newtonsoft.Json.Linq;

namespace NomNomzBot.Infrastructure.Identity;

/// <summary>
/// Who one JSON object of a payload names. The fields of one person share a prefix (<c>TargetUserId</c>,
/// <c>TargetDisplayName</c>).
/// </summary>
internal sealed class JournalPeople
{
    private const string BareId = "Id";

    // Who an event is about, in this order; else the first who did not just act on someone.
    private static readonly string[] LeadGroups =
    [
        JournalField.ViewerGroup,
        "Chatter",
        "Gifter",
        "From",
        "To",
        "Target",
        "Viewer",
        "Supporter",
    ];

    private readonly List<string> _present = [];
    private readonly HashSet<string> _own = [];
    private readonly HashSet<string> _others = [];

    private readonly bool _holdsName;

    public JournalPeople(JObject data, IReadOnlySet<string> ids, JournalPerson person)
    {
        List<Entry> fields =
        [
            .. data.Properties()
                .Where(entry => !IsEnvelope(entry))
                .Select(entry => new Entry(
                    JournalField.NameOf(entry.Name),
                    TextOf(entry.Value) ?? "",
                    entry.Value.Type == JTokenType.Integer
                ))
                .Where(field => field.Text.Length > 0 && !JournalField.IsFact(field.Name)),
        ];
        _holdsName = fields.Exists(field => JournalField.NameGroupOf(field.Name) is not null);
        foreach (Entry field in fields)
            AddId(field, ids, person, fields);
        _others.ExceptWith(_own);
        foreach ((string name, string text, _) in fields)
            if (
                JournalField.NameGroupOf(name) is { } group
                && person.IsName(text)
                && !IsOfOther(name)
            )
                Add(_own, group);

        HoldsOwnMessage =
            _own.Count == 0
            && !_present.Exists(group => !IsBystander(group))
            && fields.Exists(field =>
                field.Name == JournalField.MessageId && person.Sent(field.Text)
            );
        string? lead =
            LeadGroups.FirstOrDefault(_present.Contains)
            ?? _present.Find(group => !IsBystander(group));
        Leads = HoldsOwnMessage || (_own.Count > 0 && (lead is null || _own.Contains(lead)));
        // A nested part with its own id is a thing or a person of its own. Raw platform payloads write "id".
        StandsAlone =
            _own.Count == 0
            && (
                _others.Count > 0
                || data.Properties().Any(entry => JournalField.NameOf(entry.Name) == BareId)
            );
    }

    public bool Leads { get; }

    public bool StandsAlone { get; }

    public bool HasPerson => _own.Count > 0;

    /// <summary>True when an id proves the person, not only a name that someone else can have by now.</summary>
    public bool HasPersonById { get; private set; }

    public bool HasNobody => _present.Count == 0;

    private bool HoldsOwnMessage { get; }

    public bool IsOwn(string name) => _own.Any(group => JournalField.IsIn(name, group));

    public bool IsOfOther(string name) => _others.Any(group => JournalField.IsIn(name, group));

    /// <summary>The entry's own id and channel, which an erasure never touches.</summary>
    public static bool IsEnvelope(JProperty entry) =>
        entry.Name is "BroadcasterId" or "EventId" && Guid.TryParse(TextOf(entry.Value), out _);

    /// <summary>
    /// Whether a value in this field can be a person's id. A price, a count or a chat line can be the same number
    /// as a short platform id.
    /// </summary>
    public bool CanHoldId(string name, bool isInteger) =>
        isInteger switch
        {
            true => JournalField.IdGroupOf(name) is not null || (name == BareId && _holdsName),
            false => !JournalField.IsSpoken(name),
        };

    // The owner of an emote did not write the message that holds the emote.
    public static bool IsBystander(string group) =>
        group is "Moderator" or "Actor" or "Operator" or "Owner" or "EmoteOwner"
        || group.EndsWith("By", StringComparison.Ordinal);

    public static string? TextOf(JToken? value) =>
        value switch
        {
            JValue { Type: JTokenType.String or JTokenType.Integer } scalar => scalar.ToString(),
            _ => null,
        };

    private void AddId(
        Entry field,
        IReadOnlySet<string> ids,
        JournalPerson person,
        List<Entry> fields
    )
    {
        (string name, string text, bool isInteger) = field;
        string? group = JournalField.IdGroupOf(name);
        if (ids.Contains(text) && CanHoldId(name, isInteger))
        {
            HasPersonById = true;
            Add(_own, group ?? BareGroupOf(name));
        }
        else if (group is not null && person.IsName(text) && !JournalPerson.IsNumber(text))
            Add(_own, group);
        else if (group is not null && !IsNobody(text) && !IsAlsoTheName(group, text, fields))
            Add(_others, group);
    }

    private void Add(HashSet<string> side, string group)
    {
        side.Add(group);
        if (!_present.Contains(group))
            _present.Add(group);
    }

    private static string BareGroupOf(string name) =>
        name switch
        {
            BareId => JournalField.ViewerGroup,
            _ when name.EndsWith("Id", StringComparison.Ordinal) => name[..^2],
            _ => name,
        };

    private static bool IsNobody(string text) =>
        text == "anonymous" || (Guid.TryParse(text, out Guid id) && id == Guid.Empty);

    // Older song requests hold a display name in the id field.
    private static bool IsAlsoTheName(string group, string text, List<Entry> fields) =>
        fields.Exists(field => JournalField.NameGroupOf(field.Name) == group && field.Text == text);

    private sealed record Entry(string Name, string Text, bool IsInteger);
}
