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
using NomNomzBot.Application.Commands.Dtos;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Domain.Commands.Entities;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Commands;
using NomNomzBot.Infrastructure.Platform.Templating;
using NomNomzBot.Infrastructure.Tests.Identity;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Commands;

/// <summary>
/// Pins WP-PIP-01: an alias that equals another command's name or alias of the same channel (or the
/// command's own name) is refused with a plain message and nothing is saved.
/// </summary>
public sealed class CommandAliasClashTests
{
    private static readonly Guid Channel = Guid.Parse("0192a000-0000-7000-8000-000000000e02");

    private static (CommandService Sut, CommandsTestDbContext Db) Build()
    {
        CommandsTestDbContext db = CommandsTestDbContext.New();
        db.Channels.Add(
            new()
            {
                Id = Channel,
                OwnerUserId = Channel,
                Name = "alias-clash-channel",
                NameNormalized = "alias-clash-channel",
            }
        );
        db.SaveChanges();
        CommandService sut = new(
            db,
            Substitute.For<IChannelRegistry>(),
            new RecordingEventBus(),
            Billing.TestQuota.Unlimited(),
            new TemplateHelperValidator(),
            new CommandBindingGuard([])
        );
        return (sut, db);
    }

    private static CreateCommandDto Req(string name, params string[] aliases) =>
        new()
        {
            Name = name,
            TemplateResponse = "hi there",
            Aliases = [.. aliases],
        };

    [Fact]
    public async Task Create_refuses_an_alias_equal_to_another_command_name_and_saves_nothing()
    {
        (CommandService sut, CommandsTestDbContext db) = Build();
        (await sut.CreateAsync(Channel.ToString(), Req("lurk"))).IsSuccess.Should().BeTrue();

        Result<CommandDto> clash = await sut.CreateAsync(Channel.ToString(), Req("brb", "LURK"));

        clash.IsFailure.Should().BeTrue();
        clash.ErrorCode.Should().Be("ALREADY_EXISTS");
        clash.ErrorMessage.Should().Contain("'LURK'");
        (await db.Commands.CountAsync()).Should().Be(1);
    }

    [Fact]
    public async Task Create_refuses_an_alias_equal_to_another_command_alias()
    {
        (CommandService sut, CommandsTestDbContext db) = Build();
        (await sut.CreateAsync(Channel.ToString(), Req("lurk", "away")))
            .IsSuccess.Should()
            .BeTrue();

        Result<CommandDto> clash = await sut.CreateAsync(Channel.ToString(), Req("brb", "Away"));

        clash.IsFailure.Should().BeTrue();
        clash.ErrorCode.Should().Be("ALREADY_EXISTS");
        (await db.Commands.CountAsync()).Should().Be(1);
    }

    [Fact]
    public async Task Create_refuses_an_alias_equal_to_its_own_name()
    {
        (CommandService sut, _) = Build();

        Result<CommandDto> clash = await sut.CreateAsync(Channel.ToString(), Req("brb", "brb"));

        clash.IsFailure.Should().BeTrue();
        clash.ErrorCode.Should().Be("ALREADY_EXISTS");
    }

    [Fact]
    public async Task Create_accepts_a_free_alias_and_stores_it()
    {
        (CommandService sut, CommandsTestDbContext db) = Build();

        Result<CommandDto> ok = await sut.CreateAsync(Channel.ToString(), Req("brb", "back"));

        ok.IsSuccess.Should().BeTrue();
        (await db.Commands.SingleAsync()).Aliases.Should().Equal("back");
    }

    [Fact]
    public async Task Update_refuses_an_alias_that_clashes_and_keeps_the_stored_aliases()
    {
        (CommandService sut, CommandsTestDbContext db) = Build();
        await sut.CreateAsync(Channel.ToString(), Req("lurk"));
        await sut.CreateAsync(Channel.ToString(), Req("brb", "back"));

        Result<CommandDto> clash = await sut.UpdateAsync(
            Channel.ToString(),
            "brb",
            new UpdateCommandDto { Aliases = ["lurk"] }
        );

        clash.IsFailure.Should().BeTrue();
        clash.ErrorCode.Should().Be("ALREADY_EXISTS");
        Command stored = await db.Commands.AsNoTracking().SingleAsync(c => c.Name == "brb");
        stored.Aliases.Should().Equal("back");
    }

    [Fact]
    public async Task Update_keeps_its_own_existing_aliases_without_a_false_clash()
    {
        (CommandService sut, _) = Build();
        await sut.CreateAsync(Channel.ToString(), Req("brb", "back"));

        Result<CommandDto> ok = await sut.UpdateAsync(
            Channel.ToString(),
            "brb",
            new UpdateCommandDto { Aliases = ["back", "returned"] }
        );

        ok.IsSuccess.Should().BeTrue();
        ok.Value.Aliases.Should().Equal("back", "returned");
    }
}
