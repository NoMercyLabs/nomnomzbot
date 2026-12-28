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
using Microsoft.Extensions.DependencyInjection;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Quotes.Services;
using NomNomzBot.Domain.Quotes.Entities;
using NomNomzBot.Infrastructure.Quotes;
using NomNomzBot.Infrastructure.Quotes.PipelineActions;
using NomNomzBot.Infrastructure.Tests.Economy;

namespace NomNomzBot.Infrastructure.Tests.Quotes;

/// <summary>The steps that add, change and delete a quote, on the real quote service and database.</summary>
public sealed class QuoteStepsTests : IDisposable
{
    private static readonly Guid Adder = Guid.Parse("0192a000-0000-7000-8000-0000000000b1");

    private readonly MoneyHistoryFixture _fixture = new(services =>
        services.AddScoped<IQuoteService, QuoteService>()
    );

    public QuoteStepsTests() => _fixture.AddChannel();

    public void Dispose() => _fixture.Dispose();

    [Fact]
    public async Task Adding_twice_for_one_message_saves_one_quote()
    {
        ActionResult first = await RunAsync<AddQuoteAction>("message-1", ("quote_text", "Onward"));
        ActionResult repeat = await RunAsync<AddQuoteAction>("message-1", ("quote_text", "Onward"));

        first.Succeeded.Should().BeTrue(first.ErrorMessage);
        repeat.ErrorCode.Should().Be("ALREADY_RECORDED");
        Saved().Should().ContainSingle().Which.Text.Should().Be("Onward");
    }

    [Fact]
    public async Task An_edit_keeps_the_part_that_was_left_empty()
    {
        await RunAsync<AddQuoteAction>(
            "message-1",
            ("quote_text", "Onward"),
            ("quoted_person", "Ada")
        );

        ActionResult edited = await RunAsync<EditQuoteAction>(
            "message-2",
            ("number", "#1"),
            ("quote_text", "Upward")
        );

        edited.Succeeded.Should().BeTrue(edited.ErrorMessage);
        Quote quote = Saved().Single();
        quote.Text.Should().Be("Upward");
        quote.QuotedDisplayName.Should().Be("Ada");
    }

    [Fact]
    public async Task A_delete_removes_only_the_quote_with_that_number()
    {
        await RunAsync<AddQuoteAction>("message-1", ("quote_text", "First"));
        await RunAsync<AddQuoteAction>("message-2", ("quote_text", "Second"));

        ActionResult deleted = await RunAsync<DeleteQuoteAction>("message-3", ("number", "1"));
        ActionResult repeat = await RunAsync<DeleteQuoteAction>("message-3", ("number", "1"));

        deleted.Succeeded.Should().BeTrue(deleted.ErrorMessage);
        repeat.ErrorCode.Should().Be("NOT_FOUND");
        Saved().Should().ContainSingle().Which.Number.Should().Be(2);
    }

    private List<Quote> Saved() => [.. _fixture.Db.Quotes.AsNoTracking()];

    // Each call is a new run in a new scope, as when the same trigger is delivered again.
    private async Task<ActionResult> RunAsync<TAction>(
        string messageId,
        params (string Key, string Value)[] parameters
    )
        where TAction : ICommandAction
    {
        using IServiceScope scope = _fixture.Services.CreateScope();
        TAction action = ActivatorUtilities.CreateInstance<TAction>(scope.ServiceProvider);
        PipelineExecutionContext run = new()
        {
            BroadcasterId = MoneyHistoryFixture.Channel,
            TriggeredByUserId = Adder.ToString(),
            TriggeredByDisplayName = "Adder",
            MessageId = messageId,
            RawMessage = "!step",
        };

        return await action.ExecuteAsync(
            run,
            new()
            {
                Type = action.ActionType,
                Parameters = parameters.ToDictionary(
                    parameter => parameter.Key,
                    parameter => JsonSerializer.SerializeToElement(parameter.Value)
                ),
            }
        );
    }
}
