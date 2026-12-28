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

using System.Text.RegularExpressions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Infrastructure.EventStore;

namespace NomNomzBot.Infrastructure.Identity;

/// <summary>Takes one person out of one journal payload. It walks the JSON, so it needs no list of event types.</summary>
internal sealed partial class JournalPayloadEraser(JournalPerson person, JournalMoment moment)
{
    private const string EmptyPayload = "null";
    private const string ErasedWord = "deleted";
    private const string ErasedMention = $"@{ErasedWord}";

    private static readonly string[] ProfileHosts =
    [
        "twitch.tv",
        "kick.com",
        "youtube.com",
        "x.com",
        "twitter.com",
    ];

    private static readonly string[] Platforms =
    [
        AuthEnums.Platform.Twitch,
        AuthEnums.Platform.Kick,
        AuthEnums.Platform.YouTube,
        AuthEnums.LoginProvider.Twitter,
    ];

    private bool _changed;
    private bool _learns;

    /// <summary>The payload without the person, or null when there is nothing to take out.</summary>
    public string? Erase(string payload)
    {
        if (Read(payload) is not JContainer root)
            return person.AllIds.Any(id => HoldsToken(payload, id)) ? EmptyPayload : null;

        _changed = false;
        bool leads = Visit(root, new(null, Leads: false));
        if (!_changed)
            return null;
        if (leads && root is JObject entry)
            entry[ErasedJournalEntry.Key] = true;
        return root.ToString(Formatting.None);
    }

    /// <summary>Remembers the names and the words that the payload gives to the person's id.</summary>
    public void Learn(string payload)
    {
        _learns = true;
        if (Read(payload) is JContainer root)
            Visit(root, new(null, Leads: false));
    }

    private bool Visit(JToken token, Scope scope)
    {
        if (token is JObject data)
            return VisitObject(data, scope);
        foreach (JToken child in token.Children().ToList())
            Visit(child, scope);
        return false;
    }

    private bool VisitObject(JObject data, Scope scope)
    {
        string? provider = ProviderIn(data) ?? scope.Provider;
        HashSet<string> ids = person.IdsAt(moment, provider);
        JournalPeople people = new(data, ids, person);
        bool leads = people.Leads || (scope.Leads && !people.StandsAlone);
        foreach (JProperty entry in data.Properties().ToList())
        {
            if (JournalPeople.IsEnvelope(entry))
                continue;
            Field field = new(JournalField.NameOf(entry.Name), people, ids, leads, provider);
            VisitValue(entry.Value, field);
        }
        return leads;
    }

    private void VisitValue(JToken value, Field field)
    {
        switch (value)
        {
            case JObject:
                Visit(value, field.Inside);
                break;
            case JArray:
                foreach (JToken child in value.Children().ToList())
                    VisitValue(child, field);
                break;
            case JValue { Type: JTokenType.Integer } number when IsOwnNumber(number, field):
                Replace(number, 0L);
                break;
            case JValue { Type: JTokenType.String } text:
                VisitText(text, field);
                break;
        }
    }

    private void VisitText(JValue value, Field field)
    {
        string text = value.ToString();
        if (text.Length == 0)
            return;
        if (text[0] is '{' or '[' && Read(text) is JContainer embedded && !IsWords(embedded, field))
        {
            bool before = _changed;
            _changed = false;
            VisitValue(embedded, field);
            if (_changed)
                value.Value = embedded.ToString(Formatting.None);
            _changed |= before;
            return;
        }
        if (_learns)
            LearnFrom(text, field);
        else if (ReplacementFor(text, field) is { } replacement && replacement != text)
            Replace(value, replacement);
    }

    private void LearnFrom(string text, Field field)
    {
        if (!field.People.HasPersonById || field.IsOfOther || JournalField.IsFact(field.Name))
            return;
        if (field.Name == JournalField.MessageId && field.Leads)
            person.LearnMessage(text);
        else if (field.IsOwn && JournalField.NameGroupOf(field.Name) is not null)
            person.LearnName(text);
        else if (field.Leads && JournalField.IsText(field.Name) && !IsReason(field) && !IsId(field))
            person.LearnText(moment.ChannelId, text);
    }

    private string? ReplacementFor(string text, Field field)
    {
        if (JournalField.IsFact(field.Name))
            return null;
        if (field.People.CanHoldId(field.Name, isInteger: false))
        {
            if (field.Ids.Contains(text))
                return Guid.TryParse(text, out _) ? Guid.Empty.ToString() : "";
            if (!text.Any(char.IsWhiteSpace) && field.Ids.Any(id => HoldsToken(text, id)))
                return "";
        }
        if (field.IsOfOther)
            return WithoutPerson(text, field);
        if (field.IsOwn || field.Leads || (IsReason(field) && field.People.HasPerson))
            return IsMachineValue(text) || IsId(field) ? null : "";
        if (JournalField.IsText(field.Name))
            return (field.People.HasNobody && person.Said(moment.ChannelId, text)) switch
            {
                true => "",
                false => WithoutPerson(text, field),
            };
        return person.IsName(text) || IsLinkToPerson(text) ? "" : null;
    }

    private void Replace(JValue value, object replacement)
    {
        value.Value = replacement;
        _changed = true;
    }

    // Only the page of the person: a login can be a word that is part of many addresses, like "images".
    private bool IsLinkToPerson(string text) =>
        Uri.TryCreate(text, UriKind.Absolute, out Uri? link)
        && Array.Exists(
            ProfileHosts,
            host =>
                link.Host.Equals(host, StringComparison.OrdinalIgnoreCase)
                || link.Host.EndsWith($".{host}", StringComparison.OrdinalIgnoreCase)
        )
        && link.Segments.Length > 1
        && person.IsName(Uri.UnescapeDataString(link.Segments[1].TrimEnd('/')));

    // Only an explicit mention or an id that is no number: a plain word that equals a login, or a number that
    // equals an id, belongs to the other person's text.
    private string WithoutPerson(string text, Field field) =>
        field
            .Ids.Where(id => !JournalPerson.IsNumber(id))
            .Aggregate(
                Mention()
                    .Replace(
                        text,
                        match => person.IsName(match.Value) ? ErasedMention : match.Value
                    ),
                (rest, id) => rest.Replace(id, ErasedWord, StringComparison.OrdinalIgnoreCase)
            );

    private bool IsOwnNumber(JValue number, Field field) =>
        !_learns
        && field.Ids.Contains(number.ToString())
        && field.People.CanHoldId(field.Name, isInteger: true);

    // A chat line like "[1]" is words, although it reads as JSON.
    private static bool IsWords(JContainer embedded, Field field) =>
        embedded is JArray list
        && JournalField.IsSpoken(field.Name)
        && !list.Children<JObject>().Any();

    private static bool IsReason(Field field) => field.Name == JournalField.Reason;

    // The id of a message, a reward or a redemption: the read models are keyed on it.
    private static bool IsId(Field field) =>
        field.Name.EndsWith("Id", StringComparison.Ordinal)
        && JournalField.IdGroupOf(field.Name) is null;

    private static bool IsMachineValue(string text) =>
        Guid.TryParse(text, out _) || TimeValue().IsMatch(text);

    private static bool HoldsToken(string text, string token)
    {
        int at = text.IndexOf(token, StringComparison.OrdinalIgnoreCase);
        while (at >= 0)
        {
            int end = at + token.Length;
            if (
                (at == 0 || !IsTokenPart(text[at - 1]))
                && (end == text.Length || !IsTokenPart(text[end]))
            )
                return true;
            at = text.IndexOf(token, at + 1, StringComparison.OrdinalIgnoreCase);
        }
        return false;
    }

    private static bool IsTokenPart(char letter) =>
        char.IsLetterOrDigit(letter) || letter is '_' or '-';

    private static string? ProviderIn(JObject data) =>
        data.Properties()
            .Where(entry =>
                entry.Name.EndsWith("Provider", StringComparison.OrdinalIgnoreCase)
                || entry.Name.EndsWith("Platform", StringComparison.OrdinalIgnoreCase)
            )
            .Select(entry => JournalPeople.TextOf(entry.Value)?.ToLowerInvariant())
            .FirstOrDefault(value => Platforms.Contains(value));

    // Dates stay the text they were: a parsed date would be written back in another format.
    private static JToken? Read(string json)
    {
        try
        {
            return JsonConvert.DeserializeObject<JToken>(
                json,
                new JsonSerializerSettings { DateParseHandling = DateParseHandling.None }
            );
        }
        catch (JsonException)
        {
            return null;
        }
    }

    // A YouTube handle can hold a dot or a dash: "@sam-fisher" is not a mention of "sam".
    [GeneratedRegex(
        @"@[\p{L}\p{N}_]+([.\-·][\p{L}\p{N}_]+)*",
        RegexOptions.None,
        matchTimeoutMilliseconds: 1000
    )]
    private static partial Regex Mention();

    [GeneratedRegex(
        @"^(\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}\S*|-?(\d+\.)?\d{2}:\d{2}:\d{2}(\.\d+)?)$",
        RegexOptions.None,
        matchTimeoutMilliseconds: 1000
    )]
    private static partial Regex TimeValue();

    private sealed record Scope(string? Provider, bool Leads);

    private sealed record Field(
        string Name,
        JournalPeople People,
        HashSet<string> Ids,
        bool Leads,
        string? Provider
    )
    {
        public bool IsOwn => People.IsOwn(Name);

        public bool IsOfOther => People.IsOfOther(Name);

        public Scope Inside => new(Provider, Leads && !IsOfOther);
    }
}
