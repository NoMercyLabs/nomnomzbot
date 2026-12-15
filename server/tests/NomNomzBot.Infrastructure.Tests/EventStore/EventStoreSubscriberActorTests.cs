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

using FluentAssertions;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.EventStore;
using NomNomzBot.Domain.Platform;
using NomNomzBot.Infrastructure.EventStore;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.EventStore;

/// <summary>
/// Both capture paths carry the acting user: the saved path in the journal request, and the live-only path in
/// the unsaved record the post-commit hooks read.
/// </summary>
public sealed class EventStoreSubscriberActorTests
{
    private static readonly Guid Person = Guid.Parse("0192a000-0000-7000-8000-000000000e01");

    private sealed class ActedEvent : DomainEventBase, IActorAttributedEvent, ILiveOnlyEvent
    {
        public bool IsLiveOnly { get; init; }
    }

    private static EventStoreSubscriber NewSubscriber(IEventJournal journal)
    {
        IEventUpcasterRegistry upcasters = Substitute.For<IEventUpcasterRegistry>();
        upcasters.CurrentVersion(Arg.Any<string>()).Returns(1);
        return new(journal, upcasters);
    }

    [Fact]
    public async Task Saved_path_puts_the_actor_user_on_the_journal_request()
    {
        IEventJournal journal = Substitute.For<IEventJournal>();
        AppendEventRequest? captured = null;
        journal
            .AppendAsync(
                Arg.Do<AppendEventRequest>(r => captured = r),
                Arg.Any<CancellationToken>()
            )
            .Returns(Task.FromResult(Result.Failure<EventRecord>("not under test", "test")));

        await NewSubscriber(journal)
            .CaptureAsync(
                new ActedEvent { BroadcasterId = Guid.NewGuid() },
                JournalActor.Person(Person)
            );

        captured.Should().NotBeNull();
        captured!.ActorUserId.Should().Be(Person);
    }

    [Fact]
    public async Task Live_only_path_returns_a_record_that_carries_the_actor_user()
    {
        IEventJournal journal = Substitute.For<IEventJournal>();

        Result<EventRecord> result = await NewSubscriber(journal)
            .CaptureAsync(
                new ActedEvent { BroadcasterId = Guid.NewGuid(), IsLiveOnly = true },
                JournalActor.Person(Person)
            );

        result.IsSuccess.Should().BeTrue();
        result.Value!.ActorUserId.Should().Be(Person);
        await journal
            .DidNotReceive()
            .AppendAsync(Arg.Any<AppendEventRequest>(), Arg.Any<CancellationToken>());
    }
}
