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
using NomNomzBot.Application.Moderation.Dtos;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Infrastructure.Chat;
using NomNomzBot.Infrastructure.Moderation;
using NomNomzBot.Infrastructure.Moderation.PipelineActions;
using NomNomzBot.Infrastructure.Platform.Persistence;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Moderation.PipelineActions;

/// <summary>
/// The steps unban, set_moderator and set_vip act on the named viewer and on nobody else. The person who typed
/// the command is always known here, so a fall back to that person would show up as a call.
/// </summary>
public sealed class PersonStepTests : IDisposable
{
    private const string StreamerId = "1001";
    private const string BotId = "2002";
    private const string CallerId = "3003";
    private const string ViewerId = "5005";
    private static readonly Guid Tenant = Guid.Parse("019f2802-5c77-7dc8-b6f6-b4b98e624d01");
    private static readonly Guid Owner = Guid.Parse("019f2802-5c77-7dc8-b6f6-000000000d02");

    private static readonly IReadOnlyList<TwitchUser> KnownUsers =
    [
        Known(StreamerId, "streamer"),
        Known(BotId, "thebot"),
        Known(CallerId, "caller"),
        Known(ViewerId, "viewer"),
    ];

    private readonly AppDbContext _db = SqliteAppDbContext.Open();
    private readonly IModerationService _moderation = Substitute.For<IModerationService>();
    private readonly ITwitchModeratorsApi _moderators = Substitute.For<ITwitchModeratorsApi>();
    private readonly PipelinePersonService _people;

    public PersonStepTests()
    {
        _db.Channels.Add(
            new()
            {
                Id = Tenant,
                TwitchChannelId = StreamerId,
                OwnerUserId = Owner,
                IsOnboarded = true,
                Name = "streamer",
                NameNormalized = "streamer",
                Provider = AuthEnums.Platform.Twitch,
            }
        );
        _db.BotAccounts.Add(
            new()
            {
                IdentityType = "platform",
                Platform = AuthEnums.Platform.Twitch,
                BotUserId = BotId,
                BotUsername = "thebot",
                IsActive = true,
            }
        );
        _db.SaveChanges();

        _moderation
            .UnbanAsync(
                Arg.Any<string>(),
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>(),
                Arg.Any<string?>()
            )
            .Returns(Result.Success(new ModerationActionResult(true, null)));
        _moderation
            .AddModeratorAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success());
        _moderation
            .RemoveModeratorAsync(
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success());
        _moderators
            .AddVipAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success());
        _moderators
            .RemoveVipAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success());

        ITwitchUsersApi users = Substitute.For<ITwitchUsersApi>();
        users
            .GetUsersByLoginsAsync(Arg.Any<IReadOnlyList<string>>(), Arg.Any<CancellationToken>())
            .Returns(call =>
                Lookup(user => call.Arg<IReadOnlyList<string>>().Contains(user.Login))
            );
        users
            .GetUsersByIdsAsync(Arg.Any<IReadOnlyList<string>>(), Arg.Any<CancellationToken>())
            .Returns(call => Lookup(user => call.Arg<IReadOnlyList<string>>().Contains(user.Id)));

        IActingModeratorResolverService owner = Substitute.For<IActingModeratorResolverService>();
        owner
            .ResolveOwnerAsync(Tenant, Arg.Any<CancellationToken>())
            .Returns(Result.Success(new ActingModerator(Owner, StreamerId)));

        _people = new(
            _db,
            _moderation,
            Substitute.For<IModerationListService>(),
            _moderators,
            users,
            new MentionTargetResolver(_db),
            owner
        );
    }

    public void Dispose() => _db.Dispose();

    [Theory]
    [InlineData("@Viewer")]
    [InlineData(ViewerId)]
    public async Task Unban_LiftsTheBanOfTheNamedViewer_AndHandsTheViewerToTheNextStep(string typed)
    {
        PipelineExecutionContext run = Run();

        ActionResult result = await StepAsync("unban", typed, state: null, run);

        result.Succeeded.Should().BeTrue(result.ErrorMessage);
        await _moderation
            .Received(1)
            .UnbanAsync(
                Tenant.ToString(),
                Owner,
                ViewerId,
                null,
                Arg.Any<CancellationToken>(),
                AuthEnums.Platform.Twitch
            );
        run.Variables["moderation.user_id"].Should().Be(ViewerId);
        run.Variables["moderation.user_name"].Should().Be("viewer");
    }

    [Theory]
    [InlineData("on", nameof(IModerationService.AddModeratorAsync))]
    [InlineData("off", nameof(IModerationService.RemoveModeratorAsync))]
    public async Task SetModerator_ChangesTheRoleOfTheNamedViewerOnly(string state, string call)
    {
        ActionResult result = await StepAsync("set_moderator", "@viewer", state, Run());

        result.Succeeded.Should().BeTrue(result.ErrorMessage);
        RoleCalls().Should().Equal($"{call} {ViewerId}");
    }

    [Theory]
    [InlineData("on", nameof(ITwitchModeratorsApi.AddVipAsync))]
    [InlineData("off", nameof(ITwitchModeratorsApi.RemoveVipAsync))]
    public async Task SetVip_ChangesTheRoleOfTheNamedViewerOnly(string state, string call)
    {
        ActionResult result = await StepAsync("set_vip", "@viewer", state, Run());

        result.Succeeded.Should().BeTrue(result.ErrorMessage);
        RoleCalls().Should().Equal($"{call} {ViewerId}");
    }

    [Theory]
    [MemberData(nameof(StepsWithoutAKnownViewer))]
    public async Task WithoutAKnownViewer_TheStepFails_AndNobodyIsTouched(string step, string typed)
    {
        ActionResult result = await StepAsync(step, typed, "on", Run());

        result.Succeeded.Should().BeFalse();
        AllCalls().Should().Be(0);
    }

    public static TheoryData<string, string> StepsWithoutAKnownViewer()
    {
        string[] steps = ["unban", "set_moderator", "set_vip"];
        string[] typedNames = ["", "@", "{args.1}", "@nobody"];
        TheoryData<string, string> cases = new();
        foreach (string step in steps)
        foreach (string typed in typedNames)
            cases.Add(step, typed);
        return cases;
    }

    [Theory]
    [InlineData("set_moderator", "@streamer", "off")]
    [InlineData("set_moderator", "@thebot", "off")]
    [InlineData("set_moderator", "@thebot", "on")]
    [InlineData("set_vip", "@streamer", "on")]
    [InlineData("set_vip", "@thebot", "on")]
    [InlineData("set_vip", "@thebot", "off")]
    public async Task TheRoleOfTheStreamerAndTheBot_IsNeverChanged(
        string step,
        string typed,
        string state
    )
    {
        ActionResult result = await StepAsync(step, typed, state, Run());

        result.Succeeded.Should().BeFalse();
        AllCalls().Should().Be(0);
    }

    [Theory]
    [InlineData("set_moderator", null)]
    [InlineData("set_moderator", "true")]
    [InlineData("set_vip", null)]
    [InlineData("set_vip", "true")]
    public async Task WithoutOnOrOff_TheStepFails_AndTakesNoRoleAway(string step, string? state)
    {
        ActionResult result = await StepAsync(step, "@viewer", state, Run());

        result.Succeeded.Should().BeFalse();
        AllCalls().Should().Be(0);
    }

    private int AllCalls() =>
        _moderation.ReceivedCalls().Count() + _moderators.ReceivedCalls().Count();

    // Both role calls take the channel first and the viewer second.
    private List<string> RoleCalls() =>
        [
            .. _moderation
                .ReceivedCalls()
                .Concat(_moderators.ReceivedCalls())
                .Select(call => $"{call.GetMethodInfo().Name} {call.GetArguments()[1]}"),
        ];

    private Task<ActionResult> StepAsync(
        string step,
        string typed,
        string? state,
        PipelineExecutionContext run
    )
    {
        Dictionary<string, JsonElement> parameters = new()
        {
            ["user_id"] = JsonSerializer.SerializeToElement(typed),
        };
        if (state is not null)
            parameters["state"] = JsonSerializer.SerializeToElement(state);

        ICommandAction action = step switch
        {
            "unban" => new UnbanAction(_people),
            "set_moderator" => new SetModeratorAction(_people),
            _ => new SetVipAction(_people),
        };
        return action.ExecuteAsync(run, new() { Type = step, Parameters = parameters });
    }

    private static PipelineExecutionContext Run()
    {
        PipelineExecutionContext run = new()
        {
            BroadcasterId = Tenant,
            TriggeredByUserId = CallerId,
            TriggeredByPlatform = AuthEnums.Platform.Twitch,
            TriggeredByDisplayName = "caller",
            MessageId = "message-1",
            RawMessage = "!step",
        };
        run.Variables["user.id"] = CallerId;
        run.Variables["target.id"] = CallerId;
        return run;
    }

    private static Result<IReadOnlyList<TwitchUser>> Lookup(Func<TwitchUser, bool> matches)
    {
        IReadOnlyList<TwitchUser> found = [.. KnownUsers.Where(matches)];
        return Result.Success(found);
    }

    private static TwitchUser Known(string id, string login) =>
        new(
            id,
            login,
            DisplayName: login,
            Type: "",
            BroadcasterType: "",
            Description: "",
            ProfileImageUrl: "",
            OfflineImageUrl: "",
            ViewCount: 0,
            CreatedAt: DateTimeOffset.UnixEpoch
        );
}
