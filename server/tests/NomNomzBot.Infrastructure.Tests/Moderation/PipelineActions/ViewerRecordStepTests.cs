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
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Infrastructure.Moderation;
using NomNomzBot.Infrastructure.Moderation.PipelineActions;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Moderation.PipelineActions;

/// <summary>
/// The steps that change what the channel keeps about one viewer: a step without a known viewer does nothing, and
/// the streamer, the bot and a moderator are never restricted.
/// </summary>
public sealed class ViewerRecordStepTests : IDisposable
{
    private readonly PersonStepChannel _channel = new();
    private readonly IModerationEscalationService _escalation =
        Substitute.For<IModerationEscalationService>();
    private readonly PipelineViewerRecordService _records;

    public ViewerRecordStepTests()
    {
        _channel
            .Moderation.SetModerationStandingAsync(
                Arg.Any<string>(),
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(call =>
                Result.Success(
                    new ModerationStandingDto(
                        call.ArgAt<string>(2),
                        call.ArgAt<string>(3),
                        call.ArgAt<string>(4),
                        call.ArgAt<string?>(5),
                        DateTime.UnixEpoch
                    )
                )
            );
        _channel
            .Moderation.ClearModerationStandingAsync(
                Arg.Any<string>(),
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success());
        _channel
            .Moderation.SetSuspiciousStatusAsync(
                Arg.Any<string>(),
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(call =>
                Result.Success(
                    new SuspiciousStatusDto(
                        call.ArgAt<string>(2),
                        call.ArgAt<string>(3),
                        [],
                        DateTime.UnixEpoch
                    )
                )
            );
        TwitchKnowsTheModerators(PersonStepChannel.ModeratorId);

        _records = new(
            _channel.Db,
            _channel.Moderation,
            _escalation,
            _channel.Moderators,
            _channel.ActingModerator
        );
    }

    public void Dispose() => _channel.Dispose();

    [Theory]
    [MemberData(nameof(StepsWithoutAKnownViewer))]
    public async Task WithoutAKnownViewer_TheStepFails_AndNothingChanges(
        string step,
        string field,
        string choice,
        string typed
    )
    {
        ActionResult result = await StepAsync(step, typed, field, choice);

        result.Succeeded.Should().BeFalse();
        Changes().Should().BeEmpty();
    }

    public static TheoryData<string, string, string, string> StepsWithoutAKnownViewer()
    {
        (string Step, string Field, string Choice)[] steps =
        [
            ("add_viewer_note", "note", "was rude"),
            ("set_standing", "standing", "muted"),
            ("set_standing", "standing", "clear"),
            ("set_trust", "level", "vip"),
            ("set_suspicious", "mark", "restrict"),
            ("set_suspicious", "mark", "clear"),
            ("reset_escalation", "", ""),
        ];
        string[] typedNames = ["", "@", "{args.1}", "@nobody"];
        TheoryData<string, string, string, string> cases = new();
        foreach ((string step, string field, string choice) in steps)
        foreach (string typed in typedNames)
            cases.Add(step, field, choice, typed);
        return cases;
    }

    [Theory]
    [InlineData("add_viewer_note", "note", "was rude")]
    [InlineData("set_standing", "standing", "muted")]
    [InlineData("set_standing", "standing", "blacklisted")]
    [InlineData("set_trust", "level", "viewer")]
    [InlineData("set_suspicious", "mark", "monitor")]
    [InlineData("set_suspicious", "mark", "restrict")]
    public async Task TheStreamerAndTheBot_AreNeverTouched(string step, string field, string choice)
    {
        ActionResult onStreamer = await StepAsync(step, "@streamer", field, choice);
        ActionResult onBot = await StepAsync(step, "@thebot", field, choice);

        onStreamer.Succeeded.Should().BeFalse();
        onStreamer.ErrorMessage.Should().Contain("protected from moderation");
        onBot.Succeeded.Should().BeFalse();
        onBot.ErrorMessage.Should().Contain("protected from moderation");
        Changes().Should().BeEmpty();
    }

    [Theory]
    [MemberData(nameof(Restrictions))]
    public async Task AModeratorOnTwitch_IsNeverRestricted(string step, string field, string choice)
    {
        ActionResult result = await StepAsync(step, "@mod", field, choice);

        result.Succeeded.Should().BeFalse();
        result.ErrorMessage.Should().Contain("is a moderator");
        Changes().Should().BeEmpty();
    }

    [Theory]
    [MemberData(nameof(Restrictions))]
    public async Task AModeratorOnlyTheBotKnows_IsNeverRestricted(
        string step,
        string field,
        string choice
    )
    {
        User moderator = new()
        {
            TwitchUserId = PersonStepChannel.ModeratorId,
            Username = "mod",
            UsernameNormalized = "mod",
            DisplayName = "mod",
        };
        _channel.Db.Users.Add(moderator);
        _channel.Db.ChannelModerators.Add(
            new() { ChannelId = PersonStepChannel.Tenant, UserId = moderator.Id }
        );
        await _channel.Db.SaveChangesAsync();
        TwitchKnowsTheModerators();

        ActionResult result = await StepAsync(step, "@mod", field, choice);

        result.Succeeded.Should().BeFalse();
        result.ErrorMessage.Should().Contain("is a moderator");
        Changes().Should().BeEmpty();
    }

    [Theory]
    [MemberData(nameof(Restrictions))]
    public async Task WhenTwitchCannotSayWhoModerates_NobodyIsRestricted(
        string step,
        string field,
        string choice
    )
    {
        _channel
            .Moderators.GetModeratorsByUserIdAsync(
                Arg.Any<Guid>(),
                Arg.Any<IReadOnlyList<string>>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(
                Result.Failure<TwitchPage<TwitchModerator>>("Twitch did not answer", "TWITCH_ERROR")
            );

        ActionResult result = await StepAsync(step, "@viewer", field, choice);

        result.Succeeded.Should().BeFalse();
        Changes().Should().BeEmpty();
    }

    [Theory]
    [InlineData(
        "set_standing",
        "standing",
        "muted",
        nameof(IModerationService.SetModerationStandingAsync)
    )]
    [InlineData(
        "set_suspicious",
        "mark",
        "restrict",
        nameof(IModerationService.SetSuspiciousStatusAsync)
    )]
    public async Task ARestriction_HitsTheNamedViewerOnly(
        string step,
        string field,
        string choice,
        string call
    )
    {
        ActionResult result = await StepAsync(step, "@viewer", field, choice);

        result.Succeeded.Should().BeTrue(result.ErrorMessage);
        Changes().Should().Equal($"{call} {PersonStepChannel.ViewerId}");
    }

    [Fact]
    public async Task ARestrictionOnAModerator_CanStillBeTakenAway()
    {
        ActionResult result = await StepAsync("set_standing", "@mod", "standing", "clear");

        result.Succeeded.Should().BeTrue(result.ErrorMessage);
        Changes()
            .Should()
            .Equal(
                $"{nameof(IModerationService.ClearModerationStandingAsync)} {PersonStepChannel.ModeratorId}"
            );
    }

    public static TheoryData<string, string, string> Restrictions() =>
        new()
        {
            { "set_standing", "standing", "muted" },
            { "set_standing", "standing", "shadowbanned" },
            { "set_standing", "standing", "blacklisted" },
            { "set_suspicious", "mark", "monitor" },
            { "set_suspicious", "mark", "restrict" },
        };

    private void TwitchKnowsTheModerators(params string[] moderatorIds) =>
        _channel
            .Moderators.GetModeratorsByUserIdAsync(
                Arg.Any<Guid>(),
                Arg.Any<IReadOnlyList<string>>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(call =>
            {
                IReadOnlyList<TwitchModerator> found =
                [
                    .. call.Arg<IReadOnlyList<string>>()
                        .Where(id => moderatorIds.Contains(id))
                        .Select(id => new TwitchModerator(id, "mod", "mod")),
                ];
                return Result.Success(
                    new TwitchPage<TwitchModerator>(found, NextCursor: null, Total: found.Count)
                );
            });

    // Every write a step made: a call on a service as "method viewer", and a stored setting as its key.
    // The standing and suspicious calls take the viewer as the third argument.
    private List<string> Changes() =>
        [
            .. _channel
                .Moderation.ReceivedCalls()
                .Concat(_escalation.ReceivedCalls())
                .Select(call =>
                    $"{call.GetMethodInfo().Name} {call.GetArguments().ElementAtOrDefault(2)}"
                ),
            .. _channel.Db.Configurations.Select(setting => setting.Key),
        ];

    private Task<ActionResult> StepAsync(string step, string typed, string field, string choice)
    {
        ICommandAction action = step switch
        {
            "add_viewer_note" => new AddViewerNoteAction(_channel.People, _records),
            "set_standing" => new SetStandingAction(_channel.People, _records),
            "set_trust" => new SetTrustAction(_channel.People, _records),
            "set_suspicious" => new SetSuspiciousAction(_channel.People, _records),
            "reset_escalation" => new ResetEscalationAction(_channel.People, _records),
            _ => throw new ArgumentOutOfRangeException(nameof(step), step, "not a viewer step"),
        };
        return PersonStepChannel.RunAsync(
            action,
            PersonStepChannel.Run(),
            ("user_id", typed),
            (field, choice)
        );
    }
}
