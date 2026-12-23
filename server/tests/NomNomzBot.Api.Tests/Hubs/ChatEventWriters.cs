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

using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Commands.Services;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.EventStore;
using NomNomzBot.Domain.Platform;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Analytics;
using NSubstitute;

namespace NomNomzBot.Api.Tests.Hubs;

/// <summary>Runs the real writers of the channel event log for one event, as the live bot does.</summary>
internal static class ChatEventWriters
{
    /// <summary>The journal fold that logs the event (follow, sub, gift, cheer, raid, reward…).</summary>
    public static async Task Journal(IApplicationDbContext db, IDomainEvent @event)
    {
        EventRecord record = new(
            Id: 1,
            EventId: @event.EventId,
            BroadcasterId: @event.BroadcasterId,
            StreamPosition: 1,
            EventType: @event.GetType().Name,
            EventVersion: 1,
            Source: "test",
            PayloadJson: JsonSerializer.Serialize(@event, @event.GetType()),
            PayloadIsEncrypted: false,
            SubjectKeyId: null,
            CorrelationId: null,
            CausationId: null,
            ActorUserId: null,
            ActorExternalUserId: null,
            ActorProvider: null,
            MetadataJson: "{}",
            OccurredAt: @event.OccurredAt.UtcDateTime,
            RecordedAt: @event.OccurredAt.UtcDateTime
        );
        Result applied = await new TwitchChannelEventLogProjection(db).ApplyAsync(record);
        if (applied.IsFailure)
            throw new InvalidOperationException(applied.ErrorMessage);
    }

    /// <summary>The alert handler that logs the event (hype train, poll, prediction, ad break).</summary>
    public static async Task Alert<TEvent>(
        IApplicationDbContext db,
        TEvent @event,
        Func<
            IServiceScopeFactory,
            IPipelineEngine,
            ILoggerFactory,
            IEventHandler<TEvent>
        > createHandler
    )
        where TEvent : class, IDomainEvent
    {
        await using ServiceProvider services = new ServiceCollection()
            .AddSingleton(db)
            .AddSingleton(Substitute.For<IEventResponseExecutor>())
            .BuildServiceProvider();
        IEventHandler<TEvent> handler = createHandler(
            services.GetRequiredService<IServiceScopeFactory>(),
            Substitute.For<IPipelineEngine>(),
            NullLoggerFactory.Instance
        );
        await handler.HandleAsync(@event);
    }
}
