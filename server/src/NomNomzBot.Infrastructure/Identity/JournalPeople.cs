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

    public JournalPeople(JObject data, IReadOnlySet<string> ids, JournalPerson person)
    {
        List<(string Name, string Text)> fields =
        [
            .. data.Properties()
                .Where(entry => !IsEnvelope(entry))
                .Select(entry => (JournalField.NameOf(entry.Name), TextOf(entry.Value) ?? ""))
                .Where(field => field.Item2.Length > 0 && !JournalField.IsFact(field.Item1)),
        ];
        foreach ((string name, string text) in fields)
            AddId(name, text, ids, person, fields);
        _others.ExceptWith(_own);
        foreach ((string name, string text) in fields)
            if (
                JournalField.NameGroupOf(name) is { } group
                && person.IsName(text)
                && !IsOfOther(name)
            )
                Add(_own, group);

        HoldsOwnMessage =
            _own.Count == 0
            && !_present.Exists(group => !IsBystander(group))
            && person.Sent(TextOf(data[JournalField.MessageId]) ?? "");
        string? lead =
            LeadGroups.FirstOrDefault(_present.Contains)
            ?? _present.Find(group => !IsBystander(group));
        Leads = HoldsOwnMessage || (_own.Count > 0 && (lead is null || _own.Contains(lead)));
        // A nested part with its own id is a thing or a person of its own.
        StandsAlone = _own.Count == 0 && (_others.Count > 0 || data.ContainsKey("Id"));
    }

    public bool Leads { get; }

    public bool StandsAlone { get; }

    public bool HasPerson => _own.Count > 0;

    public bool HasNobody => _present.Count == 0;

    private bool HoldsOwnMessage { get; }

    public bool IsOwn(string name) => _own.Any(group => JournalField.IsIn(name, group));

    public bool IsOfOther(string name) => _others.Any(group => JournalField.IsIn(name, group));

    /// <summary>The entry's own id and channel, which an erasure never touches.</summary>
    public static bool IsEnvelope(JProperty entry) =>
        entry.Name is "BroadcasterId" or "EventId" && Guid.TryParse(TextOf(entry.Value), out _);

    public static bool IsBystander(string group) =>
        group is "Moderator" or "Actor" or "Operator"
        || group.EndsWith("By", StringComparison.Ordinal);

    public static string? TextOf(JToken? value) =>
        value switch
        {
            JValue { Type: JTokenType.String or JTokenType.Integer } scalar => scalar.ToString(),
            _ => null,
        };

    private void AddId(
        string name,
        string text,
        IReadOnlySet<string> ids,
        JournalPerson person,
        List<(string Name, string Text)> fields
    )
    {
        string? group = JournalField.IdGroupOf(name);
        if (ids.Contains(text))
            Add(_own, group ?? BareGroupOf(name));
        else if (group is not null && person.IsName(text))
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
            "Id" => JournalField.ViewerGroup,
            _ when name.EndsWith("Id", StringComparison.Ordinal) => name[..^2],
            _ => name,
        };

    private static bool IsNobody(string text) =>
        text == "anonymous" || (Guid.TryParse(text, out Guid id) && id == Guid.Empty);

    // Older song requests hold a display name in the id field.
    private static bool IsAlsoTheName(
        string group,
        string text,
        List<(string Name, string Text)> fields
    ) =>
        fields.Exists(field => JournalField.NameGroupOf(field.Name) == group && field.Text == text);
}
