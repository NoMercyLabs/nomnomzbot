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
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Infrastructure.Identity.PipelineActions;
using NSubstitute;
using ActionDefinition = NomNomzBot.Application.Abstractions.Pipeline.ActionDefinition;

namespace NomNomzBot.Infrastructure.Tests.Identity;

/// <summary>
/// Proves the <c>lookup_user</c> pipeline action against a fake Twitch platform: a found viewer fills every
/// <c>user.*</c> run variable (avatar, id, login, display name, found=true), a missing viewer sets
/// <c>user.found=false</c>, clears the rest and still succeeds so the run continues, and a numeric input is
/// looked up by id while anything else is looked up by lowercase login.
/// </summary>
public sealed class LookupUserActionTests
{
    private readonly ITwitchUsersApi _twitchUsers = Substitute.For<ITwitchUsersApi>();
    private readonly LookupUserAction _action;

    public LookupUserActionTests()
    {
        _action = new(_twitchUsers);
    }

    private static TwitchUser Viewer() =>
        new(
            "4242",
            "alice",
            "Alice",
            "",
            "",
            "",
            "https://cdn.example/alice.png",
            "",
            0,
            DateTimeOffset.UnixEpoch
        );

    private static PipelineExecutionContext Context() =>
        new() { BroadcasterId = Guid.CreateVersion7(), CancellationToken = default };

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
        _twitchUsers
            .GetUsersByLoginsAsync(
                Arg.Is<IReadOnlyList<string>>(l => l.Single() == "alice"),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success<IReadOnlyList<TwitchUser>>([Viewer()]));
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
    public async Task A_numeric_input_is_looked_up_by_id()
    {
        _twitchUsers
            .GetUsersByIdsAsync(
                Arg.Is<IReadOnlyList<string>>(l => l.Single() == "4242"),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success<IReadOnlyList<TwitchUser>>([Viewer()]));
        PipelineExecutionContext ctx = Context();

        ActionResult result = await _action.ExecuteAsync(ctx, Action("4242"));

        result.Succeeded.Should().BeTrue(result.ErrorMessage);
        ctx.Variables["user.login"].Should().Be("alice");
    }

    [Fact]
    public async Task A_missing_viewer_sets_found_false_and_the_run_continues()
    {
        _twitchUsers
            .GetUsersByLoginsAsync(Arg.Any<IReadOnlyList<string>>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success<IReadOnlyList<TwitchUser>>([]));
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
