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

using Microsoft.EntityFrameworkCore;
using Newtonsoft.Json;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Domain.Commands.Entities;
using NomNomzBot.Domain.Commands.Events;
using NomNomzBot.Domain.EventStore.Entities;
using NomNomzBot.Domain.Webhooks.Entities;

namespace NomNomzBot.Infrastructure.Identity;

/// <summary>One phrase the streamer said out loud on their channel.</summary>
internal sealed record SpokenPhrase(Guid BroadcasterId, string Text, DateTime SpokenAt);

/// <summary>
/// What a streamer said out loud on the channels they own. A phrase names no person, so the channel's owner is
/// the person. It is kept in the live transcript, in the event log and in the stored body of an outbound webhook.
/// </summary>
internal sealed class OwnerSpeechRows(IApplicationDbContext db, Guid ownerUserId)
{
    private const string HeardEventType = nameof(VoiceTranscriptHeardEvent);

    // The log keeps its rows, because their positions drive replays. Readers skip a row with an empty payload.
    private const string ErasedPayload = "null";

    public async Task<int> CountAsync(CancellationToken cancellationToken) =>
        await Segments().CountAsync(cancellationToken)
        + await HeardEvents().CountAsync(cancellationToken)
        + await Deliveries().CountAsync(cancellationToken);

    /// <summary>Erases at once and returns the row count per table.</summary>
    public async Task<IReadOnlyList<(string Table, int Rows)>> EraseAsync(
        CancellationToken cancellationToken
    ) =>
        [
            ("VoiceTranscriptSegments", await Segments().ExecuteDeleteAsync(cancellationToken)),
            (
                "EventJournals",
                await HeardEvents()
                    .ExecuteUpdateAsync(
                        heard => heard.SetProperty(row => row.Payload, ErasedPayload),
                        cancellationToken
                    )
            ),
            ("OutboundWebhookDeliveries", await Deliveries().ExecuteDeleteAsync(cancellationToken)),
        ];

    /// <summary>
    /// The newest phrases first, each one once: a phrase said while live is in the transcript and in the log, one
    /// said while offline is in the log only.
    /// </summary>
    public async Task<IReadOnlyList<SpokenPhrase>> ReadAsync(
        int limit,
        CancellationToken cancellationToken
    )
    {
        List<SpokenPhrase> live = await Segments()
            .OrderByDescending(segment => segment.SpokenAt)
            .Take(limit)
            .Select(segment => new SpokenPhrase(
                segment.BroadcasterId,
                segment.Text,
                segment.SpokenAt
            ))
            .ToListAsync(cancellationToken);
        List<EventJournal> heard = await HeardEvents()
            .AsNoTracking()
            .OrderByDescending(row => row.OccurredAt)
            .Take(limit)
            .ToListAsync(cancellationToken);

        return
        [
            .. live.Concat(heard.SelectMany(PhraseOf))
                .DistinctBy(phrase => (phrase.BroadcasterId, phrase.SpokenAt))
                .OrderByDescending(phrase => phrase.SpokenAt)
                .Take(limit),
        ];
    }

    /// <summary>How many phrases there are without a limit, each one once like <see cref="ReadAsync"/>.</summary>
    public async Task<int> CountPhrasesAsync(CancellationToken cancellationToken) =>
        await Segments()
            .Select(segment => new
            {
                BroadcasterId = (Guid?)segment.BroadcasterId,
                segment.SpokenAt,
            })
            .Union(
                HeardEvents().Select(row => new { row.BroadcasterId, SpokenAt = row.OccurredAt })
            )
            .CountAsync(cancellationToken);

    private static IEnumerable<SpokenPhrase> PhraseOf(EventJournal row) =>
        JsonConvert.DeserializeObject<VoiceTranscriptHeardEvent>(row.Payload) switch
        {
            { } heard when row.BroadcasterId is { } channel =>
            [
                new SpokenPhrase(channel, heard.Text, row.OccurredAt),
            ],
            _ => [],
        };

    private IQueryable<Guid> OwnedChannels() =>
        db
            .Channels.IgnoreQueryFilters()
            .Where(channel => channel.OwnerUserId == ownerUserId)
            .Select(channel => channel.Id);

    private IQueryable<VoiceTranscriptSegment> Segments()
    {
        IQueryable<Guid> owned = OwnedChannels();
        return db
            .VoiceTranscriptSegments.IgnoreQueryFilters()
            .Where(segment => owned.Contains(segment.BroadcasterId));
    }

    // The heard event has no acting user, so its payload is never sealed under a person's key.
    private IQueryable<EventJournal> HeardEvents()
    {
        IQueryable<Guid> owned = OwnedChannels();
        return db
            .EventJournals.IgnoreQueryFilters()
            .Where(row =>
                row.EventType == HeardEventType
                && row.Payload != ErasedPayload
                && row.BroadcasterId != null
                && owned.Contains(row.BroadcasterId.Value)
            );
    }

    private IQueryable<OutboundWebhookDelivery> Deliveries()
    {
        IQueryable<Guid> owned = OwnedChannels();
        return db
            .OutboundWebhookDeliveries.IgnoreQueryFilters()
            .Where(delivery =>
                delivery.EventType == HeardEventType && owned.Contains(delivery.BroadcasterId)
            );
    }
}
