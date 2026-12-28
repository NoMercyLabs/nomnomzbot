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
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Abstractions.Templating;
using NomNomzBot.Application.Chat.Services;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Analytics;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Application.Tts.Dtos;
using NomNomzBot.Application.Widgets.Services;
using NomNomzBot.Domain.Chat.Entities;
using NomNomzBot.Domain.Chat.Events;
using NomNomzBot.Domain.Chat.Interfaces;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Moderation.Entities;
using NomNomzBot.Domain.Moderation.Enums;
using NomNomzBot.Domain.Moderation.Events;
using NomNomzBot.Domain.Moderation.SpamDefense;
using NomNomzBot.Domain.Platform;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Domain.Widgets.Events;
using NomNomzBot.Infrastructure.Identity.PipelineActions;
using NomNomzBot.Infrastructure.Moderation;
using NomNomzBot.Infrastructure.Moderation.ChatSafety;
using NomNomzBot.Infrastructure.Platform.Auth;
using NomNomzBot.Infrastructure.Platform.Eventing;
using NomNomzBot.Infrastructure.Platform.Pipeline;
using NomNomzBot.Infrastructure.Platform.Pipeline.CoreActions;
using NomNomzBot.Infrastructure.Platform.Templating;
using NomNomzBot.Infrastructure.Platform.Templating.Helpers.People;
using NomNomzBot.Infrastructure.Tests.Moderation;
using NomNomzBot.Infrastructure.Tts;
using NomNomzBot.Infrastructure.Widgets.EventHandlers;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Identity;

/// <summary>
/// A Twitch person and a Kick chatter share one external id. Every place that matches the chatter's id to
/// stored rows must read the rows of the person on the chatter's own platform.
/// </summary>
public sealed class SharedPlatformIdMatchTests
{
    private static readonly DateTime Now = DateTime.UtcNow;

    [Theory]
    [InlineData(AuthEnums.Platform.Kick, false)]
    [InlineData(AuthEnums.Platform.Twitch, true)]
    public async Task The_spam_gate_reads_the_twitch_moderator_on_twitch_only(
        string provider,
        bool expected
    )
    {
        using SharedPlatformIdFixture people = await SharedPlatformIdFixture.CreateAsync();
        await people.SeedKickPersonAsync();
        await SeedModeratorAsync(people, people.TwitchPerson);

        SpamEvaluationRequest judged = await JudgedAsync(people, provider);

        judged.IsModerator.Should().Be(expected);
        judged.IsBroadcaster.Should().BeFalse();
    }

    [Fact]
    public async Task The_spam_gate_knows_a_kick_moderator()
    {
        using SharedPlatformIdFixture people = await SharedPlatformIdFixture.CreateAsync();
        await SeedModeratorAsync(people, await people.SeedKickPersonAsync());

        (await JudgedAsync(people, AuthEnums.Platform.Kick)).IsModerator.Should().BeTrue();
        (await JudgedAsync(people, AuthEnums.Platform.Twitch)).IsModerator.Should().BeFalse();
    }

    [Fact]
    public async Task The_spam_gate_knows_the_broadcaster_on_a_connected_kick_channel()
    {
        using SharedPlatformIdFixture people = await SharedPlatformIdFixture.CreateAsync();
        people.Db.PlatformConnections.Add(
            new()
            {
                ChannelId = SharedPlatformIdFixture.Channel,
                Provider = AuthEnums.Platform.Kick,
                ExternalChannelId = SharedPlatformIdFixture.SharedId,
            }
        );
        await people.Db.SaveChangesAsync();

        (await JudgedAsync(people, AuthEnums.Platform.Kick)).IsBroadcaster.Should().BeTrue();
        (await JudgedAsync(people, AuthEnums.Platform.Twitch)).IsBroadcaster.Should().BeFalse();
    }

    [Fact]
    public async Task Spam_trust_of_a_kick_chatter_ignores_the_twitch_persons_low_trust_flag()
    {
        using SharedPlatformIdFixture people = await SharedPlatformIdFixture.CreateAsync();
        people.Db.ChannelLowTrustStatuses.Add(
            new()
            {
                BroadcasterId = SharedPlatformIdFixture.Channel,
                TwitchUserId = SharedPlatformIdFixture.SharedId,
                Status = LowTrustStatuses.Restricted,
            }
        );
        await people.Db.SaveChangesAsync();

        // A VIP keeps the VIP standing unless Twitch flagged that person.
        (await TierAsync(people, AuthEnums.Platform.Kick, isVip: true))
            .Should()
            .Be(SpamTrustTier.Established);
        (await TierAsync(people, AuthEnums.Platform.Twitch, isVip: true))
            .Should()
            .NotBe(SpamTrustTier.Established);
    }

    [Theory]
    [InlineData("chat")]
    [InlineData("watch")]
    [InlineData("account")]
    public async Task Spam_trust_of_a_kick_chatter_is_not_earned_by_the_twitch_person(
        string history
    )
    {
        using SharedPlatformIdFixture people = await SharedPlatformIdFixture.CreateAsync();
        SpamTrustTier stranger = await TierAsync(people, AuthEnums.Platform.Kick, isVip: false);
        await SeedHistoryAsync(people, history);

        SpamTrustTier kick = await TierAsync(people, AuthEnums.Platform.Kick, isVip: false);
        SpamTrustTier twitch = await TierAsync(people, AuthEnums.Platform.Twitch, isVip: false);

        kick.Should().Be(stranger);
        twitch.Should().NotBe(stranger, "the seeded history must matter for the Twitch person");
    }

    [Fact]
    public async Task Chat_safety_counts_a_new_twitch_account_and_not_the_kick_chatter()
    {
        using SharedPlatformIdFixture people = await SharedPlatformIdFixture.CreateAsync();
        User person = await people.Db.Users.SingleAsync(row => row.Id == people.TwitchPerson);
        person.AccountCreatedAt = Now.AddHours(-1);
        await people.Db.SaveChangesAsync();
        ServiceCollection services = new();
        services.AddSingleton<IApplicationDbContext>(people.Db);
        using ServiceProvider provider = services.BuildServiceProvider();
        ChatSafetyMeter meter = new(TimeProvider.System);
        ChatSafetyChatLineHandler handler = new(
            meter,
            provider.GetRequiredService<IServiceScopeFactory>(),
            TimeProvider.System
        );

        await handler.HandleAsync(Line(AuthEnums.Platform.Kick), CancellationToken.None);
        int afterKick = NewAccounts(meter);
        await handler.HandleAsync(Line(AuthEnums.Platform.Twitch), CancellationToken.None);

        afterKick.Should().Be(0);
        NewAccounts(meter).Should().Be(1, "the Kick line must not use up the first Twitch line");
    }

    [Fact]
    public async Task Tts_history_names_the_twitch_person_when_a_kick_person_has_the_same_id()
    {
        using SharedPlatformIdFixture people = await SharedPlatformIdFixture.CreateAsync();
        people.Db.TtsUsageRecords.Add(
            new()
            {
                BroadcasterId = SharedPlatformIdFixture.Channel,
                UserId = SharedPlatformIdFixture.SharedId,
                Provider = "edge",
                VoiceId = "voice",
                Text = "hello",
                OccurredAt = Now,
            }
        );
        await people.Db.SaveChangesAsync();

        string? before = await HistoryNameAsync(people);
        await people.SeedKickPersonAsync();
        string? after = await HistoryNameAsync(people);

        before.Should().Be("Twitch Person");
        after.Should().Be("Twitch Person");
    }

    [Fact]
    public async Task A_held_kick_line_does_not_hold_the_twitch_persons_same_words()
    {
        using SharedPlatformIdFixture people = await SharedPlatformIdFixture.CreateAsync();
        HeldTextService held = new(people.Db, TimeProvider.System);
        people.Db.ModerationQueueItems.Add(HeldLine("kick", await people.SeedKickPersonAsync()));
        await people.Db.SaveChangesAsync();

        bool afterKickHold = await IsHeldAsync(held);
        people.Db.ModerationQueueItems.Add(HeldLine("twitch", people.TwitchPerson));
        await people.Db.SaveChangesAsync();

        afterKickHold.Should().BeFalse();
        (await IsHeldAsync(held)).Should().BeTrue();
    }

    [Fact]
    public async Task Speech_standing_of_a_kick_chatter_is_not_the_twitch_broadcasters()
    {
        using SharedPlatformIdFixture people = await SharedPlatformIdFixture.CreateAsync();
        await SeedChannelAsync(people, people.TwitchPerson);

        string kick = await StandingAsync(people, AuthEnums.Platform.Kick);
        string twitch = await StandingAsync(people, AuthEnums.Platform.Twitch);

        kick.Should().Be("viewer");
        twitch.Should().Be("broadcaster");
    }

    [Fact]
    public async Task A_template_of_an_unknown_kick_chatter_does_not_show_the_twitch_person()
    {
        using SharedPlatformIdFixture people = await SharedPlatformIdFixture.CreateAsync();
        ServiceCollection services = new();
        services.AddSingleton<IApplicationDbContext>(people.Db);
        using ServiceProvider provider = services.BuildServiceProvider();
        Dictionary<string, string> seeds = new()
        {
            ["user.id"] = SharedPlatformIdFixture.SharedId,
            ["user.name"] = SharedPlatformIdFixture.KickLogin,
            ["user.provider"] = AuthEnums.Platform.Kick,
        };

        ViewerRef? viewer = await new DbViewerDirectory().ResolveAsync(
            provider,
            ViewerSide.User,
            seeds,
            CancellationToken.None
        );

        viewer.Should().NotBeNull();
        viewer.UserId.Should().BeNull();
    }

    [Fact]
    public async Task Lookup_user_of_the_kick_chatter_finds_the_kick_person()
    {
        using SharedPlatformIdFixture people = await SharedPlatformIdFixture.CreateAsync();
        await people.SeedKickPersonAsync();
        PipelineExecutionContext run = SharedPlatformIdFixture.KickRun();

        await new LookupUserAction(people.Db).ExecuteAsync(
            run,
            new()
            {
                Type = "lookup_user",
                Parameters = new()
                {
                    ["user"] = System.Text.Json.JsonSerializer.SerializeToElement(
                        SharedPlatformIdFixture.SharedId
                    ),
                },
            }
        );

        run.Variables["user.login"].Should().Be(SharedPlatformIdFixture.KickLogin);
    }

    [Fact]
    public async Task A_kick_ban_retracts_the_kick_persons_overlay_content()
    {
        using SharedPlatformIdFixture people = await SharedPlatformIdFixture.CreateAsync();
        Guid kickPerson = await people.SeedKickPersonAsync();
        OverlayModerationRetractionHandler handler = new(
            people.Db,
            Substitute.For<IOverlayRetractionNotifier>(),
            people.Bus
        );

        await handler.HandleAsync(
            new UserBannedEvent
            {
                BroadcasterId = SharedPlatformIdFixture.Channel,
                Provider = AuthEnums.Platform.Kick,
                TargetUserId = SharedPlatformIdFixture.SharedId,
                TargetDisplayName = "Kick Person",
                ModeratorUserId = string.Empty,
            }
        );

        people
            .Bus.Published.OfType<OverlayContentRetractedEvent>()
            .Single()
            .AuthorUserId.Should()
            .Be(kickPerson);
    }

    private static async Task SeedModeratorAsync(SharedPlatformIdFixture people, Guid moderator)
    {
        people.Db.ChannelModerators.Add(
            new() { ChannelId = SharedPlatformIdFixture.Channel, UserId = moderator }
        );
        await people.Db.SaveChangesAsync();
    }

    [Fact]
    public async Task A_run_started_by_the_kick_chatter_is_recorded_under_the_kick_person()
    {
        using SharedPlatformIdFixture people = await SharedPlatformIdFixture.CreateAsync();
        Guid kickPerson = await people.SeedKickPersonAsync();
        PipelineEngine engine = new(
            people.Db,
            Substitute.For<IChannelRegistry>(),
            [new StopAction()],
            [],
            Substitute.For<ITemplateResolver>(),
            NullLogger<PipelineEngine>.Instance,
            TimeProvider.System
        );

        await engine.ExecuteAsync(
            new()
            {
                BroadcasterId = SharedPlatformIdFixture.Channel,
                PipelineJson = """{"steps":[{"action":{"type":"stop"}}]}""",
                TriggeredByUserId = SharedPlatformIdFixture.SharedId,
                TriggeredByPlatform = AuthEnums.Platform.Kick,
                TriggeredByDisplayName = "Kick Person",
            }
        );

        Guid? recorded = await people
            .Db.PipelineExecutions.IgnoreQueryFilters()
            .Select(run => run.TriggeredByUserId)
            .SingleAsync();
        recorded.Should().Be(kickPerson);
    }

    [Theory]
    [InlineData("{user.messageCount}", true, "7")]
    [InlineData("{viewer.messages}", true, "7")]
    [InlineData("{viewer.messages}", false, "0")]
    public async Task Template_counts_of_a_kick_chatter_are_never_the_twitch_persons(
        string template,
        bool isKnown,
        string expected
    )
    {
        using SharedPlatformIdFixture people = await SharedPlatformIdFixture.CreateAsync();
        IViewerAnalyticsService analytics = Substitute.For<IViewerAnalyticsService>();
        analytics
            .GetProfileAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(Result.Failure<ViewerProfileDto>("never seen", "NOT_FOUND"));
        SetMessages(analytics, people.TwitchPerson, 42);
        if (isKnown)
            SetMessages(analytics, await people.SeedKickPersonAsync(), 7);
        ServiceCollection services = new();
        services.AddSingleton<IApplicationDbContext>(people.Db);
        services.AddSingleton(analytics);
        using ServiceProvider provider = services.BuildServiceProvider();
        TemplateResolver resolver = new(
            provider.GetRequiredService<IServiceScopeFactory>(),
            Substitute.For<IChannelRegistry>(),
            NullLogger<TemplateResolver>.Instance,
            TimeProvider.System
        );

        string rendered = await resolver.ResolveAsync(
            template,
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["user.id"] = SharedPlatformIdFixture.SharedId,
                ["user.provider"] = AuthEnums.Platform.Kick,
            },
            SharedPlatformIdFixture.Channel
        );

        rendered.Should().Be(expected);
    }

    [Fact]
    public async Task An_alert_about_the_kick_chatter_is_logged_under_the_kick_person()
    {
        using SharedPlatformIdFixture people = await SharedPlatformIdFixture.CreateAsync();
        Guid kickPerson = await people.SeedKickPersonAsync();

        await new KickAlertHandler().Log(people.Db);

        Guid? logged = await people
            .Db.ChannelEvents.IgnoreQueryFilters()
            .Select(row => row.UserId)
            .SingleAsync();
        logged.Should().Be(kickPerson);
    }

    [Fact]
    public async Task A_kick_ban_is_recorded_with_the_kick_persons_name()
    {
        using SharedPlatformIdFixture people = await SharedPlatformIdFixture.CreateAsync();
        await people.SeedKickPersonAsync();
        await SeedChannelAsync(people, people.TwitchPerson, AuthEnums.Platform.Kick);
        IChatProvider chat = Substitute.For<IChatProvider>();
        chat.BanUserAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(true);

        await new PipelineModerationService(
            people.Db,
            Substitute.For<IModerationService>(),
            chat,
            Substitute.For<IActingModeratorResolverService>()
        ).BanAsync(SharedPlatformIdFixture.Channel, SharedPlatformIdFixture.SharedId, "spam");

        string data = await people
            .Db.Records.IgnoreQueryFilters()
            .Select(record => record.Data)
            .SingleAsync();
        data.Should().Contain(SharedPlatformIdFixture.KickLogin);
        data.Should().NotContain(SharedPlatformIdFixture.TwitchLogin);
    }

    private sealed record KickAlert(Guid EventId, Guid BroadcasterId) : IProviderScopedEvent
    {
        public DateTimeOffset OccurredAt => DateTimeOffset.UtcNow;
        public string Provider => AuthEnums.Platform.Kick;
    }

    private sealed class KickAlertHandler()
        : TwitchAlertHandlerBase<KickAlert>(
            Substitute.For<IServiceScopeFactory>(),
            Substitute.For<IPipelineEngine>(),
            NullLogger.Instance
        )
    {
        protected override string EventTypeKey => "channel.follow";

        protected override string? GetUserId(KickAlert @event) => SharedPlatformIdFixture.SharedId;

        protected override string? GetUserDisplayName(KickAlert @event) => "Kick Person";

        protected override Dictionary<string, string> BuildVariables(KickAlert @event) => [];

        protected override KickAlert SampleEvent(DateTimeOffset now) => new(Guid.Empty, Guid.Empty);

        public Task Log(IApplicationDbContext db) =>
            LogChannelEventAsync(
                db,
                new(Guid.CreateVersion7(), SharedPlatformIdFixture.Channel),
                SharedPlatformIdFixture.Channel,
                CancellationToken.None
            );
    }

    private static void SetMessages(IViewerAnalyticsService analytics, Guid person, long messages)
    {
        ViewerProfileDto profile = new(
            person,
            SharedPlatformIdFixture.SharedId,
            "Person",
            Now,
            null,
            TotalWatchSeconds: 0,
            TotalMessages: messages,
            TotalCommandsUsed: 0,
            TotalRedemptions: 0,
            TotalSongRequests: 0,
            IsFollower: false,
            IsSubscriber: false,
            SubTier: null,
            IsAnalyticsOptedOut: false
        );
        analytics
            .GetProfileAsync(Arg.Any<Guid>(), person, Arg.Any<CancellationToken>())
            .Returns(Result.Success(profile));
    }

    private static async Task SeedChannelAsync(
        SharedPlatformIdFixture people,
        Guid owner,
        string provider = AuthEnums.Platform.Twitch
    )
    {
        people.Db.Channels.Add(
            new()
            {
                Id = SharedPlatformIdFixture.Channel,
                OwnerUserId = owner,
                Provider = provider,
                TwitchChannelId = "channel-1",
                Name = "channel",
                NameNormalized = "channel",
            }
        );
        await people.Db.SaveChangesAsync();
    }

    private static async Task<SpamEvaluationRequest> JudgedAsync(
        SharedPlatformIdFixture people,
        string provider
    )
    {
        SpamEvaluationRequest? judged = null;
        ISpamDefenseService defense = Substitute.For<ISpamDefenseService>();
        defense
            .EvaluateAsync(
                Arg.Do<SpamEvaluationRequest>(request => judged = request),
                Arg.Any<CancellationToken>()
            )
            .Returns((SpamEvaluationResult?)null);
        SpamEnforcementExecutor executor = new(
            new ActingModeratorResolverService(people.Db, Substitute.For<IModeratorChatReaders>()),
            Substitute.For<IModerationService>(),
            Substitute.For<ITwitchModerationApi>(),
            Substitute.For<IInboundOriginModerator>(),
            ViolationEscalationDoubles.NotHandled(),
            NullLogger<SpamEnforcementExecutor>.Instance
        );
        await new ViewerTextSpamGate(
            people.Db,
            defense,
            executor,
            NullLogger<ViewerTextSpamGate>.Instance
        ).BlocksAsync(
            new(
                SharedPlatformIdFixture.Channel,
                provider,
                "source-1",
                SharedPlatformIdFixture.SharedId,
                "viewer",
                "Viewer",
                "best viewers on bigfollows . com"
            )
        );
        judged.Should().NotBeNull("the spam service must judge the text");
        return judged;
    }

    private static Task<SpamTrustTier> TierAsync(
        SharedPlatformIdFixture people,
        string provider,
        bool isVip
    )
    {
        IFollowStateService follows = Substitute.For<IFollowStateService>();
        follows
            .ResolveAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(new FollowLookup(FollowState.Unknown, null));
        return new SpamDefenseService(
            people.Db,
            TimeProvider.System,
            Substitute.For<IModerationService>(),
            new CurrentTenantService(),
            Substitute.For<ITwitchUsersApi>(),
            follows,
            new StaffMessageEchoes(people.Db, TimeProvider.System),
            new OperatorModeratedSenders(
                people.Db,
                SpamDefenseServiceTests.NoModeratedChannels(),
                new MemoryCache(new MemoryCacheOptions())
            ),
            new ActingModeratorResolverService(people.Db, Substitute.For<IModeratorChatReaders>()),
            OwnBanUndoBuilder.Over(people.Db)
        ).ResolveTrustTierAsync(
            SharedPlatformIdFixture.Channel,
            provider,
            SharedPlatformIdFixture.SharedId,
            "Viewer",
            isVip,
            isSubscriber: false
        );
    }

    private static async Task SeedHistoryAsync(SharedPlatformIdFixture people, string history)
    {
        switch (history)
        {
            case "chat":
                people.Db.ChatMessages.AddRange(
                    Enumerable.Range(1, 400).Select(day => OldLine(day))
                );
                break;
            case "watch":
                people.Db.ViewerProfiles.Add(
                    new()
                    {
                        BroadcasterId = SharedPlatformIdFixture.Channel,
                        ViewerUserId = people.TwitchPerson,
                        ViewerTwitchUserId = SharedPlatformIdFixture.SharedId,
                        TotalWatchSeconds = 3_600_000,
                    }
                );
                break;
            default:
                User person = await people.Db.Users.SingleAsync(row =>
                    row.Id == people.TwitchPerson
                );
                person.BroadcasterType = "partner";
                person.AccountCreatedAt = Now.AddYears(-8);
                break;
        }
        await people.Db.SaveChangesAsync();
    }

    private static ChatMessage OldLine(int day)
    {
        return new()
        {
            Id = $"line-{day}",
            BroadcasterId = SharedPlatformIdFixture.Channel,
            Provider = AuthEnums.Platform.Twitch,
            UserId = SharedPlatformIdFixture.SharedId,
            Username = SharedPlatformIdFixture.TwitchLogin,
            DisplayName = "Twitch Person",
            UserType = "viewer",
            Message = "hello",
            CreatedAt = Now.AddDays(-day),
        };
    }

    private static ChatMessageReceivedEvent Line(string provider) =>
        new()
        {
            BroadcasterId = SharedPlatformIdFixture.Channel,
            Provider = provider,
            MessageId = $"{provider}-line",
            UserId = SharedPlatformIdFixture.SharedId,
            UserLogin = "viewer",
            UserDisplayName = "Viewer",
            Message = "hello",
            TwitchBroadcasterId = "channel-1",
            Fragments = [],
            Badges = [],
            IsSubscriber = false,
            IsVip = false,
            IsModerator = false,
            IsBroadcaster = false,
        };

    private static int NewAccounts(ChatSafetyMeter meter) =>
        meter.Snapshot(SharedPlatformIdFixture.Channel).NewAccountsPerMinute;

    private static async Task<string?> HistoryNameAsync(SharedPlatformIdFixture people)
    {
        Result<TtsHistoryPageDto> page = await new TtsHistoryService(people.Db).ListAsync(
            SharedPlatformIdFixture.Channel,
            limit: 10,
            before: null
        );
        return page.Value.Items.Single().RequestedByName;
    }

    private static ModerationQueueItem HeldLine(string platform, Guid person) =>
        new()
        {
            BroadcasterId = SharedPlatformIdFixture.Channel,
            Provider = platform,
            TargetUserId = person,
            TargetTwitchUserId = SharedPlatformIdFixture.SharedId,
            MessageContentSnapshot = "same words",
            Status = ModerationQueueStatus.Pending,
            CreatedAt = Now,
        };

    private static Task<bool> IsHeldAsync(HeldTextService held) =>
        held.IsChatLineHeldAsync(
            SharedPlatformIdFixture.Channel,
            SharedPlatformIdFixture.SharedId,
            "same words",
            new(Now)
        );

    private static Task<string> StandingAsync(SharedPlatformIdFixture people, string provider) =>
        ViewerTtsStanding.OfAsync(
            people.Db,
            SharedPlatformIdFixture.Channel,
            provider,
            SharedPlatformIdFixture.SharedId,
            CancellationToken.None
        );
}
