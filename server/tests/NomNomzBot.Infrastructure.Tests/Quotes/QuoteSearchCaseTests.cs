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
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.EventStore;
using NomNomzBot.Application.Quotes.Dtos;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Domain.Quotes.Entities;
using NomNomzBot.Infrastructure.Quotes;
using NomNomzBot.Infrastructure.Tests.Platform.Persistence;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Quotes;

/// <summary>A quote is found however the search term is cased, on every store the bot ships on.</summary>
public sealed class QuoteSearchCaseTests
{
    [Theory]
    [MemberData(nameof(RealSchemaStore.Providers), MemberType = typeof(RealSchemaStore))]
    public async Task A_term_in_another_case_finds_the_quote(string provider)
    {
        await using RealSchemaStore store = await RealSchemaStore.OpenAsync(provider);
        User owner = new()
        {
            TwitchUserId = "tw-quotes",
            Username = "quotes",
            UsernameNormalized = "quotes",
            DisplayName = "quotes",
        };
        Channel channel = new()
        {
            OwnerUserId = owner.Id,
            Provider = AuthEnums.Platform.Twitch,
            ExternalChannelId = "tw-quotes",
            TwitchChannelId = "tw-quotes",
            Name = "quotes",
            NameNormalized = "quotes",
            Enabled = true,
            IsOnboarded = true,
        };
        store.Db.Users.Add(owner);
        store.Db.Channels.Add(channel);
        store.Db.Quotes.Add(
            new Quote
            {
                Id = Guid.CreateVersion7(),
                BroadcasterId = channel.Id,
                Number = 1,
                Text = "Closer than expected",
            }
        );
        await store.Db.SaveChangesAsync();
        QuoteService service = new(
            store.Db,
            Substitute.For<ITenantSequenceAllocator>(),
            Substitute.For<IUnitOfWork>(),
            Substitute.For<IEventBus>(),
            TimeProvider.System
        );

        Result<PagedList<QuoteDto>> found = await service.ListAsync(
            channel.Id,
            new QuoteSearch("CLOSER"),
            new PaginationParams()
        );

        found.Value.Items.Should().ContainSingle(quote => quote.Text == "Closer than expected");
    }
}
