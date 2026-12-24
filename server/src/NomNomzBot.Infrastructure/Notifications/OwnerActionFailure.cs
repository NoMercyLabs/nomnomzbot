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

using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NomNomzBot.Domain.EventStore.Entities;
using NomNomzBot.Domain.Widgets.Events;

namespace NomNomzBot.Infrastructure.Notifications;

/// <summary>One <see cref="OwnerActionFailedEvent"/> as read back from the journal.</summary>
public sealed record OwnerActionFailure(
    Guid EventId,
    DateTime OccurredAt,
    string ActionType,
    string Caller,
    string Source,
    Guid? CallerId,
    string Error,
    string? ErrorCode
)
{
    public static OwnerActionFailure FromJournal(EventJournal entry)
    {
        JObject payload = Parse(entry);
        bool hasCallerId = Guid.TryParse(
            Text(payload, nameof(OwnerActionFailedEvent.CallerId)),
            out Guid callerId
        );
        return new(
            entry.EventId,
            entry.OccurredAt,
            Text(payload, nameof(OwnerActionFailedEvent.ActionType)),
            Text(payload, nameof(OwnerActionFailedEvent.Caller)),
            Text(payload, nameof(OwnerActionFailedEvent.Source)),
            hasCallerId ? callerId : null,
            Text(payload, nameof(OwnerActionFailedEvent.Error)),
            payload.Value<string>(nameof(OwnerActionFailedEvent.ErrorCode))
        );
    }

    private static string Text(JObject payload, string property) =>
        payload.Value<string>(property) ?? string.Empty;

    private static JObject Parse(EventJournal entry)
    {
        if (entry.PayloadIsEncrypted)
            return [];

        try
        {
            return JObject.Parse(entry.Payload);
        }
        catch (JsonReaderException)
        {
            return [];
        }
    }
}
