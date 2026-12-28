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
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Moderation.Dtos;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Infrastructure.Moderation.PipelineActions;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Moderation.PipelineActions;

/// <summary>
/// The steps unban, set_moderator and set_vip act on the named viewer and on nobody else. The person who typed
/// the command is always known here, so a fall back to that person would show up as a call.
/// </summary>
public sealed class PersonStepTests : IDisposable
{
    private readonly PersonStepChannel _channel = new();
    private readonly IModerationService _moderation;
    private readonly ITwitchModeratorsApi _moderators;

    public PersonStepTests()
    {
        _moderation = _channel.Moderation;
        _moderators = _channel.Moderators;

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
    }

    public void Dispose() => _channel.Dispose();

    [Theory]
    [InlineData("@Viewer")]
    [InlineData(PersonStepChannel.ViewerId)]
    public async Task Unban_LiftsTheBanOfTheNamedViewer_AndHandsTheViewerToTheNextStep(string typed)
    {
        PipelineExecutionContext run = PersonStepChannel.Run();

        ActionResult result = await StepAsync("unban", typed, state: null, run);

        result.Succeeded.Should().BeTrue(result.ErrorMessage);
        await _moderation
            .Received(1)
            .UnbanAsync(
                PersonStepChannel.Tenant.ToString(),
                PersonStepChannel.Owner,
                PersonStepChannel.ViewerId,
                null,
                Arg.Any<CancellationToken>(),
                AuthEnums.Platform.Twitch
            );
        run.Variables["moderation.user_id"].Should().Be(PersonStepChannel.ViewerId);
        run.Variables["moderation.user_name"].Should().Be("viewer");
    }

    [Theory]
    [InlineData("on", nameof(IModerationService.AddModeratorAsync))]
    [InlineData("off", nameof(IModerationService.RemoveModeratorAsync))]
    public async Task SetModerator_ChangesTheRoleOfTheNamedViewerOnly(string state, string call)
    {
        ActionResult result = await StepAsync("set_moderator", "@viewer", state);

        result.Succeeded.Should().BeTrue(result.ErrorMessage);
        RoleCalls().Should().Equal($"{call} {PersonStepChannel.ViewerId}");
    }

    [Theory]
    [InlineData("on", nameof(ITwitchModeratorsApi.AddVipAsync))]
    [InlineData("off", nameof(ITwitchModeratorsApi.RemoveVipAsync))]
    public async Task SetVip_ChangesTheRoleOfTheNamedViewerOnly(string state, string call)
    {
        ActionResult result = await StepAsync("set_vip", "@viewer", state);

        result.Succeeded.Should().BeTrue(result.ErrorMessage);
        RoleCalls().Should().Equal($"{call} {PersonStepChannel.ViewerId}");
    }

    [Theory]
    [MemberData(nameof(StepsWithoutAKnownViewer))]
    public async Task WithoutAKnownViewer_TheStepFails_AndNobodyIsTouched(string step, string typed)
    {
        ActionResult result = await StepAsync(step, typed, "on");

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
        ActionResult result = await StepAsync(step, typed, state);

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
        ActionResult result = await StepAsync(step, "@viewer", state);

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
        PipelineExecutionContext? run = null
    )
    {
        ICommandAction action = step switch
        {
            "unban" => new UnbanAction(_channel.People),
            "set_moderator" => new SetModeratorAction(_channel.People),
            _ => new SetVipAction(_channel.People),
        };
        return PersonStepChannel.RunAsync(
            action,
            run ?? PersonStepChannel.Run(),
            ("user_id", typed),
            ("state", state)
        );
    }
}
