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
using NomNomzBot.Application.Abstractions.Auth;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Chat.Services;
using NomNomzBot.Application.Common.Interfaces.Crypto;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Analytics;
using NomNomzBot.Application.Contracts.Authorization;
using NomNomzBot.Application.Contracts.Tts;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Application.MediaShare.Services;
using NomNomzBot.Application.Moderation.Dtos;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Application.Music.Services;
using NomNomzBot.Application.Services;
using NomNomzBot.Domain.Chat.Entities;
using NomNomzBot.Domain.Community.Events;
using NomNomzBot.Domain.Economy.Enums;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.MediaShare.Entities;
using NomNomzBot.Domain.Moderation.Entities;
using NomNomzBot.Domain.Moderation.SpamDefense;
using NomNomzBot.Domain.Rewards.Events;
using NomNomzBot.Domain.ViewerData.Entities;
using NomNomzBot.Infrastructure.Chat;
using NomNomzBot.Infrastructure.Commands.Builtins;
using NomNomzBot.Infrastructure.Economy;
using NomNomzBot.Infrastructure.Economy.EventHandlers;
using NomNomzBot.Infrastructure.EventStore;
using NomNomzBot.Infrastructure.Identity;
using NomNomzBot.Infrastructure.Identity.Builtins;
using NomNomzBot.Infrastructure.Identity.PipelineActions;
using NomNomzBot.Infrastructure.MediaShare;
using NomNomzBot.Infrastructure.MediaShare.Builtins;
using NomNomzBot.Infrastructure.MediaShare.PipelineActions;
using NomNomzBot.Infrastructure.Moderation;
using NomNomzBot.Infrastructure.Platform.Persistence;
using NomNomzBot.Infrastructure.Quotes;
using NomNomzBot.Infrastructure.Quotes.Builtins;
using NomNomzBot.Infrastructure.Tests.Gdpr;
using NomNomzBot.Infrastructure.ViewerData;
using NomNomzBot.Infrastructure.ViewerData.Builtins;
using NomNomzBot.Infrastructure.ViewerData.PipelineActions;
using NSubstitute;
using ActionDefinition = NomNomzBot.Application.Abstractions.Pipeline.ActionDefinition;

namespace NomNomzBot.Infrastructure.Tests.Identity;

/// <summary>
/// An external id is only unique together with its platform. Each test lets a Kick chatter act while a Twitch
/// person holds the same number, and proves the result landed on the Kick person.
/// </summary>
public sealed class ChatterPlatformLookupTests
{
    private const string ClipUrl = "https://www.youtube.com/watch?v=abc123";

    [Fact]
    public async Task Forgetme_from_kick_erases_the_kick_person_and_leaves_the_twitch_person_alone()
    {
        using SharedPlatformIdFixture people = await SharedPlatformIdFixture.CreateAsync();
        Guid kickPerson = await people.SeedKickPersonAsync();
        people.Db.ChatMessages.AddRange(
            Message("twitch-line", AuthEnums.Platform.Twitch),
            Message("kick-line", AuthEnums.Platform.Kick)
        );
        await people.Db.SaveChangesAsync();
        ForgetMeBuiltin forgetMe = new(
            new GdprSelfServiceExecutor(
                Erasure(people),
                people.Users,
                people.Composer,
                new(TimeProvider.System)
            )
        );

        await forgetMe.ExecuteAsync(SharedPlatformIdFixture.KickCommand());
        await forgetMe.ExecuteAsync(SharedPlatformIdFixture.KickCommand("confirm"));

        await people.AssertTwitchPersonUnchangedAsync();
        ErasureRequest request = await people.Db.ErasureRequests.AsNoTracking().SingleAsync();
        request.SubjectUserId.Should().Be(kickPerson);
        request.Status.Should().Be("completed");
        User erased = await people
            .Db.Users.AsNoTracking()
            .IgnoreQueryFilters()
            .SingleAsync(row => row.Id == kickPerson);
        erased.IsAnonymized.Should().BeTrue();
        List<string> messagesLeft = await people
            .Db.ChatMessages.IgnoreQueryFilters()
            .Select(message => message.Id)
            .ToListAsync();
        messagesLeft
            .Should()
            .Equal(["twitch-line"], "only the Kick person's own line may be deleted");
    }

    [Fact]
    public async Task Forgetme_from_twitch_leaves_the_kick_lines_with_the_same_id_alone()
    {
        using SharedPlatformIdFixture people = await SharedPlatformIdFixture.CreateAsync();
        people.Db.ChatMessages.AddRange(
            Message("twitch-line", AuthEnums.Platform.Twitch),
            Message("kick-line", AuthEnums.Platform.Kick)
        );
        await people.Db.SaveChangesAsync();

        await Erasure(people)
            .RequestErasureAsync(
                new(
                    people.TwitchPerson,
                    SharedPlatformIdFixture.Channel,
                    "self_service",
                    "deployment"
                )
            );

        List<string> messagesLeft = await people
            .Db.ChatMessages.IgnoreQueryFilters()
            .Select(message => message.Id)
            .ToListAsync();
        messagesLeft.Should().Equal(["kick-line"]);
    }

    [Fact]
    public async Task An_erased_kick_person_keeps_no_platform_account_and_comes_back_as_a_new_person()
    {
        using SharedPlatformIdFixture people = await SharedPlatformIdFixture.CreateAsync();
        Guid erasedPerson = await people.SeedKickPersonAsync();
        people.Db.UserIdentities.Add(
            new()
            {
                UserId = erasedPerson,
                Provider = AuthEnums.Platform.YouTube,
                ProviderUserId = "old-youtube",
                ProviderUsername = "old_youtube",
                DeletedAt = DateTime.UtcNow,
            }
        );
        people.Db.ChatMessages.Add(Message("kick-line", AuthEnums.Platform.Kick));
        await people.Db.SaveChangesAsync();
        int twitchIdentitiesBefore = await IdentityCountAsync(people, people.TwitchPerson);

        await Erasure(people)
            .RequestErasureAsync(
                new(erasedPerson, SharedPlatformIdFixture.Channel, "self_service", "deployment")
            );

        (await IdentityCountAsync(people, erasedPerson)).Should().Be(0);
        (await IdentityCountAsync(people, people.TwitchPerson)).Should().Be(twitchIdentitiesBefore);
        (await people.Db.ChatMessages.IgnoreQueryFilters().AnyAsync())
            .Should()
            .BeFalse("the chat lines are found through the platform account, so they go first");
        Guid returned = await people.SeedKickPersonAsync();
        returned.Should().NotBe(erasedPerson);
        User person = await people.Db.Users.SingleAsync(row => row.Id == returned);
        person.Username.Should().Be(SharedPlatformIdFixture.KickLogin);
        person.TwitchUserId.Should().BeNull();
    }

    [Theory]
    [InlineData(true, AuthEnums.Platform.Kick, 0)]
    [InlineData(true, AuthEnums.Platform.Twitch, 1)]
    [InlineData(false, AuthEnums.Platform.Kick, 0)]
    public async Task An_erased_kick_persons_history_rows_go_and_the_twitch_rows_with_the_same_number_stay(
        bool twitchPersonHoldsIt,
        string rowPlatform,
        int rowsLeft
    )
    {
        using SharedPlatformIdFixture people = await SharedPlatformIdFixture.CreateAsync();
        Guid erasedPerson = await people.SeedKickPersonAsync();
        string number = SharedPlatformIdFixture.SharedId;
        if (!twitchPersonHoldsIt)
        {
            number = "5151";
            UserIdentity kickAccount = await people.Db.UserIdentities.SingleAsync(identity =>
                identity.UserId == erasedPerson
            );
            kickAccount.ProviderUserId = number;
        }
        people.Db.Records.Add(
            new()
            {
                BroadcasterId = SharedPlatformIdFixture.Channel,
                RecordType = "song_request",
                Data = "{}",
                UserId = number,
                Provider = rowPlatform,
            }
        );
        await people.Db.SaveChangesAsync();

        await Erasure(people)
            .RequestErasureAsync(
                new(erasedPerson, SharedPlatformIdFixture.Channel, "self_service", "deployment")
            );

        (await people.Db.Records.IgnoreQueryFilters().CountAsync()).Should().Be(rowsLeft);
    }

    [Theory]
    [InlineData(AuthEnums.Platform.Kick, false)]
    [InlineData(AuthEnums.Platform.Kick, true)]
    [InlineData(AuthEnums.Platform.Twitch, false)]
    [InlineData(AuthEnums.Platform.Twitch, true)]
    public async Task Erasure_after_an_unlink_takes_the_rows_from_before_it_and_leaves_the_next_holder_alone(
        string platform,
        bool relinkedToSomeoneElse
    )
    {
        using SharedPlatformIdFixture people = await SharedPlatformIdFixture.CreateAsync();
        const string number = "5151";
        DateTime unlinkedAt = DateTime.UtcNow.AddDays(-2);
        Guid erasedPerson = await SeedHolderAsync(people, number, platform);
        UserIdentity unlinked = await people.Db.UserIdentities.SingleAsync(identity =>
            identity.UserId == erasedPerson
        );
        unlinked.DeletedAt = unlinkedAt;
        await people.Db.SaveChangesAsync();
        AddHistory(people, "before-unlink", number, platform, unlinkedAt.AddDays(-1));
        if (relinkedToSomeoneElse)
        {
            Guid nextHolder = await people.SeedKickPersonAsync();
            people.Db.UserIdentities.Add(
                new()
                {
                    UserId = nextHolder,
                    Provider = platform,
                    ProviderUserId = number,
                    ProviderUsername = "next_holder",
                    LinkedAt = unlinkedAt.AddHours(1),
                }
            );
            // One account per platform: the next holder's own Kick account makes room.
            if (platform == AuthEnums.Platform.Kick)
                await people
                    .Db.UserIdentities.Where(identity =>
                        identity.UserId == nextHolder && identity.ProviderUserId != number
                    )
                    .ExecuteDeleteAsync();
            AddHistory(people, "after-relink", number, platform, unlinkedAt.AddDays(1));
        }
        await people.Db.SaveChangesAsync();

        await Erasure(people)
            .RequestErasureAsync(
                new(erasedPerson, SharedPlatformIdFixture.Channel, "self_service", "deployment")
            );

        string[] expected = relinkedToSomeoneElse ? ["after-relink"] : [];
        List<string> messagesLeft = await people
            .Db.ChatMessages.IgnoreQueryFilters()
            .Select(message => message.Id)
            .ToListAsync();
        messagesLeft.Should().Equal(expected);
        List<string> recordsLeft = await people
            .Db.Records.IgnoreQueryFilters()
            .Select(record => record.Data)
            .ToListAsync();
        recordsLeft.Should().Equal(expected);
    }

    private static async Task<Guid> SeedHolderAsync(
        SharedPlatformIdFixture people,
        string number,
        string platform
    )
    {
        Result<UserDto> holder = await people.Users.GetOrCreateAsync(
            number,
            "first_holder",
            "First Holder",
            platform
        );
        return Guid.Parse(holder.Value.Id);
    }

    private static void AddHistory(
        SharedPlatformIdFixture people,
        string name,
        string number,
        string platform,
        DateTime writtenAt
    )
    {
        ChatMessage message = Message(name, platform);
        message.UserId = number;
        message.CreatedAt = writtenAt;
        people.Db.ChatMessages.Add(message);
        people.Db.Records.Add(
            new()
            {
                BroadcasterId = SharedPlatformIdFixture.Channel,
                RecordType = "song_request",
                Data = name,
                UserId = number,
                Provider = platform,
                CreatedAt = writtenAt,
            }
        );
    }

    private static Task<int> IdentityCountAsync(SharedPlatformIdFixture people, Guid person) =>
        people
            .Db.UserIdentities.IgnoreQueryFilters()
            .CountAsync(identity => identity.UserId == person);

    [Fact]
    public async Task Permit_from_kick_does_not_use_the_twitch_moderators_right()
    {
        using SharedPlatformIdFixture people = await SharedPlatformIdFixture.CreateAsync();
        IPermitService permits = Substitute.For<IPermitService>();
        ITwitchUsersApi twitchUsers = Substitute.For<ITwitchUsersApi>();
        twitchUsers
            .GetUsersByLoginsAsync(Arg.Any<IReadOnlyList<string>>(), Arg.Any<CancellationToken>())
            .Returns(Result.Failure<IReadOnlyList<TwitchUser>>("offline", "UNAVAILABLE"));
        PermitBuiltin permit = new(
            permits,
            people.Users,
            SharedPlatformIdFixture.OnlyAuthorityIs(people.TwitchPerson),
            twitchUsers,
            TimeProvider.System,
            people.Composer,
            new MentionTargetResolver(people.Db),
            Substitute.For<IMusicService>()
        );

        Result<string> reply = await permit.ExecuteAsync(
            SharedPlatformIdFixture.KickCommand("@someone quotes:write")
        );

        reply.Value.Should().Contain("not allowed");
        await people.KickPersonAsync();
        await people.AssertTwitchPersonUnchangedAsync();
    }

    [Fact]
    public async Task Music_moderation_from_kick_does_not_use_the_twitch_moderators_right()
    {
        using SharedPlatformIdFixture people = await SharedPlatformIdFixture.CreateAsync();
        MusicModerationGate gate = new(
            people.Users,
            SharedPlatformIdFixture.OnlyAuthorityIs(people.TwitchPerson)
        );

        bool allowed = await gate.IsAllowedAsync(SharedPlatformIdFixture.KickCommand());

        allowed.Should().BeFalse("the right belongs to the Twitch person");
        await people.AssertTwitchPersonUnchangedAsync();
    }

    [Fact]
    public async Task Quote_add_from_kick_does_not_use_the_twitch_moderators_right()
    {
        using SharedPlatformIdFixture people = await SharedPlatformIdFixture.CreateAsync();
        QuoteBuiltin quote = await QuoteCommandAsync(people, people.TwitchPerson);

        await quote.ExecuteAsync(SharedPlatformIdFixture.KickCommand("add hello there"));

        (await people.Db.Quotes.CountAsync()).Should().Be(0);
        await people.AssertTwitchPersonUnchangedAsync();
    }

    [Fact]
    public async Task Quote_add_from_kick_uses_the_kick_persons_own_right()
    {
        using SharedPlatformIdFixture people = await SharedPlatformIdFixture.CreateAsync();
        Guid kickPerson = await people.SeedKickPersonAsync();
        QuoteBuiltin quote = await QuoteCommandAsync(people, kickPerson);

        await quote.ExecuteAsync(SharedPlatformIdFixture.KickCommand("add hello there"));

        (await people.Db.Quotes.Select(added => added.Text).ToListAsync())
            .Should()
            .Equal("hello there");
        await people.AssertTwitchPersonUnchangedAsync();
    }

    private static async Task<QuoteBuiltin> QuoteCommandAsync(
        SharedPlatformIdFixture people,
        Guid authority
    )
    {
        people.Db.Channels.Add(
            new()
            {
                Id = SharedPlatformIdFixture.Channel,
                OwnerUserId = Guid.CreateVersion7(),
                TwitchChannelId = "12345",
                Name = "teststreamer",
                NameNormalized = "teststreamer",
            }
        );
        await people.Db.SaveChangesAsync();
        return new(
            new QuoteService(
                people.Db,
                new TenantSequenceAllocator(people.Db),
                new UnitOfWork(people.Db),
                people.Bus,
                TimeProvider.System
            ),
            people.Users,
            SharedPlatformIdFixture.OnlyAuthorityIs(authority),
            Substitute.For<ITtsDispatchService>(),
            people.Composer
        );
    }

    [Fact]
    public async Task Points_from_kick_reads_the_kick_persons_wallet()
    {
        using SharedPlatformIdFixture people = await SharedPlatformIdFixture.CreateAsync();
        await SeedTwitchWalletAsync(people);
        PointsBuiltin points = new(
            people.Wallets,
            new CurrencyConfigService(people.Db, TimeProvider.System, people.Bus),
            people.Users,
            people.Composer
        );

        Result<string> reply = await points.ExecuteAsync(SharedPlatformIdFixture.KickCommand());

        reply.Value.Should().NotBeEmpty().And.NotContain("777");
        await people.AssertTwitchPersonUnchangedAsync();
    }

    [Fact]
    public async Task Stats_from_kick_reads_the_kick_persons_numbers()
    {
        using SharedPlatformIdFixture people = await SharedPlatformIdFixture.CreateAsync();
        await SeedTwitchWalletAsync(people);
        IViewerAnalyticsService analytics = Substitute.For<IViewerAnalyticsService>();
        analytics
            .GetProfileAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(Result.Failure<ViewerProfileDto>("none", "NOT_FOUND"));
        analytics
            .GetStreakAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(Result.Failure<WatchStreakDto>("none", "NOT_FOUND"));
        StatsBuiltin stats = new(
            analytics,
            people.Wallets,
            people.Users,
            people.Db,
            people.Composer,
            new MentionTargetResolver(people.Db)
        );

        Result<string> reply = await stats.ExecuteAsync(SharedPlatformIdFixture.KickCommand());

        reply.Value.Should().Contain("Kick Person").And.Contain("0 points").And.NotContain("777");
        await people.AssertTwitchPersonUnchangedAsync();
    }

    [Theory]
    [InlineData("media")]
    [InlineData("play")]
    [InlineData("submit_media")]
    public async Task A_media_request_from_kick_belongs_to_the_kick_person(string entryPoint)
    {
        using SharedPlatformIdFixture people = await SharedPlatformIdFixture.CreateAsync();
        MediaShareService media = await MediaAsync(people);

        switch (entryPoint)
        {
            case "media":
                await new MediaBuiltin(media, people.Users, people.Composer).ExecuteAsync(
                    SharedPlatformIdFixture.KickCommand(ClipUrl)
                );
                break;
            case "play":
                await new PlayBuiltin(media, people.Users, people.Composer).ExecuteAsync(
                    SharedPlatformIdFixture.KickCommand(ClipUrl)
                );
                break;
            default:
                await new SubmitMediaAction(
                    media,
                    people.Users,
                    TestTemplateResolver.Create()
                ).ExecuteAsync(
                    SharedPlatformIdFixture.KickRun(),
                    Action("submit_media", ("url", ClipUrl))
                );
                break;
        }

        MediaShareRequest request = await people.Db.MediaShareRequests.SingleAsync();
        request.RequesterUserId.Should().Be(await people.KickPersonAsync());
        await people.AssertTwitchPersonUnchangedAsync();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("{user.id}")]
    public async Task Viewer_data_from_kick_is_stored_on_the_kick_person(string? target)
    {
        using SharedPlatformIdFixture people = await SharedPlatformIdFixture.CreateAsync();
        ActionDefinition action = (target is null) switch
        {
            true => Action("set_viewer_data", ("key", "deaths"), ("value", "3")),
            false => Action(
                "set_viewer_data",
                ("key", "deaths"),
                ("value", "3"),
                ("target", target)
            ),
        };

        ActionResult result = await SetViewerData(people)
            .ExecuteAsync(SharedPlatformIdFixture.KickRun(), action);

        result.Succeeded.Should().BeTrue();
        ViewerDatum stored = await people.Db.ViewerData.SingleAsync();
        stored.ViewerUserId.Should().Be(await people.KickPersonAsync());
        await people.AssertTwitchPersonUnchangedAsync();
    }

    [Fact]
    public async Task Viewer_data_for_a_mentioned_twitch_person_still_lands_on_the_twitch_person()
    {
        using SharedPlatformIdFixture people = await SharedPlatformIdFixture.CreateAsync();

        await SetViewerData(people)
            .ExecuteAsync(
                SharedPlatformIdFixture.KickRun(
                    ("target", "Twitch Person"),
                    ("target.id", SharedPlatformIdFixture.SharedId),
                    ("target.name", SharedPlatformIdFixture.TwitchLogin)
                ),
                Action(
                    "set_viewer_data",
                    ("key", "deaths"),
                    ("value", "3"),
                    ("target", "{target.id}")
                )
            );

        ViewerDatum stored = await people.Db.ViewerData.SingleAsync();
        stored.ViewerUserId.Should().Be(people.TwitchPerson);
    }

    [Fact]
    public async Task Whitelist_from_kick_does_not_use_the_twitch_broadcasters_right()
    {
        using SharedPlatformIdFixture people = await SharedPlatformIdFixture.CreateAsync();

        ActionResult result = await Whitelist(people, people.TwitchPerson)
            .ExecuteAsync(
                SharedPlatformIdFixture.KickRun(("target.id", "9001"), ("target.name", "friend")),
                Action("whitelist", ("standing", "vip"))
            );

        result.Succeeded.Should().BeFalse();
        (await people.Db.ChannelCommunityStandings.CountAsync()).Should().Be(0);
        await people.AssertTwitchPersonUnchangedAsync();
    }

    [Fact]
    public async Task Whitelist_of_the_kick_chatter_lands_on_the_kick_person()
    {
        using SharedPlatformIdFixture people = await SharedPlatformIdFixture.CreateAsync();
        Guid kickPerson = await people.SeedKickPersonAsync();

        ActionResult result = await Whitelist(people, kickPerson)
            .ExecuteAsync(
                SharedPlatformIdFixture.KickRun(),
                Action("whitelist", ("standing", "vip"), ("target_variable", "user.id"))
            );

        result.Succeeded.Should().BeTrue();
        ChannelCommunityStanding standing = await people.Db.ChannelCommunityStandings.SingleAsync();
        standing.UserId.Should().Be(kickPerson);
        await people.AssertTwitchPersonUnchangedAsync();
    }

    [Fact]
    public async Task Permit_action_from_kick_does_not_use_the_twitch_moderators_right()
    {
        using SharedPlatformIdFixture people = await SharedPlatformIdFixture.CreateAsync();
        IPermitService permits = Permits();

        ActionResult result = await Permit(people, permits, people.TwitchPerson)
            .ExecuteAsync(
                SharedPlatformIdFixture.KickRun(("target.id", "9001"), ("target.name", "friend")),
                Action("permit", ("role_or_capability", "quotes:write"))
            );

        result.Succeeded.Should().BeFalse();
        permits.ReceivedCalls().Should().BeEmpty();
        await people.AssertTwitchPersonUnchangedAsync();
    }

    [Fact]
    public async Task Permit_action_for_the_kick_chatter_grants_to_the_kick_person()
    {
        using SharedPlatformIdFixture people = await SharedPlatformIdFixture.CreateAsync();
        Guid kickPerson = await people.SeedKickPersonAsync();
        IPermitService permits = Permits();

        await Permit(people, permits, kickPerson)
            .ExecuteAsync(
                SharedPlatformIdFixture.KickRun(),
                Action(
                    "permit",
                    ("role_or_capability", "quotes:write"),
                    ("target_variable", "user.id")
                )
            );

        await permits
            .Received(1)
            .GrantCapabilityAsync(
                SharedPlatformIdFixture.Channel,
                kickPerson,
                "quotes:write",
                kickPerson,
                Arg.Any<DateTime?>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            );
        await people.AssertTwitchPersonUnchangedAsync();
    }

    [Fact]
    public async Task A_held_kick_message_names_the_kick_person_and_cannot_ban_the_twitch_person()
    {
        using SharedPlatformIdFixture people = await SharedPlatformIdFixture.CreateAsync();
        IModerationService actions = Substitute.For<IModerationService>();
        actions
            .BanAsync(
                Arg.Any<string>(),
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string?>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Failure<ModerationActionResult>("not reached", "TEST"));
        ModerationQueueService queue = new(
            people.Db,
            people.Users,
            Substitute.For<ITwitchModerationApi>(),
            actions,
            people.Bus,
            TimeProvider.System,
            NullLogger<ModerationQueueService>.Instance
        );
        IInboundOriginModerator origin = Substitute.For<IInboundOriginModerator>();
        origin
            .DeleteMessageAsync(
                SharedPlatformIdFixture.Channel,
                AuthEnums.Platform.Kick,
                "kick-line",
                Arg.Any<CancellationToken>()
            )
            .Returns(InboundModerationOutcome.Done());
        AccountAgeGateExecutor gate = new(
            Substitute.For<ITwitchModerationApi>(),
            Substitute.For<IActingModeratorResolverService>(),
            queue,
            origin,
            NullLogger<AccountAgeGateExecutor>.Instance
        );

        await gate.ExecuteAsync(
            SharedPlatformIdFixture.Channel,
            AuthEnums.Platform.Kick,
            "kick-line",
            SharedPlatformIdFixture.SharedId,
            SharedPlatformIdFixture.KickLogin,
            "buy followers",
            new(SpamOutcome.DeleteAndQueue, SpamOutcome.DeleteAndQueue, false, "gate"),
            new(AccountAgeGateKind.AccountTooYoung, true, "Account younger than 7 days.")
        );

        ModerationQueueItem item = await people.Db.ModerationQueueItems.SingleAsync();
        item.TargetUserId.Should().Be(await people.KickPersonAsync());
        await people.AssertTwitchPersonUnchangedAsync();

        Result<ResolveModerationQueueItemResultDto> resolved = await queue.ResolveAsync(
            SharedPlatformIdFixture.Channel.ToString(),
            item.Id,
            new() { Action = "deny", FollowUp = "ban" },
            Guid.CreateVersion7().ToString()
        );

        resolved.IsFailure.Should().BeTrue();
        actions.ReceivedCalls().Should().BeEmpty("a Twitch ban would hit the Twitch person");
    }

    [Theory]
    [InlineData(EarningSource.Follow)]
    [InlineData(EarningSource.Subscription)]
    [InlineData(EarningSource.GiftSubscription)]
    [InlineData(EarningSource.Cheer)]
    public async Task A_kick_event_pays_the_kick_person(EarningSource source)
    {
        using SharedPlatformIdFixture people = await SharedPlatformIdFixture.CreateAsync();
        people.Db.CurrencyConfigs.Add(
            new() { BroadcasterId = SharedPlatformIdFixture.Channel, IsEnabled = true }
        );
        people.Db.EarningRules.Add(
            new()
            {
                BroadcasterId = SharedPlatformIdFixture.Channel,
                Source = source,
                IsEnabled = true,
                Rate = 100,
            }
        );
        await people.Db.SaveChangesAsync();
        EngagementEarningHandler handler = new(
            new CurrencyEarningService(people.Db, people.Wallets, people.Bus, TimeProvider.System),
            people.Users
        );

        await PublishKickEventAsync(handler, source);

        List<Guid> paid = await people
            .Db.CurrencyLedgerEntries.Where(entry =>
                entry.SourceType == CurrencyLedgerSourceType.EarningRule
            )
            .Select(entry => entry.ViewerUserId)
            .ToListAsync();
        paid.Should().Equal(await people.KickPersonAsync());
        await people.AssertTwitchPersonUnchangedAsync();
    }

    [Fact]
    public async Task A_kick_resub_pays_the_kick_person()
    {
        using SharedPlatformIdFixture people = await SharedPlatformIdFixture.CreateAsync();
        EngagementEarningHandler handler = new(
            new CurrencyEarningService(people.Db, people.Wallets, people.Bus, TimeProvider.System),
            people.Users
        );

        await handler.HandleAsync(
            new ResubscriptionEvent
            {
                BroadcasterId = SharedPlatformIdFixture.Channel,
                Provider = AuthEnums.Platform.Kick,
                UserId = SharedPlatformIdFixture.SharedId,
                UserDisplayName = "Kick Person",
                UserLogin = SharedPlatformIdFixture.KickLogin,
                Tier = "1000",
                CumulativeMonths = 7,
                StreakMonths = 3,
            }
        );

        await people.KickPersonAsync();
        await people.AssertTwitchPersonUnchangedAsync();
    }

    private static Task PublishKickEventAsync(
        EngagementEarningHandler handler,
        EarningSource source
    ) =>
        source switch
        {
            EarningSource.Follow => handler.HandleAsync(
                new FollowEvent
                {
                    BroadcasterId = SharedPlatformIdFixture.Channel,
                    Provider = AuthEnums.Platform.Kick,
                    UserId = SharedPlatformIdFixture.SharedId,
                    UserDisplayName = "Kick Person",
                    UserLogin = SharedPlatformIdFixture.KickLogin,
                    FollowedAt = DateTimeOffset.UnixEpoch,
                }
            ),
            EarningSource.Subscription => handler.HandleAsync(
                new NewSubscriptionEvent
                {
                    BroadcasterId = SharedPlatformIdFixture.Channel,
                    Provider = AuthEnums.Platform.Kick,
                    UserId = SharedPlatformIdFixture.SharedId,
                    UserDisplayName = "Kick Person",
                    Tier = "1000",
                }
            ),
            EarningSource.GiftSubscription => handler.HandleAsync(
                new GiftSubscriptionEvent
                {
                    BroadcasterId = SharedPlatformIdFixture.Channel,
                    Provider = AuthEnums.Platform.Kick,
                    GifterUserId = SharedPlatformIdFixture.SharedId,
                    GifterDisplayName = "Kick Person",
                    Tier = "1000",
                    GiftCount = 2,
                    IsAnonymous = false,
                    Recipients = [],
                }
            ),
            _ => handler.HandleAsync(
                new CheerEvent
                {
                    BroadcasterId = SharedPlatformIdFixture.Channel,
                    Provider = AuthEnums.Platform.Kick,
                    UserId = SharedPlatformIdFixture.SharedId,
                    UserDisplayName = "Kick Person",
                    Bits = 100,
                    Message = "kicks",
                    IsAnonymous = false,
                }
            ),
        };

    private static ChatMessage Message(string id, string provider) =>
        new()
        {
            Id = id,
            BroadcasterId = SharedPlatformIdFixture.Channel,
            Provider = provider,
            UserId = SharedPlatformIdFixture.SharedId,
            Username = "chatter",
            DisplayName = "Chatter",
            UserType = "viewer",
            Message = "hello",
        };

    private static ActionDefinition Action(
        string type,
        params (string Key, string Value)[] parameters
    ) =>
        new()
        {
            Type = type,
            Parameters = parameters.ToDictionary(
                parameter => parameter.Key,
                parameter => JsonSerializer.SerializeToElement(parameter.Value)
            ),
        };

    private static SetViewerDataAction SetViewerData(SharedPlatformIdFixture people) =>
        new(
            new ViewerDataService(people.Db, TimeProvider.System),
            people.Users,
            people.Db,
            TestTemplateResolver.Create(),
            new MentionTargetResolver(people.Db)
        );

    private static WhitelistAction Whitelist(SharedPlatformIdFixture people, Guid broadcaster) =>
        new(
            new CommunityStandingService(people.Db, people.Bus, TimeProvider.System),
            people.Users,
            SharedPlatformIdFixture.OnlyAuthorityIs(broadcaster)
        );

    private static PermitAction Permit(
        SharedPlatformIdFixture people,
        IPermitService permits,
        Guid moderator
    ) =>
        new(
            permits,
            people.Users,
            SharedPlatformIdFixture.OnlyAuthorityIs(moderator),
            TimeProvider.System
        );

    private static IPermitService Permits()
    {
        IPermitService permits = Substitute.For<IPermitService>();
        permits
            .GrantCapabilityAsync(
                Arg.Any<Guid>(),
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<Guid>(),
                Arg.Any<DateTime?>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Failure<PermitGrantDto>("recorded only", "TEST"));
        permits.ClearReceivedCalls();
        return permits;
    }

    private static async Task<MediaShareService> MediaAsync(SharedPlatformIdFixture people)
    {
        people.Db.MediaShareConfigs.Add(
            new()
            {
                Id = Guid.CreateVersion7(),
                BroadcasterId = SharedPlatformIdFixture.Channel,
                IsEnabled = true,
            }
        );
        await people.Db.SaveChangesAsync();
        IMediaSourceResolver sources = Substitute.For<IMediaSourceResolver>();
        sources
            .ResolveAsync(
                Arg.Any<string>(),
                Arg.Any<bool>(),
                Arg.Any<bool>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(
                Result.Success(
                    new ResolvedMedia("youtube", "abc123", "A video", 30, ThumbnailUrl: null)
                )
            );
        return new(people.Db, sources, people.Wallets, people.Bus, TimeProvider.System);
    }

    private static async Task SeedTwitchWalletAsync(SharedPlatformIdFixture people)
    {
        people.Db.CurrencyConfigs.Add(
            new() { BroadcasterId = SharedPlatformIdFixture.Channel, IsEnabled = true }
        );
        people.Db.CurrencyAccounts.Add(
            new()
            {
                BroadcasterId = SharedPlatformIdFixture.Channel,
                ViewerUserId = people.TwitchPerson,
                ViewerTwitchUserId = SharedPlatformIdFixture.SharedId,
                Balance = 777,
            }
        );
        await people.Db.SaveChangesAsync();
    }

    private static ErasureService Erasure(SharedPlatformIdFixture people)
    {
        ITokenProtector protector = AuthTestBuilder.RealTokenProtector(
            people.Db,
            out ISubjectKeyService subjectKeys
        );
        return new(
            people.Db,
            new UnitOfWork(people.Db),
            new IntegrationTokenVault(
                people.Db,
                protector,
                subjectKeys,
                new NoopScopeGrantService(),
                people.Bus,
                TimeProvider.System,
                NullLogger<IntegrationTokenVault>.Instance
            ),
            subjectKeys,
            new ConsentService(
                people.Db,
                people.Bus,
                TimeProvider.System,
                NullLogger<ConsentService>.Instance
            ),
            Substitute.For<ISessionRevocationService>(),
            people.Bus,
            [],
            people.RunOnceGuard,
            TimeProvider.System,
            NullLogger<ErasureService>.Instance
        );
    }
}
