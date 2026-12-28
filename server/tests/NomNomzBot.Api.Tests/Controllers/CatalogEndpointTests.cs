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
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NomNomzBot.Api.Controllers.V1;
using NomNomzBot.Api.Extensions;
using NomNomzBot.Api.Models;
using NomNomzBot.Application.Abstractions.Auth;
using NomNomzBot.Application.Commands.Services;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Authorization;
using NomNomzBot.Application.DTOs.Economy;
using NomNomzBot.Application.Economy.Services;
using NomNomzBot.Domain.Economy.Entities;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Economy;
using NomNomzBot.Infrastructure.Platform.Security;
using NomNomzBot.Infrastructure.Tests.Economy;
using NSubstitute;

namespace NomNomzBot.Api.Tests.Controllers;

/// <summary>
/// The store endpoints with the real <see cref="CatalogService"/> and a real database behind the controller: a
/// role limit is enforced at its own level, and a PATCH body tells "clear this limit" from "not sent".
/// </summary>
public sealed class CatalogEndpointTests
{
    private static readonly Guid Channel = Guid.Parse("0192a000-0000-7000-8000-000000000c01");
    private static readonly Guid Caller = Guid.Parse("0192a000-0000-7000-8000-000000000c02");

    private static CatalogController Build(ApiTestDbContext db, int callerLevel = 0)
    {
        ICurrencyAccountService accounts = Substitute.For<ICurrencyAccountService>();
        accounts
            .PostLedgerEntryAsync(
                Channel,
                Arg.Any<PostLedgerEntryCommand>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success(LedgerEntry()));
        CatalogService service = new(
            db,
            accounts.RunningSteps<CatalogPurchase>(),
            Substitute.For<IEventBus>(),
            TimeProvider.System,
            new(Substitute.For<ICommandInvoker>()),
            new OutboundSanctionAccessor(),
            NullLogger<CatalogService>.Instance
        );

        IRoleResolver roles = Substitute.For<IRoleResolver>();
        roles
            .ResolveEffectiveLevelAsync(Caller, Channel, Arg.Any<CancellationToken>())
            .Returns(Result.Success(callerLevel));
        ICurrentUserService user = Substitute.For<ICurrentUserService>();
        user.UserId.Returns(Caller.ToString());
        return new(service, roles, user);
    }

    private static CurrencyLedgerEntryDto LedgerEntry() =>
        new(
            1,
            1,
            Guid.NewGuid(),
            Caller,
            -10,
            90,
            "SpendCatalog",
            null,
            null,
            null,
            null,
            null,
            null,
            default
        );

    private static async Task<Guid> SeedItemAsync(
        ApiTestDbContext db,
        string permission = "Everyone",
        bool limited = true
    )
    {
        CatalogItem item = new()
        {
            BroadcasterId = Channel,
            Name = "Sound Alert",
            NameNormalized = "sound alert",
            SinkType = "none",
            Cost = 10,
            IsEnabled = true,
            Permission = permission,
            StockLimit = limited ? 5 : null,
            StockRemaining = limited ? 3 : null,
            MaxPerViewerPerStream = limited ? 2 : null,
        };
        db.CatalogItems.Add(item);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        return item.Id;
    }

    // The body is read with the JSON options the API itself uses.
    private static UpdateCatalogItemRequest Body(string json) =>
        JsonSerializer.Deserialize<UpdateCatalogItemRequest>(
            json,
            new JsonOptions().UseApiJsonConventions().JsonSerializerOptions
        )!;

    private static async Task<(CatalogItemDto Answer, CatalogItem Row)> PatchAsync(
        ApiTestDbContext db,
        Guid itemId,
        string json
    )
    {
        IActionResult result = await Build(db)
            .UpdateItem(Channel.ToString(), itemId, Body(json), default);
        OkObjectResult ok = result.Should().BeOfType<OkObjectResult>().Subject;
        CatalogItemDto answer = ((StatusResponseDto<CatalogItemDto>)ok.Value!).Data!;
        CatalogItem row = await db.CatalogItems.AsNoTracking().SingleAsync(i => i.Id == itemId);
        return (answer, row);
    }

    [Fact]
    public async Task Clearing_both_limits_saves_null_and_answers_no_limit()
    {
        await using ApiTestDbContext db = ApiTestDbContext.New();
        Guid itemId = await SeedItemAsync(db);

        (CatalogItemDto answer, CatalogItem row) = await PatchAsync(
            db,
            itemId,
            """{"clearStockLimit":true,"clearMaxPerViewerPerStream":true}"""
        );

        row.StockLimit.Should().BeNull();
        row.StockRemaining.Should().BeNull();
        row.MaxPerViewerPerStream.Should().BeNull();
        answer.StockLimit.Should().BeNull();
        answer.StockRemaining.Should().BeNull();
        answer.MaxPerViewerPerStream.Should().BeNull();
    }

    [Theory]
    [InlineData("""{"clearStockLimit":true}""", null, null, 2)]
    [InlineData("""{"clearMaxPerViewerPerStream":true}""", 5, 3, null)]
    public async Task Clearing_one_limit_leaves_the_other(
        string json,
        int? stockLimit,
        int? stockRemaining,
        int? maxPerStream
    )
    {
        await using ApiTestDbContext db = ApiTestDbContext.New();
        Guid itemId = await SeedItemAsync(db);

        (_, CatalogItem row) = await PatchAsync(db, itemId, json);

        row.StockLimit.Should().Be(stockLimit);
        row.StockRemaining.Should().Be(stockRemaining);
        row.MaxPerViewerPerStream.Should().Be(maxPerStream);
    }

    [Theory]
    [InlineData("""{"sortOrder":7}""")]
    [InlineData("""{"sortOrder":7,"stockLimit":null,"maxPerViewerPerStream":null}""")]
    public async Task A_client_that_does_not_send_the_clear_fields_changes_no_limit(string json)
    {
        await using ApiTestDbContext db = ApiTestDbContext.New();
        Guid itemId = await SeedItemAsync(db);

        (_, CatalogItem row) = await PatchAsync(db, itemId, json);

        row.SortOrder.Should().Be(7);
        row.StockLimit.Should().Be(5);
        row.StockRemaining.Should().Be(3);
        row.MaxPerViewerPerStream.Should().Be(2);
    }

    [Theory]
    [InlineData("Subscriber", 2, 0)]
    [InlineData("Vip", 4, 2)]
    [InlineData("Artist", 6, 4)]
    [InlineData("Moderator", 10, 6)]
    [InlineData("LeadModerator", 20, 10)]
    [InlineData("Editor", 30, 20)]
    [InlineData("Broadcaster", 40, 30)]
    public async Task The_purchase_endpoint_refuses_the_role_below_and_sells_to_the_role_itself(
        string permission,
        int level,
        int levelBelow
    )
    {
        await using ApiTestDbContext db = ApiTestDbContext.New();
        Guid itemId = await SeedItemAsync(db, permission, limited: false);
        PurchaseRequest body = new(itemId, Caller, null, 999, null);

        IActionResult below = await Build(db, levelBelow)
            .Purchase(Channel.ToString(), itemId, body, default);
        int soldBelow = await db.CatalogPurchases.CountAsync();
        IActionResult own = await Build(db, level)
            .Purchase(Channel.ToString(), itemId, body, default);

        below.Should().BeAssignableTo<ObjectResult>().Which.StatusCode.Should().Be(403);
        soldBelow.Should().Be(0);
        own.Should().BeOfType<OkObjectResult>();
        (await db.CatalogPurchases.SingleAsync()).BuyerUserId.Should().Be(Caller);
    }
}
