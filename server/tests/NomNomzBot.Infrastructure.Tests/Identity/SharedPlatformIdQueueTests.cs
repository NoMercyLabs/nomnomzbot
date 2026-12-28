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
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NomNomzBot.Application.Abstractions.Templating;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Billing;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Dashboard.Dtos;
using NomNomzBot.Application.Economy.Services;
using NomNomzBot.Application.MediaShare.Dtos;
using NomNomzBot.Application.MediaShare.Services;
using NomNomzBot.Application.Moderation.Dtos;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Application.Platform.Services;
using NomNomzBot.Application.Tts.Services;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.MediaShare.Entities;
using NomNomzBot.Domain.Moderation.Entities;
using NomNomzBot.Domain.Moderation.Enums;
using NomNomzBot.Domain.Music.ValueObjects;
using NomNomzBot.Infrastructure.Dashboard.Stats;
using NomNomzBot.Infrastructure.MediaShare;
using NomNomzBot.Infrastructure.Moderation;
using NomNomzBot.Infrastructure.Rewards;
using NomNomzBot.Infrastructure.Tests.Economy;
using NSubstitute;
using Record = NomNomzBot.Domain.Platform.Entities.Record;

namespace NomNomzBot.Infrastructure.Tests.Identity;

/// <summary>
/// The queues, the held text, the song totals and the reward templates with two people who share one external id:
/// each service keeps the Kick person and the Twitch person apart.
/// </summary>
public sealed class SharedPlatformIdQueueTests
{
    private static ModerationQueueService QueueOf(
        SharedPlatformIdFixture people,
        IModerationService actions
    ) =>
        new(
            people.Db,
            people.Users,
            Substitute.For<ITwitchModerationApi>(),
            actions,
            people.Bus,
            TimeProvider.System,
            NullLogger<ModerationQueueService>.Instance
        );

    private static Task<Result<Guid>> HoldKickLineAsync(
        SharedPlatformIdFixture people,
        IModerationService actions
    ) =>
        QueueOf(people, actions)
            .EnqueueHeldMessageAsync(
                SharedPlatformIdFixture.Channel,
                "kick-message",
                SharedPlatformIdFixture.SharedId,
                SharedPlatformIdFixture.KickLogin,
                "held words",
                "filter",
                source: ModerationQueueSource.ChatFilter,
                provider: AuthEnums.Platform.Kick
            );

    private static Record Song(string platform, string track) =>
        new()
        {
            BroadcasterId = SharedPlatformIdFixture.Channel,
            Provider = platform,
            UserId = SharedPlatformIdFixture.SharedId,
            RecordType = SongRequestHistory.RecordType,
            Data = JsonSerializer.Serialize(
                new SongRequestHistory(track, "Title", "Artist", null, "spotify"),
                new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase }
            ),
            CreatedAt = DateTime.UtcNow,
        };

    [Fact]
    public async Task A_held_kick_line_is_stored_for_the_kick_person()
    {
        using SharedPlatformIdFixture people = await SharedPlatformIdFixture.CreateAsync();

        await HoldKickLineAsync(people, Substitute.For<IModerationService>());

        ModerationQueueItem row = await people.Db.ModerationQueueItems.AsNoTracking().SingleAsync();
        row.Provider.Should().Be(AuthEnums.Platform.Kick);
        row.TargetUserId.Should().Be(await people.KickPersonAsync());
        await people.AssertTwitchPersonUnchangedAsync();
    }

    [Fact]
    public async Task A_ban_from_the_queue_on_a_kick_line_never_bans_the_twitch_person()
    {
        using SharedPlatformIdFixture people = await SharedPlatformIdFixture.CreateAsync();
        IModerationService actions = Substitute.For<IModerationService>();
        Result<Guid> held = await HoldKickLineAsync(people, actions);

        Result<ResolveModerationQueueItemResultDto> resolved = await QueueOf(people, actions)
            .ResolveAsync(
                SharedPlatformIdFixture.Channel.ToString(),
                held.Value,
                new ResolveModerationQueueItemRequest { Action = "deny", FollowUp = "ban" },
                people.TwitchPerson.ToString()
            );

        resolved.ErrorCode.Should().Be("VALIDATION_FAILED");
        actions.ReceivedCalls().Should().BeEmpty();
        (await people.Db.ModerationQueueItems.AsNoTracking().SingleAsync())
            .Status.Should()
            .Be(ModerationQueueStatus.Pending);
    }

    [Fact]
    public async Task A_held_kick_line_holds_the_kick_persons_text_only()
    {
        using SharedPlatformIdFixture people = await SharedPlatformIdFixture.CreateAsync();
        await HoldKickLineAsync(people, Substitute.For<IModerationService>());
        ModerationQueueItem row = await people.Db.ModerationQueueItems.SingleAsync();
        row.CreatedAt = DateTime.UtcNow;
        await people.Db.SaveChangesAsync();
        HeldTextService held = new(people.Db, TimeProvider.System);

        bool kick = await held.IsChatLineHeldAsync(
            SharedPlatformIdFixture.Channel,
            SharedPlatformIdFixture.SharedId,
            "held words",
            DateTimeOffset.UtcNow,
            platform: AuthEnums.Platform.Kick
        );
        bool twitch = await held.IsChatLineHeldAsync(
            SharedPlatformIdFixture.Channel,
            SharedPlatformIdFixture.SharedId,
            "held words",
            DateTimeOffset.UtcNow
        );

        (kick, twitch).Should().Be((true, false));
    }

    [Fact]
    public async Task A_clip_of_the_kick_person_is_stored_with_their_platform()
    {
        using SharedPlatformIdFixture people = await SharedPlatformIdFixture.CreateAsync();
        Guid kickPerson = await people.SeedKickPersonAsync();
        people.Db.MediaShareConfigs.Add(
            new() { BroadcasterId = SharedPlatformIdFixture.Channel, IsEnabled = true }
        );
        await people.Db.SaveChangesAsync();
        IMediaSourceResolver resolver = Substitute.For<IMediaSourceResolver>();
        resolver
            .ResolveAsync(
                Arg.Any<string>(),
                Arg.Any<bool>(),
                Arg.Any<bool>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(
                Result.Success(
                    new ResolvedMedia(MediaShareSourceType.TwitchClip, "Slug", "Clip", 30, null)
                )
            );
        MediaShareService media = new(
            people.Db,
            resolver,
            Substitute.For<ICurrencyAccountService>().RunningSteps<MediaShareRequest>(),
            people.Bus,
            TimeProvider.System
        );

        Result<MediaShareRequestDto> submitted = await media.SubmitAsync(
            SharedPlatformIdFixture.Channel,
            kickPerson,
            new("https://clips.twitch.tv/Slug"),
            requesterPlatform: AuthEnums.Platform.Kick
        );

        submitted.Value.RequesterDisplayName.Should().Be("Kick Person");
        MediaShareRequest row = await people.Db.MediaShareRequests.AsNoTracking().SingleAsync();
        (row.Provider, row.RequesterUserId).Should().Be((AuthEnums.Platform.Kick, kickPerson));
    }

    [Fact]
    public async Task Song_totals_count_the_two_people_apart()
    {
        using SharedPlatformIdFixture people = await SharedPlatformIdFixture.CreateAsync();
        await people.SeedKickPersonAsync();
        people.Db.Records.AddRange(
            Song(AuthEnums.Platform.Kick, "a"),
            Song(AuthEnums.Platform.Kick, "b"),
            Song(AuthEnums.Platform.Twitch, "c")
        );
        await people.Db.SaveChangesAsync();
        SongRequestersMetric metric = new(people.Db, new StreamBanFilter(people.Db));
        DateTimeOffset now = DateTimeOffset.UtcNow;
        StreamStatsDto stats = new() { Stream = new() { Id = "stream-1" } };

        await metric.ComputeIntoAsync(
            new(
                SharedPlatformIdFixture.Channel,
                "stream-1",
                now.AddHours(-1),
                null,
                now.AddHours(1),
                null,
                null,
                null
            ),
            stats
        );

        stats
            .SongRequesters!.Top.Select(person => (person.Name, person.Count))
            .Should()
            .Equal(("Kick Person", 2), ("Twitch Person", 1));
    }

    [Theory]
    [InlineData(AuthEnums.Platform.Kick, "{user}")]
    [InlineData(AuthEnums.Platform.Twitch, "rendered")]
    public async Task Only_the_twitch_person_with_the_permission_gets_a_reward_template(
        string platform,
        string expected
    )
    {
        using SharedPlatformIdFixture people = await SharedPlatformIdFixture.CreateAsync();
        await people.SeedKickPersonAsync();
        IFeatureService features = Substitute.For<IFeatureService>();
        features
            .IsFeatureEnabledAsync(
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(true);
        IViewerTemplateResolver templates = Substitute.For<IViewerTemplateResolver>();
        templates
            .ResolveViewerAsync(
                Arg.Any<string>(),
                Arg.Any<IDictionary<string, string>>(),
                Arg.Any<Guid>(),
                Arg.Any<ViewerTemplateLimits>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(new ViewerTemplateResult("rendered", ViewerTemplateRefusal.None));
        ViewerInputTemplateService service = new(
            features,
            SharedPlatformIdFixture.OnlyAuthorityIs(people.TwitchPerson),
            templates,
            Substitute.For<ITtsConfigService>(),
            Substitute.For<IBillingTierService>(),
            people.Db,
            people.Bus,
            NullLogger<ViewerInputTemplateService>.Instance
        );

        string text = await service.ResolveRewardInputAsync(
            SharedPlatformIdFixture.Channel,
            new(platform, SharedPlatformIdFixture.SharedId, null, "Someone"),
            "{user}",
            isTts: false,
            audit: false
        );

        text.Should().Be(expected);
    }
}
