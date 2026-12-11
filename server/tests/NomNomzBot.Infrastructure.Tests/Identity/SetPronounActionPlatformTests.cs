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
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Infrastructure.Identity.PipelineActions;
using NomNomzBot.Infrastructure.Tests.Chat;
using NSubstitute;
using ActionDefinition = NomNomzBot.Application.Abstractions.Pipeline.ActionDefinition;

namespace NomNomzBot.Infrastructure.Tests.Identity;

/// <summary>
/// <c>set_pronoun</c> finds the target on the platform the run came from. A YouTube or Kick run reads the
/// platform identity table and never asks the Twitch API, so no Twitch user is changed by another platform's run.
/// </summary>
public sealed class SetPronounActionPlatformTests
{
    private static readonly Guid YouTubeViewer = Guid.CreateVersion7();
    private static readonly Guid TwitchViewer = Guid.CreateVersion7();

    private readonly ITwitchUsersApi _twitch = Substitute.For<ITwitchUsersApi>();
    private readonly IUserService _users = Substitute.For<IUserService>();
    private readonly IPronounSelfService _pronouns = Substitute.For<IPronounSelfService>();
    private readonly AuthDbContext _db = AuthTestBuilder.NewContext();

    public SetPronounActionPlatformTests()
    {
        _pronouns
            .SetAsync(Arg.Any<Guid>(), Arg.Any<SetPronounRequest>(), Arg.Any<CancellationToken>())
            .Returns(new UserPronounDto(1, "they/them", "they/them", null, null, true));
        _db.Pronouns.Add(
            new Pronoun
            {
                Name = "they/them",
                Subject = "they",
                Object = "them",
                Possessive = "their",
                GenderedTerm = "person",
            }
        );
        _db.UserIdentities.AddRange(
            Identity(YouTubeViewer, AuthEnums.Platform.YouTube, "UCviewer", "troll", "Troll Tube"),
            Identity(TwitchViewer, AuthEnums.Platform.Twitch, "42", "troll", "Troll")
        );
        _db.SaveChanges();
    }

    private static UserIdentity Identity(
        Guid userId,
        string provider,
        string providerUserId,
        string username,
        string displayName
    ) =>
        new()
        {
            UserId = userId,
            Provider = provider,
            ProviderUserId = providerUserId,
            ProviderUsername = username,
            ProviderDisplayName = displayName,
        };

    private async Task<ActionResult> RunAsync(string platform, string username)
    {
        PipelineExecutionContext ctx = new()
        {
            BroadcasterId = Guid.CreateVersion7(),
            TriggeredByUserId = Guid.CreateVersion7().ToString(),
            TriggeredByDisplayName = "mod",
            TriggeredByPlatform = platform,
            MessageId = "m1",
            RawMessage = "!setpronoun",
            CancellationToken = default,
        };
        ActionDefinition action = new()
        {
            Type = "set_pronoun",
            Parameters = new Dictionary<string, JsonElement>
            {
                ["username"] = JsonSerializer.SerializeToElement(username),
                ["pronoun"] = JsonSerializer.SerializeToElement("they/them"),
            },
        };
        return await new SetPronounAction(
            _twitch,
            _users,
            _pronouns,
            _db,
            TestMentionTargets.LoginsOnly()
        ).ExecuteAsync(ctx, action);
    }

    [Fact]
    public async Task A_youtube_run_sets_the_youtube_viewer_and_never_asks_twitch()
    {
        ActionResult result = await RunAsync(AuthEnums.Platform.YouTube, "@Troll");

        result.Succeeded.Should().BeTrue();
        result.Output.Should().Contain("Troll Tube");
        object?[] sent = _pronouns.ReceivedCalls().Single().GetArguments();
        sent[0].Should().Be(YouTubeViewer);
        ((SetPronounRequest)sent[1]!).ManualOverride.Should().BeTrue();
        await _twitch
            .DidNotReceiveWithAnyArgs()
            .GetUsersByLoginsAsync(default!, Arg.Any<CancellationToken>());
        await _users
            .DidNotReceiveWithAnyArgs()
            .GetOrCreateAsync(default!, default!, default!, default!, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task A_youtube_run_with_an_unknown_viewer_fails_and_changes_nobody()
    {
        ActionResult result = await RunAsync(AuthEnums.Platform.YouTube, "nobodyhere");

        result.Succeeded.Should().BeFalse();
        result.ErrorMessage.Should().Contain("nobodyhere");
        await _pronouns
            .DidNotReceiveWithAnyArgs()
            .SetAsync(default, default!, Arg.Any<CancellationToken>());
        await _twitch
            .DidNotReceiveWithAnyArgs()
            .GetUsersByLoginsAsync(default!, Arg.Any<CancellationToken>());
    }
}
