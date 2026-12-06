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
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Time.Testing;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.EventStore;
using NomNomzBot.Application.Quotes.Dtos;
using NomNomzBot.Domain.Quotes.Entities;
using NomNomzBot.Domain.Quotes.Events;
using NomNomzBot.Infrastructure.EventStore;
using NomNomzBot.Infrastructure.Quotes;
using NomNomzBot.Infrastructure.Tests.Identity;

namespace NomNomzBot.Infrastructure.Tests.Quotes;

/// <summary>
/// Behavior tests for the quote library. Each proves a consequence of an action — the row that lands, the
/// number assigned, the never-reused invariant, the event emitted — not merely that a call returned non-null.
/// Runs on real SQLite so the unique <c>(BroadcasterId, Number)</c> constraint and the add-under-transaction
/// path are genuinely exercised.
/// </summary>
public sealed class QuoteServiceTests
{
    private static readonly FakeTimeProvider Clock = new(new(2026, 6, 20, 12, 0, 0, TimeSpan.Zero));

    private static QuoteService NewService(QuoteTestDbContext db, RecordingEventBus bus)
    {
        QuoteTestUnitOfWork uow = new(db);
        TenantSequenceAllocator allocator = new(db);
        return new(db, allocator, uow, bus, Clock);
    }

    private static async Task<Guid> SeedChannelAsync(QuoteSqliteTestDatabase database)
    {
        Guid channelId = Guid.CreateVersion7();
        await using QuoteTestDbContext db = database.NewContext();
        db.Channels.Add(
            new()
            {
                Id = channelId,
                OwnerUserId = Guid.CreateVersion7(),
                TwitchChannelId = "12345",
                Name = "teststreamer",
                NameNormalized = "teststreamer",
            }
        );
        await db.SaveChangesAsync();
        return channelId;
    }

    /// <summary>
    /// The number allocation and the row insert share one transaction, and that transaction now runs
    /// through the provider's execution strategy — where the operation returns a FAILED Result instead
    /// of throwing. Without the commit guard the attempt would commit anyway, leaving the allocator's
    /// bumped sequence (a burnt quote number) behind and publishing nothing to explain the gap.
    /// </summary>
    [Fact]
    public async Task AddAsync_WhenTheNumberCannotBeAllocated_persists_nothing_and_publishes_nothing()
    {
        using QuoteSqliteTestDatabase database = QuoteSqliteTestDatabase.Open();
        Guid channel = await SeedChannelAsync(database);
        RecordingEventBus bus = new();

        Result<QuoteDto> failed;
        await using (QuoteTestDbContext db = database.NewContext())
        {
            QuoteTestUnitOfWork uow = new(db);
            QuoteService service = new(db, new FailingSequenceAllocator(), uow, bus, Clock);
            failed = await service.AddAsync(
                channel,
                new("a quote that never lands", null, null, null, Guid.CreateVersion7())
            );
        }

        failed.IsFailure.Should().BeTrue();
        failed.ErrorCode.Should().Be("SEQUENCE_UNAVAILABLE");

        await using QuoteTestDbContext reader = database.NewContext();
        reader.Quotes.Should().BeEmpty("a failed allocation must leave no quote row behind");
        bus.Published.OfType<QuoteAddedEvent>()
            .Should()
            .BeEmpty("nothing was added, so nothing may be announced");
    }

    /// <summary>Refuses every allocation — the one failure mode AddAsync reports as a Result rather
    /// than an exception, which is exactly the case a plain commit would have swallowed.</summary>
    private sealed class FailingSequenceAllocator : ITenantSequenceAllocator
    {
        public Task<Result<long>> NextAsync(
            Guid broadcasterId,
            string sequenceName,
            CancellationToken cancellationToken = default
        ) =>
            Task.FromResult(
                Result.Failure<long>("The sequence is unavailable.", "SEQUENCE_UNAVAILABLE")
            );

        public Task<Result<long>> NextBlockAsync(
            Guid broadcasterId,
            string sequenceName,
            int count,
            CancellationToken cancellationToken = default
        ) =>
            Task.FromResult(
                Result.Failure<long>("The sequence is unavailable.", "SEQUENCE_UNAVAILABLE")
            );
    }

    [Fact]
    public async Task AddAsync_AssignsNumberOne_PersistsFullShape_AndPublishesEvent()
    {
        using QuoteSqliteTestDatabase database = QuoteSqliteTestDatabase.Open();
        Guid channel = await SeedChannelAsync(database);
        Guid author = Guid.CreateVersion7();
        RecordingEventBus bus = new();

        QuoteDto created;
        await using (QuoteTestDbContext db = database.NewContext())
        {
            QuoteService service = NewService(db, bus);
            Result<QuoteDto> result = await service.AddAsync(
                channel,
                new("blame the lag", "Stoney_Eagle", "Just Chatting", null, author)
            );

            result.IsSuccess.Should().BeTrue(result.ErrorMessage);
            created = result.Value;
        }

        // The first quote on a channel is #1.
        created.Number.Should().Be(1);

        // The persisted row carries the full shape, not just an id.
        await using (QuoteTestDbContext db = database.NewContext())
        {
            Quote stored = await db.Quotes.SingleAsync(q => q.BroadcasterId == channel);
            stored.Id.Should().Be(created.Id);
            stored.Number.Should().Be(1);
            stored.Text.Should().Be("blame the lag");
            stored.QuotedDisplayName.Should().Be("Stoney_Eagle");
            stored.ContextGame.Should().Be("Just Chatting");
            stored.CreatedByUserId.Should().Be(author);
            // QuotedAt defaults to creation time when not supplied (schema G.5).
            stored.QuotedAt.Should().Be(Clock.GetUtcNow().UtcDateTime);
        }

        // The QuoteAddedEvent fired carrying the assigned number + author + tenant.
        QuoteAddedEvent published = bus.Published.OfType<QuoteAddedEvent>().Single();
        published.QuoteId.Should().Be(created.Id);
        published.Number.Should().Be(1);
        published.CreatedByUserId.Should().Be(author);
        published.BroadcasterId.Should().Be(channel);
    }

    [Fact]
    public async Task AddAsync_AllocatesSequentialNumbers_PerChannel()
    {
        using QuoteSqliteTestDatabase database = QuoteSqliteTestDatabase.Open();
        Guid channel = await SeedChannelAsync(database);
        RecordingEventBus bus = new();

        List<int> numbers = [];
        await using (QuoteTestDbContext db = database.NewContext())
        {
            QuoteService service = NewService(db, bus);
            foreach (string text in new[] { "one", "two", "three" })
            {
                Result<QuoteDto> result = await service.AddAsync(
                    channel,
                    new(text, null, null, null, null)
                );
                result.IsSuccess.Should().BeTrue(result.ErrorMessage);
                numbers.Add(result.Value.Number);
            }
        }

        numbers.Should().Equal([1, 2, 3], "numbers are per-channel monotonic starting at 1 (D1)");
    }

    [Fact]
    public async Task DeleteThenAdd_NeverReusesADeletedNumber()
    {
        using QuoteSqliteTestDatabase database = QuoteSqliteTestDatabase.Open();
        Guid channel = await SeedChannelAsync(database);
        RecordingEventBus bus = new();

        await using (QuoteTestDbContext db = database.NewContext())
        {
            QuoteService service = NewService(db, bus);
            await service.AddAsync(channel, new("one", null, null, null, null));
            await service.AddAsync(channel, new("two", null, null, null, null));
            await service.AddAsync(channel, new("three", null, null, null, null));
        }

        // Delete #2 (soft-delete; the row + its number are retained).
        await using (QuoteTestDbContext db = database.NewContext())
        {
            QuoteService service = NewService(db, bus);
            Result deleted = await service.DeleteAsync(channel, 2);
            deleted.IsSuccess.Should().BeTrue(deleted.ErrorMessage);
        }

        int newNumber;
        await using (QuoteTestDbContext db = database.NewContext())
        {
            QuoteService service = NewService(db, bus);
            Result<QuoteDto> added = await service.AddAsync(
                channel,
                new("four", null, null, null, null)
            );
            added.IsSuccess.Should().BeTrue(added.ErrorMessage);
            newNumber = added.Value.Number;
        }

        // The next quote is #4, NOT a reused #2 — the deleted number is gone forever (D1).
        newNumber.Should().Be(4);

        await using (QuoteTestDbContext db = database.NewContext())
        {
            // #2 is not retrievable (soft-deleted) and was never handed back out.
            QuoteService service = NewService(db, bus);
            Result<QuoteDto> gone = await service.GetAsync(channel, 2);
            gone.IsFailure.Should().BeTrue();
            gone.ErrorCode.Should().Be("NOT_FOUND");
        }
    }

    [Fact]
    public async Task GetRandomAsync_ReturnsOnlyNonDeletedQuotes()
    {
        using QuoteSqliteTestDatabase database = QuoteSqliteTestDatabase.Open();
        Guid channel = await SeedChannelAsync(database);
        RecordingEventBus bus = new();

        await using (QuoteTestDbContext db = database.NewContext())
        {
            QuoteService service = NewService(db, bus);
            await service.AddAsync(channel, new("keep", null, null, null, null));
            await service.AddAsync(channel, new("delete", null, null, null, null));
            await service.DeleteAsync(channel, 2);
        }

        // 25 draws should only ever surface the surviving quote — the deleted one is excluded by the filter.
        await using QuoteTestDbContext readDb = database.NewContext();
        QuoteService reader = NewService(readDb, bus);
        for (int i = 0; i < 25; i++)
        {
            Result<QuoteDto> result = await reader.GetRandomAsync(channel);
            result.IsSuccess.Should().BeTrue(result.ErrorMessage);
            result.Value.Number.Should().Be(1);
            result.Value.Text.Should().Be("keep");
        }
    }

    [Fact]
    public async Task GetRandomAsync_FailsQuotesEmpty_OnEmptyChannel()
    {
        using QuoteSqliteTestDatabase database = QuoteSqliteTestDatabase.Open();
        Guid channel = await SeedChannelAsync(database);
        RecordingEventBus bus = new();

        await using QuoteTestDbContext db = database.NewContext();
        QuoteService service = NewService(db, bus);

        Result<QuoteDto> result = await service.GetRandomAsync(channel);

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be("QUOTES_EMPTY");
    }

    [Fact]
    public async Task EditAsync_ChangesTextAndAttribution_ButNotTheNumber()
    {
        using QuoteSqliteTestDatabase database = QuoteSqliteTestDatabase.Open();
        Guid channel = await SeedChannelAsync(database);
        RecordingEventBus bus = new();

        await using (QuoteTestDbContext db = database.NewContext())
        {
            QuoteService service = NewService(db, bus);
            await service.AddAsync(channel, new("original", "Alice", "Game A", null, null));
        }

        await using (QuoteTestDbContext db = database.NewContext())
        {
            QuoteService service = NewService(db, bus);
            Result<QuoteDto> edited = await service.EditAsync(
                channel,
                1,
                new("edited", "Bob", "Game B")
            );
            edited.IsSuccess.Should().BeTrue(edited.ErrorMessage);
            edited.Value.Number.Should().Be(1, "the number is immutable across an edit");
        }

        await using (QuoteTestDbContext db = database.NewContext())
        {
            Quote stored = await db.Quotes.SingleAsync(q => q.BroadcasterId == channel);
            stored.Number.Should().Be(1);
            stored.Text.Should().Be("edited");
            stored.QuotedDisplayName.Should().Be("Bob");
            stored.ContextGame.Should().Be("Game B");
        }
    }

    [Fact]
    public async Task EditAsync_WithAQuotedAt_ChangesWhenItWasSaid_AndWithoutOneKeepsIt()
    {
        using QuoteSqliteTestDatabase database = QuoteSqliteTestDatabase.Open();
        Guid channel = await SeedChannelAsync(database);
        RecordingEventBus bus = new();
        DateTime original = new(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc);
        DateTime corrected = new(2025, 12, 24, 20, 0, 0, DateTimeKind.Utc);

        await using (QuoteTestDbContext db = database.NewContext())
        {
            QuoteService service = NewService(db, bus);
            await service.AddAsync(channel, new("said once", "Alice", null, original, null));
            Result<QuoteDto> moved = await service.EditAsync(
                channel,
                1,
                new("said once", "Alice", null, corrected)
            );
            moved.Value.QuotedAt.Should().Be(corrected);
        }

        await using (QuoteTestDbContext db = database.NewContext())
        {
            QuoteService service = NewService(db, bus);
            await service.EditAsync(channel, 1, new("said twice", "Alice", null));
            Quote stored = await db.Quotes.SingleAsync(q => q.BroadcasterId == channel);
            stored.Text.Should().Be("said twice");
            stored.QuotedAt.Should().Be(corrected, "an edit without a date keeps the saved one");
        }
    }

    [Fact]
    public async Task ListAsync_FiltersByTerm_OverTextAndAttribution()
    {
        using QuoteSqliteTestDatabase database = QuoteSqliteTestDatabase.Open();
        Guid channel = await SeedChannelAsync(database);
        RecordingEventBus bus = new();

        await using (QuoteTestDbContext db = database.NewContext())
        {
            QuoteService service = NewService(db, bus);
            await service.AddAsync(
                channel,
                new("the lag is real", "Stoney_Eagle", null, null, null)
            );
            await service.AddAsync(channel, new("gg well played", "OtherUser", null, null, null));
        }

        await using QuoteTestDbContext readDb = database.NewContext();
        QuoteService reader = NewService(readDb, bus);

        // Term matches the body of #1 only.
        Result<PagedList<QuoteDto>> byText = await reader.ListAsync(
            channel,
            new("lag"),
            new(1, 25)
        );
        byText.IsSuccess.Should().BeTrue();
        byText.Value.Items.Should().ContainSingle().Which.Number.Should().Be(1);

        // Term matches the attribution of #2 only.
        Result<PagedList<QuoteDto>> byName = await reader.ListAsync(
            channel,
            new("OtherUser"),
            new(1, 25)
        );
        byName.IsSuccess.Should().BeTrue();
        byName.Value.Items.Should().ContainSingle().Which.Number.Should().Be(2);
    }

    [Theory]
    [InlineData(null, null, new[] { 4, 3, 2, 1 })]
    [InlineData("created", "asc", new[] { 1, 2, 3, 4 })]
    [InlineData("created", "desc", new[] { 4, 3, 2, 1 })]
    [InlineData("name", null, new[] { 2, 1, 4, 3 })]
    [InlineData("name", "desc", new[] { 4, 1, 2, 3 })]
    public async Task ListAsync_orders_by_the_requested_key_and_direction(
        string? sort,
        string? order,
        int[] expectedNumbers
    )
    {
        using QuoteSqliteTestDatabase database = QuoteSqliteTestDatabase.Open();
        Guid channel = await SeedChannelAsync(database);
        await using QuoteTestDbContext db = database.NewContext();
        QuoteService service = NewService(db, new RecordingEventBus());
        await service.AddAsync(channel, new("one", "Bravo", null, null, null));
        await service.AddAsync(channel, new("two", "alice", null, null, null));
        await service.AddAsync(channel, new("three", null, null, null, null));
        await service.AddAsync(channel, new("four", "Charlie", null, null, null));

        Result<PagedList<QuoteDto>> listed = await service.ListAsync(
            channel,
            new(null),
            new(1, 25, sort, order)
        );

        listed.IsSuccess.Should().BeTrue(listed.ErrorMessage);
        listed.Value.Items.Select(q => q.Number).Should().Equal(expectedNumbers);
    }

    [Fact]
    public async Task ListAsync_rejects_an_unknown_sort_key_and_names_the_allowed_keys()
    {
        using QuoteSqliteTestDatabase database = QuoteSqliteTestDatabase.Open();
        Guid channel = await SeedChannelAsync(database);
        await using QuoteTestDbContext db = database.NewContext();

        Result<PagedList<QuoteDto>> listed = await NewService(db, new RecordingEventBus())
            .ListAsync(channel, new(null), new(1, 25, "bogus"));

        listed.ErrorCode.Should().Be("VALIDATION_FAILED");
        listed.ErrorMessage.Should().Contain("created").And.Contain("name");
    }

    [Fact]
    public async Task Quotes_AreScopedPerChannel()
    {
        using QuoteSqliteTestDatabase database = QuoteSqliteTestDatabase.Open();
        Guid channelA = await SeedChannelAsync(database);
        Guid channelB = await SeedChannelAsync(database);
        RecordingEventBus bus = new();

        await using (QuoteTestDbContext db = database.NewContext())
        {
            QuoteService service = NewService(db, bus);
            await service.AddAsync(channelA, new("a-one", null, null, null, null));
            await service.AddAsync(channelB, new("b-one", null, null, null, null));
        }

        await using QuoteTestDbContext readDb = database.NewContext();
        QuoteService reader = NewService(readDb, bus);

        // Each channel restarts numbering at #1 and only sees its own quote.
        Result<QuoteDto> a = await reader.GetAsync(channelA, 1);
        Result<QuoteDto> b = await reader.GetAsync(channelB, 1);
        a.Value.Text.Should().Be("a-one");
        b.Value.Text.Should().Be("b-one");

        Result<PagedList<QuoteDto>> listA = await reader.ListAsync(channelA, new(null), new(1, 25));
        listA.Value.Items.Should().ContainSingle().Which.Text.Should().Be("a-one");
    }

    // ── UserId resolution (owner punch list 2026-09-08 §3 — quotes gain a real per-user FK) ──────

    private static async Task<Guid> SeedChatterAsync(
        QuoteSqliteTestDatabase database,
        Guid channelId,
        string username,
        string displayName
    )
    {
        Guid userId = Guid.CreateVersion7();
        string twitchId = Guid.CreateVersion7().ToString("N")[..12];
        await using QuoteTestDbContext db = database.NewContext();
        db.Users.Add(
            new()
            {
                Id = userId,
                TwitchUserId = twitchId,
                Username = username,
                UsernameNormalized = username.ToLowerInvariant(),
                DisplayName = displayName,
            }
        );
        db.ChatMessages.Add(
            new()
            {
                Id = Guid.CreateVersion7().ToString(),
                BroadcasterId = channelId,
                UserId = twitchId,
                Username = username,
                DisplayName = displayName,
                UserType = "viewer",
                Message = "hello chat",
            }
        );
        await db.SaveChangesAsync();
        return userId;
    }

    /// <summary>
    /// A quote added with a QuotedDisplayName matching a real chatter of THIS channel gets a resolved
    /// UserId — the FK the owner punch list added, set going forward at add time.
    /// </summary>
    [Fact]
    public async Task AddAsync_ResolvesUserId_WhenQuotedDisplayNameMatchesAKnownChatter()
    {
        using QuoteSqliteTestDatabase database = QuoteSqliteTestDatabase.Open();
        Guid channel = await SeedChannelAsync(database);
        Guid stoneyId = await SeedChatterAsync(database, channel, "stoney_eagle", "Stoney_Eagle");
        RecordingEventBus bus = new();

        Result<QuoteDto> created;
        await using (QuoteTestDbContext db = database.NewContext())
        {
            QuoteService service = NewService(db, bus);
            created = await service.AddAsync(
                channel,
                new("blame the lag", "Stoney_Eagle", null, null, null)
            );
        }

        created.IsSuccess.Should().BeTrue(created.ErrorMessage);
        created
            .Value.UserId.Should()
            .Be(stoneyId, "the display name resolved to a real channel chatter");

        await using QuoteTestDbContext reader = database.NewContext();
        Quote stored = await reader.Quotes.SingleAsync(q => q.BroadcasterId == channel);
        stored
            .UserId.Should()
            .Be(stoneyId, "the FK must actually be persisted, not just returned in the DTO");
    }

    /// <summary>
    /// A QuotedDisplayName with no matching chatter in THIS channel — including a same-named user who only
    /// ever chatted in a DIFFERENT channel — leaves UserId null rather than guessing.
    /// </summary>
    [Fact]
    public async Task AddAsync_LeavesUserIdNull_WhenTheDisplayNameMatchesNoChatterOfThisChannel()
    {
        using QuoteSqliteTestDatabase database = QuoteSqliteTestDatabase.Open();
        Guid channelA = await SeedChannelAsync(database);
        Guid channelB = await SeedChannelAsync(database);
        // "Alice" only ever chatted in channel B.
        await SeedChatterAsync(database, channelB, "alice", "Alice");
        RecordingEventBus bus = new();

        Result<QuoteDto> created;
        await using (QuoteTestDbContext db = database.NewContext())
        {
            QuoteService service = NewService(db, bus);
            created = await service.AddAsync(
                channelA,
                new("said by a stranger", "Alice", null, null, null)
            );
        }

        created.IsSuccess.Should().BeTrue(created.ErrorMessage);
        created
            .Value.UserId.Should()
            .BeNull(
                "Alice never chatted in channel A — a same-named stranger elsewhere must never be guessed"
            );
    }

    /// <summary>A quote with no QuotedDisplayName at all has nothing to resolve — UserId stays null.</summary>
    [Fact]
    public async Task AddAsync_LeavesUserIdNull_WhenNoQuotedDisplayNameWasGiven()
    {
        using QuoteSqliteTestDatabase database = QuoteSqliteTestDatabase.Open();
        Guid channel = await SeedChannelAsync(database);
        RecordingEventBus bus = new();

        Result<QuoteDto> created;
        await using (QuoteTestDbContext db = database.NewContext())
        {
            QuoteService service = NewService(db, bus);
            created = await service.AddAsync(
                channel,
                new("anonymous wisdom", null, null, null, null)
            );
        }

        created.IsSuccess.Should().BeTrue(created.ErrorMessage);
        created.Value.UserId.Should().BeNull();
    }

    /// <summary><c>ListByUserAsync</c> pages only the quotes actually resolved-attributed to that person.</summary>
    [Fact]
    public async Task ListByUserAsync_ReturnsOnlyQuotesResolvedToThatPerson()
    {
        using QuoteSqliteTestDatabase database = QuoteSqliteTestDatabase.Open();
        Guid channel = await SeedChannelAsync(database);
        Guid stoneyId = await SeedChatterAsync(database, channel, "stoney_eagle", "Stoney_Eagle");
        RecordingEventBus bus = new();

        await using (QuoteTestDbContext db = database.NewContext())
        {
            QuoteService service = NewService(db, bus);
            await service.AddAsync(channel, new("by stoney one", "Stoney_Eagle", null, null, null));
            await service.AddAsync(channel, new("by stoney two", "Stoney_Eagle", null, null, null));
            await service.AddAsync(channel, new("attributed to nobody", null, null, null, null));
        }

        await using QuoteTestDbContext reader = database.NewContext();
        QuoteService readerService = NewService(reader, bus);
        Result<PagedList<QuoteDto>> byUser = await readerService.ListByUserAsync(
            channel,
            stoneyId,
            new(1, 25)
        );

        byUser.IsSuccess.Should().BeTrue(byUser.ErrorMessage);
        byUser.Value.TotalCount.Should().Be(2);
        byUser
            .Value.Items.Should()
            .OnlyContain(q => q.UserId == stoneyId)
            .And.Contain(q => q.Text == "by stoney one")
            .And.Contain(q => q.Text == "by stoney two");
    }

    /// <summary>
    /// Old quotes were credited by free-text name and never got a UserId. The profile list still finds them
    /// by the viewer's name (case-insensitive, leading "@" ignored) and never shows another person's.
    /// </summary>
    [Fact]
    public async Task ListByUserAsync_AlsoFindsUnlinkedQuotesCreditedByTheViewersName()
    {
        using QuoteSqliteTestDatabase database = QuoteSqliteTestDatabase.Open();
        Guid channel = await SeedChannelAsync(database);
        Guid aliceId = await SeedChatterAsync(database, channel, "alice", "Alice");
        await using (QuoteTestDbContext seed = database.NewContext())
        {
            seed.Quotes.AddRange(
                NamedQuote(channel, 1, "ALICE"),
                NamedQuote(channel, 2, "@alice"),
                NamedQuote(channel, 3, "bob")
            );
            await seed.SaveChangesAsync();
        }

        await using QuoteTestDbContext reader = database.NewContext();
        Result<PagedList<QuoteDto>> byUser = await NewService(reader, new RecordingEventBus())
            .ListByUserAsync(channel, aliceId, new(1, 25));

        byUser.IsSuccess.Should().BeTrue(byUser.ErrorMessage);
        byUser.Value.TotalCount.Should().Be(2);
        byUser.Value.Items.Select(q => q.Number).Should().BeEquivalentTo([2, 1]);
    }

    /// <summary>Fixing the credited name on an edit links the quote to that chatter.</summary>
    [Fact]
    public async Task EditAsync_ResolvesUserId_WhenTheNewNameMatchesAKnownChatter()
    {
        using QuoteSqliteTestDatabase database = QuoteSqliteTestDatabase.Open();
        Guid channel = await SeedChannelAsync(database);
        Guid aliceId = await SeedChatterAsync(database, channel, "alice", "Alice");
        await using (QuoteTestDbContext seed = database.NewContext())
        {
            seed.Quotes.Add(NamedQuote(channel, 1, "someone"));
            await seed.SaveChangesAsync();
        }

        await using (QuoteTestDbContext db = database.NewContext())
        {
            Result<QuoteDto> edited = await NewService(db, new RecordingEventBus())
                .EditAsync(channel, 1, new("quote 1", "alice", null));
            edited.IsSuccess.Should().BeTrue(edited.ErrorMessage);
            edited.Value.UserId.Should().Be(aliceId);
        }

        await using QuoteTestDbContext reader = database.NewContext();
        (await reader.Quotes.SingleAsync()).UserId.Should().Be(aliceId);
    }

    private static Quote NamedQuote(Guid channel, int number, string credited) =>
        new()
        {
            Id = Guid.CreateVersion7(),
            BroadcasterId = channel,
            Number = number,
            Text = "quote " + number,
            QuotedDisplayName = credited,
            QuotedAt = Clock.GetUtcNow().UtcDateTime,
        };
}
