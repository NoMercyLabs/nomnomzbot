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
using Microsoft.Extensions.Logging.Abstractions;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Moderation.Dtos;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Moderation.Entities;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Moderation;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Identity;

/// <summary>
/// The moderator notes and the moderation summary of a Twitch person and a Kick chatter who share one external id.
/// Each page shows its own person, and a row without a platform shows for both, marked as unknown.
/// </summary>
public sealed class SharedPlatformIdModerationPageTests
{
    private static readonly string Channel = SharedPlatformIdFixture.Channel.ToString();

    [Fact]
    public async Task Each_person_has_their_own_notes_and_a_note_without_a_platform_shows_for_both()
    {
        using SharedPlatformIdFixture people = await WithChannelAsync();
        ModerationService moderation = Moderation(people);
        await AddNoteAsync(moderation, "about twitch", AuthEnums.Platform.Twitch);
        await AddNoteAsync(moderation, "about kick", AuthEnums.Platform.Kick);
        // The shape that the previous version writes, also while it runs next to this one.
        await SeedRecordAsync(
            people,
            "user_note",
            new { SubjectTwitchUserId = SharedPlatformIdFixture.SharedId, Content = "old note" }
        );

        (await NotesAsync(moderation, AuthEnums.Platform.Twitch))
            .Should()
            .BeEquivalentTo([("about twitch", AuthEnums.Platform.Twitch), ("old note", null)]);
        (await NotesAsync(moderation, AuthEnums.Platform.Kick))
            .Should()
            .BeEquivalentTo([("about kick", AuthEnums.Platform.Kick), ("old note", null)]);
    }

    [Fact]
    public async Task Each_person_has_their_own_actions_and_an_action_without_a_platform_shows_for_both()
    {
        using SharedPlatformIdFixture people = await WithChannelAsync();
        await SeedActionAsync(people, "ban", AuthEnums.Platform.Twitch);
        await SeedActionAsync(people, "timeout", AuthEnums.Platform.Kick);
        await SeedActionAsync(people, "warn", platform: null);

        UserModerationContextDto twitch = await ContextAsync(people, AuthEnums.Platform.Twitch);
        UserModerationContextDto kick = await ContextAsync(people, AuthEnums.Platform.Kick);

        twitch
            .RecentActions.Select(action => (action.Action, action.Platform))
            .Should()
            .BeEquivalentTo([("ban", AuthEnums.Platform.Twitch), ("warn", null)]);
        kick.RecentActions.Select(action => (action.Action, action.Platform))
            .Should()
            .BeEquivalentTo([("timeout", AuthEnums.Platform.Kick), ("warn", null)]);
        kick.BanCount.Should().Be(0);
        kick.TimeoutCount.Should().Be(1);
    }

    [Fact]
    public async Task The_summary_of_a_kick_person_has_nothing_of_the_twitch_person()
    {
        using SharedPlatformIdFixture people = await WithChannelAsync();
        people.Db.UserTrustScores.Add(
            new()
            {
                BroadcasterId = SharedPlatformIdFixture.Channel,
                SubjectUserId = people.TwitchPerson,
                SubjectTwitchUserId = SharedPlatformIdFixture.SharedId,
                TrustScore = 12,
            }
        );
        people.Db.ChannelLowTrustStatuses.Add(
            new()
            {
                BroadcasterId = SharedPlatformIdFixture.Channel,
                TwitchUserId = SharedPlatformIdFixture.SharedId,
                Status = LowTrustStatuses.Restricted,
            }
        );
        await people.Db.SaveChangesAsync();

        UserModerationContextDto twitch = await ContextAsync(people, AuthEnums.Platform.Twitch);
        UserModerationContextDto kick = await ContextAsync(people, AuthEnums.Platform.Kick);

        twitch.Username.Should().Be("Twitch Person");
        twitch.Trust?.TrustScore.Should().Be(12);
        twitch.LowTrustStatus.Should().Be(LowTrustStatuses.Restricted);
        kick.Username.Should().Be("Kick Person");
        kick.Trust.Should().BeNull();
        kick.LowTrustStatus.Should().Be(LowTrustStatuses.None);
    }

    [Fact]
    public async Task A_note_from_the_history_page_lands_on_the_kick_person()
    {
        using SharedPlatformIdFixture people = await WithChannelAsync();
        Guid kickPerson = await people.KickPersonAsync();
        ModerationService moderation = Moderation(people);

        Result<UserNoteDto> added = await new ModerationHistoryService(
            people.Db,
            moderation
        ).AddNoteAsync(
            SharedPlatformIdFixture.Channel,
            kickPerson,
            people.TwitchPerson,
            "from the history page"
        );

        added.IsSuccess.Should().BeTrue(added.ErrorMessage);
        (await NotesAsync(moderation, AuthEnums.Platform.Kick))
            .Should()
            .Equal(("from the history page", AuthEnums.Platform.Kick));
        (await NotesAsync(moderation, AuthEnums.Platform.Twitch)).Should().BeEmpty();
    }

    private static async Task<SharedPlatformIdFixture> WithChannelAsync()
    {
        SharedPlatformIdFixture people = await SharedPlatformIdFixture.CreateAsync();
        await people.SeedKickPersonAsync();
        people.Db.Channels.Add(
            new()
            {
                Id = SharedPlatformIdFixture.Channel,
                OwnerUserId = Guid.NewGuid(),
                ExternalChannelId = "owner",
                Name = "owner",
                NameNormalized = "owner",
            }
        );
        await people.Db.SaveChangesAsync();
        return people;
    }

    private static ModerationService Moderation(SharedPlatformIdFixture people) =>
        new(
            people.Db,
            Substitute.For<ITwitchModerationApi>(),
            Substitute.For<ITwitchModeratorsApi>(),
            Substitute.For<IChannelRegistry>(),
            TimeProvider.System,
            NullLogger<ModerationService>.Instance,
            people.Bus,
            Substitute.For<IChannelPlatformModerator>(),
            new LowTrustStatusService(people.Db, people.Bus, TimeProvider.System)
        );

    private static async Task AddNoteAsync(
        ModerationService moderation,
        string content,
        string platform
    ) =>
        (
            await moderation.AddUserNoteAsync(
                Channel,
                SharedPlatformIdFixture.SharedId,
                new() { Content = content },
                platform: platform
            )
        )
            .IsSuccess.Should()
            .BeTrue();

    private static async Task<List<(string Content, string? Platform)>> NotesAsync(
        ModerationService moderation,
        string platform
    )
    {
        Result<List<UserNoteDto>> notes = await moderation.ListUserNotesAsync(
            Channel,
            SharedPlatformIdFixture.SharedId,
            platform
        );
        return [.. notes.Value.Select(note => (note.Content, note.Platform))];
    }

    private static async Task<UserModerationContextDto> ContextAsync(
        SharedPlatformIdFixture people,
        string platform
    ) =>
        (
            await Moderation(people)
                .GetUserContextAsync(Channel, SharedPlatformIdFixture.SharedId, platform)
        ).Value;

    private static Task SeedActionAsync(
        SharedPlatformIdFixture people,
        string action,
        string? platform
    ) =>
        SeedRecordAsync(
            people,
            "moderation_action",
            new
            {
                Action = action,
                TargetUserId = SharedPlatformIdFixture.SharedId,
                Provider = platform,
            }
        );

    private static async Task SeedRecordAsync(
        SharedPlatformIdFixture people,
        string recordType,
        object data
    )
    {
        people.Db.Records.Add(
            new()
            {
                BroadcasterId = SharedPlatformIdFixture.Channel,
                RecordType = recordType,
                UserId = "moderator",
                Data = JsonSerializer.Serialize(data),
            }
        );
        await people.Db.SaveChangesAsync();
    }
}
