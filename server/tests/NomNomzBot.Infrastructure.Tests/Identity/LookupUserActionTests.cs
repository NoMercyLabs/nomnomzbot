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
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Infrastructure.Identity.PipelineActions;
using ActionDefinition = NomNomzBot.Application.Abstractions.Pipeline.ActionDefinition;

namespace NomNomzBot.Infrastructure.Tests.Identity;

/// <summary>
/// Proves the <c>lookup_user</c> pipeline action against stored user data: a known viewer fills every
/// <c>user.*</c> run variable (avatar, id, login, display name, found=true), an unknown viewer sets
/// <c>user.found=false</c>, clears the rest and still succeeds so the run continues, and a platform id or a
/// login (any case, numeric too) both find the viewer.
/// </summary>
public sealed class LookupUserActionTests
{
    private readonly AuthDbContext _db = AuthTestBuilder.NewContext();
    private readonly LookupUserAction _action;

    public LookupUserActionTests()
    {
        _db.Users.Add(
            new User
            {
                TwitchUserId = "4242",
                Username = "alice",
                UsernameNormalized = "alice",
                DisplayName = "Alice",
                ProfileImageUrl = "https://cdn.example/alice.png",
            }
        );
        _db.SaveChanges();
        _action = new(_db);
    }

    private static PipelineExecutionContext Context() =>
        new()
        {
            BroadcasterId = Guid.CreateVersion7(),
            TriggeredByUserId = "1",
            TriggeredByDisplayName = "Tester",
            MessageId = "m1",
            RawMessage = "",
        };

    private static ActionDefinition Action(string user) =>
        new()
        {
            Type = "lookup_user",
            Parameters = new Dictionary<string, JsonElement>
            {
                ["user"] = JsonSerializer.SerializeToElement(user),
            },
        };

    [Fact]
    public async Task A_found_viewer_sets_every_user_variable()
    {
        PipelineExecutionContext ctx = Context();

        ActionResult result = await _action.ExecuteAsync(ctx, Action("@Alice"));

        result.Succeeded.Should().BeTrue(result.ErrorMessage);
        ctx.Variables["user.found"].Should().Be("true");
        ctx.Variables["user.avatar"].Should().Be("https://cdn.example/alice.png");
        ctx.Variables["user.id"].Should().Be("4242");
        ctx.Variables["user.login"].Should().Be("alice");
        ctx.Variables["user.display_name"].Should().Be("Alice");
    }

    [Fact]
    public async Task A_platform_id_finds_the_viewer()
    {
        PipelineExecutionContext ctx = Context();

        ActionResult result = await _action.ExecuteAsync(ctx, Action("4242"));

        result.Succeeded.Should().BeTrue(result.ErrorMessage);
        ctx.Variables["user.login"].Should().Be("alice");
    }

    [Fact]
    public async Task A_numeric_login_is_found_by_login()
    {
        _db.Users.Add(
            new User
            {
                TwitchUserId = "777",
                Username = "9001",
                UsernameNormalized = "9001",
                DisplayName = "Nine Thousand",
            }
        );
        _db.SaveChanges();
        PipelineExecutionContext ctx = Context();

        ActionResult result = await _action.ExecuteAsync(ctx, Action("9001"));

        result.Succeeded.Should().BeTrue(result.ErrorMessage);
        ctx.Variables["user.id"].Should().Be("777");
        ctx.Variables["user.display_name"].Should().Be("Nine Thousand");
    }

    [Fact]
    public async Task A_missing_viewer_sets_found_false_and_the_run_continues()
    {
        PipelineExecutionContext ctx = Context();
        ctx.Variables["user.avatar"] = "stale.png";

        ActionResult result = await _action.ExecuteAsync(ctx, Action("ghost"));

        result.Succeeded.Should().BeTrue("a missing viewer must not stop the run");
        ctx.Variables["user.found"].Should().Be("false");
        ctx.Variables["user.avatar"].Should().BeEmpty("a stale avatar must not survive a miss");
        ctx.Variables["user.id"].Should().BeEmpty();
        ctx.Variables["user.login"].Should().BeEmpty();
        ctx.Variables["user.display_name"].Should().BeEmpty();
    }

    [Fact]
    public async Task A_blank_input_fails_without_touching_the_variables()
    {
        PipelineExecutionContext ctx = Context();

        ActionResult result = await _action.ExecuteAsync(ctx, Action("  "));

        result.Succeeded.Should().BeFalse();
        ctx.Variables.Should().BeEmpty();
    }
}
