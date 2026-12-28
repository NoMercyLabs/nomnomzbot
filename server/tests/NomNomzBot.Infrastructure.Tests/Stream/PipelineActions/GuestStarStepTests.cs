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
using NomNomzBot.Infrastructure.Stream.PipelineActions;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Stream.PipelineActions;

/// <summary>
/// A Guest Star step puts people on a live stream, so it must act on the named guest only, never on the slot of the
/// streamer or of another guest, and never put a camera or a microphone live by a typo.
/// </summary>
public sealed class GuestStarStepTests
{
    private const string Session = "session-1";
    private const string AliceId = "5005";

    private static readonly Guid Channel = Guid.Parse("0192a000-0000-7000-8000-00000000b404");
    private static readonly TwitchGuestStarMediaSettings Media = new(true, true, true);

    [Fact]
    public async Task Start_keeps_the_session_that_runs_and_gives_its_id_to_the_next_steps()
    {
        ITwitchGuestStarApi guestStar = ApiWith(Holding("1", AliceId, "Alice"));
        PipelineExecutionContext run = Run();

        ActionResult result = await new GuestStarSessionAction(guestStar).ExecuteAsync(
            run,
            Step(("command", "start"))
        );

        result.Succeeded.Should().BeTrue();
        run.Variables["guest_star.session_id"].Should().Be(Session);
        await guestStar.DidNotReceiveWithAnyArgs().CreateSessionAsync(default);
    }

    [Fact]
    public async Task Remove_frees_the_slot_the_named_guest_holds()
    {
        ITwitchGuestStarApi guestStar = ApiWith(
            Holding("1", "7007", "Bob"),
            Holding("3", AliceId, "Alice")
        );
        guestStar
            .DeleteSlotAsync(Channel, Session, AliceId, "3", true, Arg.Any<CancellationToken>())
            .Returns(Result.Success());
        PipelineExecutionContext run = Run();

        ActionResult result = await new GuestStarSlotAction(guestStar, Alice()).ExecuteAsync(
            run,
            Step(("command", "remove"), ("user_id", "@alice"), ("reinvite", true))
        );

        result.Succeeded.Should().BeTrue();
        run.Variables["guest_star.slot"].Should().Be("3");
    }

    [Fact]
    public async Task Remove_never_takes_the_streamer_out_of_their_own_slot()
    {
        ITwitchGuestStarApi guestStar = ApiWith(Holding("0", AliceId, "Alice"));

        ActionResult result = await new GuestStarSlotAction(guestStar, Alice()).ExecuteAsync(
            Run(),
            Step(("command", "remove"), ("user_id", "@alice"))
        );

        result.Succeeded.Should().BeFalse();
        await guestStar
            .DidNotReceiveWithAnyArgs()
            .DeleteSlotAsync(default, default!, default!, default!, default);
    }

    [Fact]
    public async Task Assign_leaves_a_taken_slot_to_the_guest_who_holds_it()
    {
        ITwitchGuestStarApi guestStar = ApiWith(Holding("2", "7007", "Bob"));

        ActionResult result = await new GuestStarSlotAction(guestStar, Alice()).ExecuteAsync(
            Run(),
            Step(("command", "assign"), ("user_id", "@alice"), ("slot", "2"))
        );

        result.Succeeded.Should().BeFalse();
        result.ErrorMessage.Should().Contain("Bob");
        await guestStar
            .DidNotReceiveWithAnyArgs()
            .AssignSlotAsync(default, default!, default!, default!);
    }

    [Fact]
    public async Task Slot_settings_change_only_what_is_filled_in_and_keep_the_volume_in_range()
    {
        ITwitchGuestStarApi guestStar = ApiWith(Holding("3", AliceId, "Alice"));
        guestStar
            .UpdateSlotSettingsAsync(
                Channel,
                Session,
                "3",
                false,
                null,
                null,
                100,
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success());

        ActionResult result = await new GuestStarSlotSettingsAction(
            guestStar,
            Alice()
        ).ExecuteAsync(
            Run(),
            Step(("user_id", "@alice"), ("audio", "off"), ("video", ""), ("volume", "250"))
        );

        result.Succeeded.Should().BeTrue();
    }

    [Theory]
    [InlineData("live", "yes")]
    [InlineData("volume", "{args.2}")]
    public async Task Slot_settings_with_a_value_that_is_not_understood_change_nothing(
        string field,
        string value
    )
    {
        ITwitchGuestStarApi guestStar = ApiWith(Holding("3", AliceId, "Alice"));

        ActionResult result = await new GuestStarSlotSettingsAction(
            guestStar,
            Alice()
        ).ExecuteAsync(Run(), Step(("user_id", "@alice"), ("audio", "on"), (field, value)));

        result.Succeeded.Should().BeFalse();
        await guestStar
            .DidNotReceiveWithAnyArgs()
            .UpdateSlotSettingsAsync(
                default,
                default!,
                default!,
                default,
                default,
                default,
                default
            );
    }

    private static TwitchGuestStarGuest Holding(string slot, string userId, string name) =>
        new(
            SlotId: slot,
            IsLive: true,
            UserId: userId,
            UserDisplayName: name,
            UserLogin: name.ToLowerInvariant(),
            Volume: 80,
            AssignedAt: new(2026, 12, 28, 12, 0, 0, TimeSpan.Zero),
            AudioSettings: Media,
            VideoSettings: Media
        );

    private static ITwitchGuestStarApi ApiWith(params TwitchGuestStarGuest[] guests)
    {
        ITwitchGuestStarApi guestStar = Substitute.For<ITwitchGuestStarApi>();
        guestStar
            .GetSessionAsync(Channel, Arg.Any<CancellationToken>())
            .Returns(Result.Success(new TwitchGuestStarSession(Session, guests)));
        return guestStar;
    }

    private static IPipelinePersonService Alice()
    {
        IPipelinePersonService people = Substitute.For<IPipelinePersonService>();
        people
            .FindAsync(Arg.Any<PipelineExecutionContext>(), "@alice", Arg.Any<CancellationToken>())
            .Returns(Result.Success(new PipelinePerson(AliceId, "Alice", "twitch")));
        return people;
    }

    private static PipelineExecutionContext Run() =>
        new()
        {
            BroadcasterId = Channel,
            TriggeredByUserId = "1",
            TriggeredByDisplayName = "mod",
            MessageId = "m1",
            RedemptionId = null,
            RawMessage = "",
        };

    private static ActionDefinition Step(params (string Field, object Value)[] fields) =>
        new()
        {
            Type = "guest_star",
            Parameters = fields.ToDictionary(
                field => field.Field,
                field => JsonSerializer.SerializeToElement(field.Value)
            ),
        };
}
