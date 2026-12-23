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

using System.Globalization;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace NomNomzBot.Infrastructure.Identity;

/// <summary>
/// The people in the JSON of one <c>ChannelEvents</c> row. The keys of one person share a prefix, in the journal
/// shape (<c>gifterUserId</c>, <c>gifterDisplayName</c>) and in the alert shape (<c>user.id</c>, <c>user.name</c>).
/// </summary>
internal sealed class ChannelEventPersonData
{
    private const string ErasedKey = "erased";
    private const string AnonymousKey = "isAnonymous";
    private const string ViewerGroup = "user";
    private const string ActorGroup = "actor";

    private static readonly string[] IdSuffixes =
    [
        "TwitchUserId",
        "BroadcasterId",
        "UserId",
        ".id",
    ];

    // Who the event line is about, in the order the chat history looks for them.
    private static readonly string[] LeadGroups =
    [
        ViewerGroup,
        "gifter",
        "from",
        "to",
        "target",
        "viewer",
        "supporter",
    ];

    private static readonly string[] BystanderGroups = ["moderator", "gifter", "recipient"];

    private static readonly string[] FreeTextKeys =
    [
        "message",
        "message.emotes",
        "streak.message",
        "supporter.message",
        "also_said",
        "reason",
        "input",
        "userInput",
        "announcement",
        "viewer.name",
        "supporter.name",
    ];

    // Facts of the event itself: a reward or tier that happens to equal a name stays.
    private static readonly string[] EventFactKeys =
    [
        "provider",
        "platform",
        "kind",
        "type",
        "costUnit",
        "source",
        "tier",
        "rewardTitle",
        "title",
    ];

    private readonly JObject _data;

    private ChannelEventPersonData(JObject data) => _data = data;

    /// <summary>A row without data, or with data that is not a JSON object, holds nobody.</summary>
    public static ChannelEventPersonData Parse(string? json) => new(Read(json) ?? new JObject());

    /// <summary>True for a row an erasure cleaned: a rebuild from the journal must leave it alone.</summary>
    public static bool IsErased(string? json) =>
        json?.Contains($"\"{ErasedKey}\"", StringComparison.Ordinal) == true
        && Read(json)?.Value<bool?>(ErasedKey) == true;

    public string? Provider => Text("provider") ?? Text("user.provider") ?? Text("platform");

    public DateTime? OccurredAt
    {
        get
        {
            bool isKnown = DateTime.TryParse(
                Text("occurredAt"),
                CultureInfo.InvariantCulture,
                DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal,
                out DateTime occurredAt
            );
            return isKnown ? occurredAt : null;
        }
    }

    public bool NamesPerson(string id) => People().Any(person => person.Id == id);

    public bool HoldsValue(string id) => _data.Properties().Any(property => TextOf(property) == id);

    /// <summary>
    /// Takes the person with these ids out and marks the row. When the event was theirs it becomes anonymous and
    /// loses its free text; as a bystander only their own keys go, and the other person's line stays.
    /// </summary>
    public void Erase(IReadOnlySet<string> ids)
    {
        List<string> own = GroupsOf(ids);
        bool leads = Leads(own);
        List<JProperty> theirs = [.. _data.Properties().Where(entry => IsInAny(entry.Name, own))];
        List<string> names = [.. theirs.Where(IsName).Select(TextOf).OfType<string>()];
        theirs.ForEach(entry => entry.Remove());

        List<string> others = [.. People().Select(person => person.Group)];
        List<JProperty> freeText =
        [
            .. _data
                .Properties()
                .Where(entry => IsFreeText(entry.Name) && (leads || Mentions(entry, names))),
        ];
        freeText.ForEach(entry => entry.Remove());
        List<JProperty> copies =
        [
            .. _data
                .Properties()
                .Where(entry => IsCopyOfName(entry, names) && !IsInAny(entry.Name, others)),
        ];
        copies.ForEach(entry => entry.Remove());

        _data[ErasedKey] = true;
        if (leads)
            _data[AnonymousKey] = true;
    }

    /// <summary>What the row says about the person with these ids, without anybody else in it.</summary>
    public string? OwnFacts(IReadOnlySet<string> ids)
    {
        if (!_data.HasValues)
            return null;

        List<string> own = GroupsOf(ids);
        bool leads = Leads(own);
        List<string> others =
        [
            .. People().Select(person => person.Group).Concat(BystanderGroups).Except(own),
        ];
        JObject facts = new(
            _data
                .Properties()
                .Where(entry => IsInAny(entry.Name, own) || !IsInAny(entry.Name, others))
                .Where(entry => leads || !IsFreeText(entry.Name))
        );
        return facts.ToString(Formatting.None);
    }

    public string ToJson() => _data.ToString(Formatting.None);

    // Dates stay the text they were: a parsed date would be written back in another format.
    private static JObject? Read(string? json)
    {
        try
        {
            return JsonConvert.DeserializeObject<JToken>(
                    json ?? string.Empty,
                    new JsonSerializerSettings { DateParseHandling = DateParseHandling.None }
                ) as JObject;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private List<(string Group, string Id)> People()
    {
        List<(string Group, string Id)> people = [];
        foreach (JProperty entry in _data.Properties())
        {
            if (GroupOf(entry.Name) is { } group && TextOf(entry) is { Length: > 0 } id)
                people.Add((group, id));
        }

        return people;
    }

    private List<string> GroupsOf(IReadOnlySet<string> ids)
    {
        List<(string Group, string Id)> people = People();
        List<string> matched = GroupsWith(people, ids);
        if (matched.Count > 0)
            return matched;

        // The row is linked to the person, but under an account they no longer hold: its actor is them.
        string? actorId = people.FirstOrDefault(person => person.Group == ActorGroup).Id;
        if (actorId is not null)
            return GroupsWith(people, new HashSet<string> { actorId });

        return [ViewerGroup, "viewer", "supporter", ActorGroup];
    }

    private static List<string> GroupsWith(
        List<(string Group, string Id)> people,
        IReadOnlySet<string> ids
    ) => [.. people.Where(person => ids.Contains(person.Id)).Select(person => person.Group)];

    private bool Leads(List<string> own)
    {
        List<string> present = [.. People().Select(person => person.Group)];
        string? lead = LeadGroups.FirstOrDefault(group =>
            present.Contains(group, StringComparer.OrdinalIgnoreCase)
        );
        return lead is null || own.Contains(lead, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>The prefix of a key that holds a person's id, or null for any other key.</summary>
    private static string? GroupOf(string key)
    {
        if (key.Equals("userId", StringComparison.OrdinalIgnoreCase))
            return ViewerGroup;

        string? suffix = IdSuffixes.FirstOrDefault(end =>
            key.EndsWith(end, StringComparison.OrdinalIgnoreCase)
        );
        return suffix is null ? null : key[..^suffix.Length];
    }

    private static bool IsInAny(string key, List<string> groups) =>
        groups.Exists(group => IsIn(key, group));

    private static bool IsIn(string key, string group)
    {
        if (group.Length == 0)
            return GroupOf(key) is "";

        if (!key.StartsWith(group, StringComparison.OrdinalIgnoreCase))
            return false;

        return key.Length == group.Length
            || key[group.Length] == '.'
            || char.IsUpper(key[group.Length]);
    }

    private static bool IsName(JProperty entry) =>
        GroupOf(entry.Name) is null
        && (
            LeadGroups.Contains(entry.Name, StringComparer.OrdinalIgnoreCase)
            || entry.Name.Contains("name", StringComparison.OrdinalIgnoreCase)
            || entry.Name.Contains("login", StringComparison.OrdinalIgnoreCase)
            || entry.Name.Contains("display", StringComparison.OrdinalIgnoreCase)
        )
        && !string.IsNullOrWhiteSpace(TextOf(entry));

    private static bool IsFreeText(string key) =>
        FreeTextKeys.Contains(key, StringComparer.OrdinalIgnoreCase);

    private static bool Mentions(JProperty entry, List<string> names) =>
        names.Exists(name =>
            entry.Value.ToString().Contains(name, StringComparison.OrdinalIgnoreCase)
        );

    private static bool IsCopyOfName(JProperty entry, List<string> names) =>
        !EventFactKeys.Contains(entry.Name, StringComparer.OrdinalIgnoreCase)
        && names.Contains(TextOf(entry) ?? string.Empty, StringComparer.OrdinalIgnoreCase);

    private string? Text(string key) =>
        TextOf(_data.Property(key, StringComparison.OrdinalIgnoreCase));

    private static string? TextOf(JProperty? entry)
    {
        if (entry?.Value is not JValue { Value: { } value })
            return null;

        return Convert.ToString(value, CultureInfo.InvariantCulture);
    }
}
