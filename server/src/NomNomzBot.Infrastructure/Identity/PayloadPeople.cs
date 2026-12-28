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
internal sealed class PayloadPeople
{
    private const string BareId = "Id";
    private const string BareText = "Text";
    private const string QuotedGroup = "ReplyParent";
    private const string QuotedLogin = "ReplyParentUserLogin";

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

    private readonly IReadOnlySet<string> _ids;
    private readonly Func<string, bool> _isPersonName;
    private readonly List<Entry> _fields;
    private readonly bool _bareIdIsOfPerson;
    private readonly List<string> _present = [];
    private readonly HashSet<string> _own = [];
    private readonly HashSet<string> _others = [];

    public PayloadPeople(JObject data, IReadOnlySet<string> ids, Func<string, bool> isPersonName)
    {
        _ids = ids;
        _isPersonName = isPersonName;
        _fields = FieldsOf(data);
        // Raw platform payloads write "id" for a person, beside the name, and also for a thing.
        _bareIdIsOfPerson =
            _fields.Exists(field => JournalField.NameGroupOf(field.Name) is not null)
            && !_fields.Exists(field =>
                JournalField.IdGroupOf(field.Name) == JournalField.ViewerGroup
            );
        _fields.ForEach(AddId);
        _others.ExceptWith(_own);
        _fields.ForEach(AddName);

        NamesOtherById = _others.Count > 0;
        QuotesPerson =
            _own.Contains(QuotedGroup)
            && _fields.Exists(field => field.Name == QuotedLogin && isPersonName(field.Text));
        // A nested part with its own id is a thing or a person of its own, unless it holds the words.
        StandsAlone =
            _own.Count == 0
            && (_others.Any(group => !IsAside(group)) || (Has(BareId) && !Has(BareText)));
        Leads = IsAboutPerson();
        _fields.ForEach(AddNamedOther);
        PersonActed = WhoActed();
    }

    /// <summary>The object is about the person, so its loose fields are theirs.</summary>
    public bool Leads { get; }

    public bool StandsAlone { get; }

    /// <summary>True when an id proves the person, not only a name that someone else can have by now.</summary>
    public bool HasPersonById { get; private set; }

    public bool NamesOtherById { get; }

    /// <summary>A reply that quotes the person, told by their login: the quoted words are theirs.</summary>
    public bool QuotesPerson { get; }

    /// <summary>Whether the person is the one who acted (a moderator); null when the object does not say.</summary>
    public bool? PersonActed { get; }

    public bool IsOwn(string name) => _own.Any(group => JournalField.IsIn(name, group));

    public bool IsOfOther(string name) => _others.Any(group => JournalField.IsIn(name, group));

    public bool IsInQuoteOfPerson(string name) =>
        QuotesPerson && JournalField.IsIn(name, QuotedGroup);

    /// <summary>
    /// Whether the value is the person's id. A price, a game or a chat line can be the same number as a platform
    /// id, so a number counts only in a field that holds the id of a person.
    /// </summary>
    public bool IsPersonId(string name, string text)
    {
        if (!_ids.Contains(text))
            return false;
        if (!JournalPerson.IsNumber(text))
            return !JournalField.IsSpoken(name);
        return JournalField.IdGroupOf(name) is not null || (name == BareId && _bareIdIsOfPerson);
    }

    /// <summary>The entry's own id and channel, which an erasure never touches.</summary>
    public static bool IsEnvelope(JProperty entry) =>
        entry.Name is "BroadcasterId" or "EventId" && Guid.TryParse(TextOf(entry.Value), out _);

    public static string? TextOf(JToken? value) =>
        value switch
        {
            JValue { Type: JTokenType.String or JTokenType.Integer } scalar => scalar.ToString(),
            _ => null,
        };

    private static List<Entry> FieldsOf(JObject data) =>
        [
            .. data.Properties()
                .Where(entry => !IsEnvelope(entry))
                .Select(entry => new Entry(
                    JournalField.NameOf(entry.Name),
                    TextOf(entry.Value) ?? ""
                ))
                .Where(field => field.Text.Length > 0 && !JournalField.IsFact(field.Name)),
        ];

    private bool Has(string name) => _fields.Exists(field => field.Name == name);

    private void AddId(Entry field)
    {
        string? group = JournalField.IdGroupOf(field.Name);
        if (IsPersonId(field.Name, field.Text))
        {
            HasPersonById = true;
            Add(_own, group ?? BareGroupOf(field.Name));
            return;
        }
        if (group is null || IsNobody(field.Text))
            return;

        if (!JournalPerson.IsNumber(field.Text) && _isPersonName(field.Text))
            Add(_own, group);
        else if (!IsAlsoTheName(group, field.Text))
            Add(_others, group);
    }

    private void AddName(Entry field)
    {
        if (
            JournalField.NameGroupOf(field.Name) is { } group
            && _isPersonName(field.Text)
            && !IsOfOther(field.Name)
        )
            Add(_own, group);
    }

    // A moderator or a quoted chatter can be there with a name only. They are not the person the entry is about.
    private void AddNamedOther(Entry field)
    {
        if (
            JournalField.NameGroupOf(field.Name) is { } group
            && (IsActor(group) || IsAside(group))
            && !IsOwn(field.Name)
        )
            _others.Add(group);
    }

    private bool IsAboutPerson()
    {
        string? lead =
            LeadGroups.FirstOrDefault(_present.Contains)
            ?? _present.Find(group => !IsActor(group) && !IsAside(group));
        if (lead is not null)
            return _own.Contains(lead);
        return _own.Any(IsActor) && !_fields.Exists(NamesSomeoneElse);
    }

    private bool NamesSomeoneElse(Entry field) =>
        JournalField.NameGroupOf(field.Name) is { } group
        && !IsOwn(field.Name)
        && !IsActor(group)
        && !IsAside(group);

    private bool? WhoActed()
    {
        if (_own.Any(IsActor))
            return true;
        return _others.Any(IsActor) ? false : null;
    }

    private void Add(HashSet<string> side, string group)
    {
        side.Add(group);
        if (!_present.Contains(group))
            _present.Add(group);
    }

    // Someone who acted on the one the entry is about. Alone in an entry, the entry is about them.
    private static bool IsActor(string group) =>
        group is "Moderator" or "Actor" or "Operator" or "Owner"
        || group.EndsWith("By", StringComparison.Ordinal);

    // Someone an entry only mentions: its words are never theirs, except in their own fields.
    private static bool IsAside(string group) =>
        group is "Mention" or "EmoteOwner" or QuotedGroup or "ReplyThread" or "Broadcaster"
        || group.EndsWith("Channel", StringComparison.Ordinal);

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
    private bool IsAlsoTheName(string group, string text) =>
        _fields.Exists(field =>
            JournalField.NameGroupOf(field.Name) == group && field.Text == text
        );

    private sealed record Entry(string Name, string Text);
}
