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
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Application.Quotes.Dtos;
using NomNomzBot.Domain.Platform.Events;
using NomNomzBot.Domain.Quotes.Entities;
using NomNomzBot.Domain.Quotes.Events;
using NomNomzBot.Infrastructure.EventStore;
using NomNomzBot.Infrastructure.Platform.Persistence;
using NomNomzBot.Infrastructure.Quotes;
using NomNomzBot.Infrastructure.Quotes.Builtins;
using NomNomzBot.Infrastructure.Quotes.PipelineActions;
using NomNomzBot.Infrastructure.Tests.Identity;
using NomNomzBot.Infrastructure.Tests.Platform;
using NSubstitute;
using ActionDefinition = NomNomzBot.Application.Abstractions.Pipeline.ActionDefinition;

namespace NomNomzBot.Infrastructure.Tests.Quotes;

/// <summary>
/// A streamer has one quote library. The YouTube chat reads and changes the quotes of the main channel, answers
/// in its own chat, and never sees those of another streamer.
/// </summary>
public sealed class LinkedChannelQuotesTests : IDisposable
{
    private static readonly Guid Adder = Guid.Parse("0199c000-0000-7000-8000-0000000000d1");

    private readonly LinkedChannelsDatabase _database = new();
    private readonly RecordingEventBus _events = new();

    public void Dispose() => _database.Dispose();

    [Fact]
    public async Task A_quote_added_in_a_linked_chat_goes_into_the_main_library_with_its_next_number()
    {
        await SaveAsync(LinkedChannelsDatabase.Twitch, "first", "second");
        _events.Published.Clear();
        await using AppDbContext db = _database.NewRequestContext(LinkedChannelsDatabase.YouTube);
        QuoteBuiltin builtin = QuoteBuiltinTests.NewBuiltin(Quotes(db));

        Result<string> reply = await builtin.ExecuteAsync(
            QuoteBuiltinTests.Context(LinkedChannelsDatabase.YouTube, "add third")
        );

        reply.Value.Should().Be("Added #3: \"third\"");
        Quote added = (await SavedAsync()).Single(quote => quote.Text == "third");
        added.BroadcasterId.Should().Be(LinkedChannelsDatabase.Twitch);
        added.Number.Should().Be(3);
        _events
            .Published.OfType<QuoteAddedEvent>()
            .Should()
            .ContainSingle()
            .Which.BroadcasterId.Should()
            .Be(LinkedChannelsDatabase.Twitch);
        _events
            .Published.OfType<ChannelConfigChangedEvent>()
            .Should()
            .ContainSingle()
            .Which.BroadcasterId.Should()
            .Be(LinkedChannelsDatabase.Twitch);
    }

    [Fact]
    public async Task A_linked_chat_reads_the_quote_of_the_main_channel()
    {
        await SaveAsync(LinkedChannelsDatabase.UnlinkedYouTube, "of a stranger");
        await SaveAsync(LinkedChannelsDatabase.Twitch, "of the streamer");
        await using AppDbContext db = _database.NewRequestContext(LinkedChannelsDatabase.YouTube);
        QuoteBuiltin builtin = QuoteBuiltinTests.NewBuiltin(Quotes(db));

        Result<string> reply = await builtin.ExecuteAsync(
            QuoteBuiltinTests.Context(LinkedChannelsDatabase.YouTube, "1")
        );

        reply.Value.Should().Be("#1: \"of the streamer\"");
    }

    [Fact]
    public async Task The_quotes_of_a_stranger_never_show_in_a_linked_chat()
    {
        await SaveAsync(LinkedChannelsDatabase.UnlinkedYouTube, "of a stranger");
        await using AppDbContext db = _database.NewRequestContext(LinkedChannelsDatabase.YouTube);
        QuoteService quotes = Quotes(db);

        Result<string> reply = await QuoteBuiltinTests
            .NewBuiltin(quotes)
            .ExecuteAsync(QuoteBuiltinTests.Context(LinkedChannelsDatabase.YouTube, ""));
        Result<PagedList<QuoteDto>> listed = await quotes.ListAsync(
            LinkedChannelsDatabase.YouTube,
            new(null),
            new()
        );

        reply.Value.Should().Be("There are no quotes yet.");
        listed.Value.Items.Should().BeEmpty();
    }

    [Fact]
    public async Task The_add_step_of_a_linked_chat_saves_on_the_main_channel()
    {
        await SaveAsync(LinkedChannelsDatabase.Twitch, "first");
        await using AppDbContext db = _database.NewRequestContext(LinkedChannelsDatabase.YouTube);
        AddQuoteAction step = new(
            Quotes(db),
            Substitute.For<IUserService>(),
            db,
            TimeProvider.System
        );

        ActionResult added = await step.ExecuteAsync(
            InYouTubeChat(),
            Step("add_quote", ("quote_text", "second"))
        );

        added.Succeeded.Should().BeTrue(added.ErrorMessage);
        Quote quote = (await SavedAsync()).Single(saved => saved.Text == "second");
        quote.BroadcasterId.Should().Be(LinkedChannelsDatabase.Twitch);
        quote.Number.Should().Be(2);
        quote.CreatedByUserId.Should().Be(Adder);
    }

    [Fact]
    public async Task The_edit_step_of_a_linked_chat_changes_the_quote_of_the_main_channel()
    {
        await SaveAsync(LinkedChannelsDatabase.Twitch, "old words");
        await using AppDbContext db = _database.NewRequestContext(LinkedChannelsDatabase.YouTube);
        EditQuoteAction step = new(Quotes(db));

        ActionResult edited = await step.ExecuteAsync(
            InYouTubeChat(),
            Step("edit_quote", ("number", "1"), ("quote_text", "new words"))
        );

        edited.Succeeded.Should().BeTrue(edited.ErrorMessage);
        Quote quote = (await SavedAsync()).Single();
        quote.BroadcasterId.Should().Be(LinkedChannelsDatabase.Twitch);
        quote.Text.Should().Be("new words");
    }

    [Fact]
    public async Task The_delete_step_of_a_linked_chat_removes_the_quote_of_the_main_channel()
    {
        await SaveAsync(LinkedChannelsDatabase.Twitch, "first", "second");
        await SaveAsync(LinkedChannelsDatabase.UnlinkedYouTube, "of a stranger");
        await using AppDbContext db = _database.NewRequestContext(LinkedChannelsDatabase.YouTube);
        DeleteQuoteAction step = new(Quotes(db));

        ActionResult deleted = await step.ExecuteAsync(
            InYouTubeChat(),
            Step("delete_quote", ("number", "1"))
        );

        deleted.Succeeded.Should().BeTrue(deleted.ErrorMessage);
        (await SavedAsync())
            .Select(quote => quote.Text)
            .Should()
            .BeEquivalentTo("second", "of a stranger");
    }

    [Fact]
    public async Task The_post_step_sends_the_quote_of_the_main_channel_to_the_linked_chat()
    {
        await SaveAsync(LinkedChannelsDatabase.Twitch, "onward");
        await using AppDbContext db = _database.NewRequestContext(LinkedChannelsDatabase.YouTube);
        PostQuoteActionTests.RecordingChatProvider chat = new();
        PostQuoteAction step = new(Quotes(db), chat);

        ActionResult posted = await step.ExecuteAsync(
            InYouTubeChat(),
            Step("post_quote", ("number", "1"))
        );

        posted.Succeeded.Should().BeTrue(posted.ErrorMessage);
        chat.Sent.Should().Equal((LinkedChannelsDatabase.YouTube, "#1: \"onward\""));
    }

    [Fact]
    public async Task New_words_from_a_linked_chat_keep_the_person_found_in_the_main_chat()
    {
        Guid ada = Guid.CreateVersion7();
        await using (AppDbContext seed = _database.NewContext())
        {
            seed.Users.Add(
                new()
                {
                    Id = ada,
                    TwitchUserId = "1704",
                    Username = "ada",
                    UsernameNormalized = "ada",
                    DisplayName = "Ada",
                }
            );
            seed.ChatMessages.Add(
                new()
                {
                    Id = "message-ada",
                    BroadcasterId = LinkedChannelsDatabase.Twitch,
                    UserId = "1704",
                    Username = "ada",
                    DisplayName = "Ada",
                    UserType = "viewer",
                    Message = "hello",
                }
            );
            await seed.SaveChangesAsync();
        }
        await using (AppDbContext main = _database.NewRequestContext(LinkedChannelsDatabase.Twitch))
            await Quotes(main)
                .AddAsync(LinkedChannelsDatabase.Twitch, new("old words", "Ada", null, null, null));
        await using AppDbContext db = _database.NewRequestContext(LinkedChannelsDatabase.YouTube);
        QuoteBuiltin builtin = QuoteBuiltinTests.NewBuiltin(Quotes(db));

        await builtin.ExecuteAsync(
            QuoteBuiltinTests.Context(LinkedChannelsDatabase.YouTube, "edit 1 new words")
        );

        Quote quote = (await SavedAsync()).Single();
        quote.Text.Should().Be("new words");
        quote.QuotedDisplayName.Should().Be("Ada");
        quote.UserId.Should().Be(ada);
    }

    [Fact]
    public async Task A_viewer_page_of_a_linked_channel_lists_the_quotes_of_the_main_library()
    {
        Guid viewer = Guid.CreateVersion7();
        await using (AppDbContext seed = _database.NewContext())
        {
            seed.Users.Add(
                new()
                {
                    Id = viewer,
                    Username = "ada",
                    UsernameNormalized = "ada",
                    DisplayName = "Ada",
                }
            );
            await seed.SaveChangesAsync();
        }
        await using (AppDbContext main = _database.NewRequestContext(LinkedChannelsDatabase.Twitch))
            await Quotes(main)
                .AddAsync(LinkedChannelsDatabase.Twitch, new("onward", "Ada", null, null, null));
        await using AppDbContext db = _database.NewRequestContext(LinkedChannelsDatabase.YouTube);

        Result<PagedList<QuoteDto>> listed = await Quotes(db)
            .ListByUserAsync(LinkedChannelsDatabase.YouTube, viewer, new());

        listed.Value.Items.Select(quote => quote.Text).Should().Equal("onward");
    }

    private QuoteService Quotes(AppDbContext db) =>
        new(db, new TenantSequenceAllocator(db), new UnitOfWork(db), _events, TimeProvider.System);

    private async Task SaveAsync(Guid channel, params string[] texts)
    {
        await using AppDbContext db = _database.NewRequestContext(channel);
        foreach (string text in texts)
            await Quotes(db).AddAsync(channel, new(text, null, null, null, null));
    }

    private async Task<List<Quote>> SavedAsync()
    {
        await using AppDbContext db = _database.NewContext();
        return await db
            .Quotes.IgnoreQueryFilters()
            .Where(quote => quote.DeletedAt == null)
            .ToListAsync();
    }

    private static PipelineExecutionContext InYouTubeChat() =>
        new()
        {
            BroadcasterId = LinkedChannelsDatabase.YouTube,
            TriggeredByUserId = Adder.ToString(),
            TriggeredByDisplayName = "Adder",
            MessageId = "message-1",
            RawMessage = "!step",
        };

    private static ActionDefinition Step(
        string type,
        params (string Name, string Value)[] fields
    ) =>
        new()
        {
            Type = type,
            Parameters = fields.ToDictionary(
                field => field.Name,
                field => JsonSerializer.SerializeToElement(field.Value)
            ),
        };
}
