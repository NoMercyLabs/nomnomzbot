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
    private static readonly Scope Root = new(Provider: null, Leads: false, PersonActed: null);

    private static readonly string[] Platforms =
    [
        AuthEnums.Platform.Twitch,
        AuthEnums.Platform.Kick,
        AuthEnums.Platform.YouTube,
        AuthEnums.LoginProvider.Twitter,
    ];

    private Pass _pass;
    private bool _changed;

    // Told by the survey of the whole entry. An entry that names others, and the person not by an id, is theirs.
    private bool _isProven;
    private bool _namesOther;
    private bool _quotesPerson;

    private enum Pass
    {
        Learn,
        Survey,
        Erase,
    }

    /// <summary>
    /// The payload without the person, or null when there is nothing to take out. Make a new eraser for each
    /// payload: what it found in one says nothing about the next.
    /// </summary>
    public string? Erase(string payload)
    {
        if (Read(payload) is not JContainer root)
            return null;

        _pass = Pass.Survey;
        Visit(root, Root);
        bool isOfOthers = !_isProven && _namesOther;
        if (isOfOthers && !_quotesPerson)
            return null;

        _pass = Pass.Erase;
        bool leads = Visit(root, Root);
        if (!_changed)
            return null;
        if (_isProven && leads && root is JObject entry)
            entry[ErasedJournalEntry.Key] = true;
        return root.ToString(Formatting.None);
    }

    /// <summary>Remembers the names that the payload gives to the person's id.</summary>
    public void Learn(string payload)
    {
        _pass = Pass.Learn;
        if (Read(payload) is JContainer root)
            Visit(root, Root);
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
        PayloadPeople people = new(data, ids, text => IsName(text, provider));
        if (_pass == Pass.Survey)
            Survey(people);
        Scope here = new(
            provider,
            people.Leads || (scope.Leads && !people.StandsAlone),
            people.PersonActed ?? scope.PersonActed
        );
        foreach (JProperty entry in data.Properties().ToList())
            if (!PayloadPeople.IsEnvelope(entry))
                VisitValue(entry.Value, new(JournalField.NameOf(entry.Name), people, ids, here));
        return here.Leads;
    }

    private void Survey(PayloadPeople people)
    {
        _isProven |= people.HasPersonById;
        _namesOther |= people.NamesOtherById;
        _quotesPerson |= people.QuotesPerson;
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
            case JValue { Type: JTokenType.Integer } number
                when field.People.IsPersonId(field.Name, number.ToString()):
                VisitOwnNumber(number);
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
        if (JournalField.IsFact(field.Name))
            return;
        switch (_pass)
        {
            case Pass.Learn when GivesName(field):
                person.LearnName(new(PlatformOf(field.Here.Provider), text));
                break;
            case Pass.Survey:
                _isProven |= ProvesPerson(text, field);
                break;
            case Pass.Erase when ReplacementFor(text, field) is { } replacement:
                Replace(value, replacement);
                break;
        }
    }

    private void VisitOwnNumber(JValue number)
    {
        _isProven = true;
        if (_pass == Pass.Erase)
            Replace(number, 0L);
    }

    private static bool GivesName(Field field) =>
        field.People.HasPersonById
        && field.IsOwn
        && JournalField.NameGroupOf(field.Name) is not null;

    // A number inside a longer key can be anything, so alone it proves nothing.
    private static bool ProvesPerson(string text, Field field) =>
        field.People.IsPersonId(field.Name, text)
        || IsKeyWith(text, field, field.Ids.Where(id => !JournalPerson.IsNumber(id)));

    private string? ReplacementFor(string text, Field field)
    {
        if (field.People.IsPersonId(field.Name, text))
            return Guid.TryParse(text, out _) ? Guid.Empty.ToString() : "";
        if (!_isProven)
            return HoldsPersonByName(text, field) ? "" : null;
        if (field.IsOfOther)
            return null;
        if (JournalField.IsVerdict(field.Name))
            return field.Here.PersonActed ?? field.Here.Leads ? "" : null;
        if (IsKeyWith(text, field, field.Ids))
            return "";
        return IsOfPerson(field) && !IsMachineValue(text) && !IsId(field) ? "" : null;
    }

    // A list of ids in an entry about the person can hold the ids of others.
    private static bool IsOfPerson(Field field) =>
        field.IsOwn || (field.Here.Leads && JournalField.IdGroupOf(field.Name) is null);

    // Without an id only the name goes, and the words that the entry quotes from that name.
    private bool HoldsPersonByName(string text, Field field)
    {
        if (field.People.IsInQuoteOfPerson(field.Name))
            return !IsId(field);
        bool namesSomeone =
            JournalField.NameGroupOf(field.Name) is not null
            || JournalField.IdGroupOf(field.Name) is not null;
        return !_namesOther && namesSomeone && IsName(text, field.Here.Provider);
    }

    private bool IsName(string text, string? provider) => person.IsName(PlatformOf(provider), text);

    private string PlatformOf(string? provider) => provider ?? moment.ChannelProvider;

    private void Replace(JValue value, object replacement)
    {
        value.Value = replacement;
        _changed = true;
    }

    // A key that is built from an id, like "chat:4242". A link or a line of text is no key.
    private static bool IsKeyWith(string text, Field field, IEnumerable<string> ids) =>
        !JournalField.IsSpoken(field.Name)
        && !text.Any(char.IsWhiteSpace)
        && !text.Contains("://", StringComparison.Ordinal)
        && ids.Any(id => HoldsToken(text, id));

    // A chat line like "[1]" is words, although it reads as JSON.
    private static bool IsWords(JContainer embedded, Field field) =>
        embedded is JArray list
        && JournalField.IsSpoken(field.Name)
        && !list.Children<JObject>().Any();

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
            .Select(entry => PayloadPeople.TextOf(entry.Value)?.ToLowerInvariant())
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

    [GeneratedRegex(
        @"^(\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}\S*|-?(\d+\.)?\d{2}:\d{2}:\d{2}(\.\d+)?)$",
        RegexOptions.None,
        matchTimeoutMilliseconds: 1000
    )]
    private static partial Regex TimeValue();

    /// <summary>What an object passes on to the objects inside it.</summary>
    private sealed record Scope(string? Provider, bool Leads, bool? PersonActed);

    private sealed record Field(string Name, PayloadPeople People, HashSet<string> Ids, Scope Here)
    {
        public bool IsOwn => People.IsOwn(Name);

        public bool IsOfOther => People.IsOfOther(Name);

        public Scope Inside => Here with { Leads = Here.Leads && !IsOfOther };
    }
}
