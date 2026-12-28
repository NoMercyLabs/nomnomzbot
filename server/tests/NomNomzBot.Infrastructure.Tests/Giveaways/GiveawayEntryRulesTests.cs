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

using System.Data.Common;
using System.Text.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using NomNomzBot.Application.Abstractions.Auth;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Economy.Services;
using NomNomzBot.Application.Giveaways.Dtos;
using NomNomzBot.Application.Giveaways.Services;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Domain.Chat.Events;
using NomNomzBot.Domain.Giveaways.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Moderation.Entities;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Analytics;
using NomNomzBot.Infrastructure.Giveaways;
using NomNomzBot.Infrastructure.Giveaways.EventHandlers;
using NomNomzBot.Infrastructure.Giveaways.PipelineActions;
using NomNomzBot.Infrastructure.Tests.Economy;
using NomNomzBot.Infrastructure.Tests.Identity;
using NomNomzBot.Infrastructure.Tests.Persistence;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Giveaways;

/// <summary>
/// Who gets into a giveaway, and who can win it, on every platform of one streamer: the real listener, pipeline
/// steps and service over one database.
/// </summary>
public sealed class GiveawayEntryRulesTests
{
    private const string Kick = AuthEnums.Platform.Kick;
    private const string Twitch = AuthEnums.Platform.Twitch;
    private const string YouTube = AuthEnums.Platform.YouTube;

    private static readonly Guid Streamer = Guid.Parse("0193d000-0000-7000-8000-000000000001");
    private static readonly Guid Main = Guid.Parse("0193d000-0000-7000-8000-0000000000a1");
    private static readonly Guid KickChannel = Guid.Parse("0193d000-0000-7000-8000-0000000000a2");
    private static readonly Guid YouTubeChannel = Guid.Parse(
        "0193d000-0000-7000-8000-0000000000a3"
    );
    private static readonly Guid OtherStreamer = Guid.Parse("0193d000-0000-7000-8000-000000000002");
    private static readonly Guid OtherMain = Guid.Parse("0193d000-0000-7000-8000-0000000000b1");
    private static readonly Guid OtherKick = Guid.Parse("0193d000-0000-7000-8000-0000000000b2");

    private readonly FakeTimeProvider _clock = new(new(2026, 12, 24, 12, 0, 0, TimeSpan.Zero));
    private readonly string _databaseName = Guid.NewGuid().ToString();
    private readonly AuthDbContext _db;
    private readonly IAgeConsentService _ageConsent = Substitute.For<IAgeConsentService>();
    private readonly ServiceProvider _services;
    private readonly GiveawayService _giveaways;
    private readonly GiveawayKeywordListener _listener;

    public GiveawayEntryRulesTests()
    {
        _db = AuthTestBuilder.NewContext(_databaseName);
        AddChannel(Main, Streamer, Twitch, "tw-main");
        AddChannel(KickChannel, Streamer, Kick, "kick-main");
        AddChannel(YouTubeChannel, Streamer, YouTube, "yt-main");
        AddChannel(OtherMain, OtherStreamer, Twitch, "tw-other");
        AddChannel(OtherKick, OtherStreamer, Kick, "kick-other");
        _db.SaveChanges();

        _ageConsent
            .HasGrantedAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success(true));
        _giveaways = ServiceOver(_db);
        _services = new ServiceCollection()
            .AddSingleton<IApplicationDbContext>(_db)
            .AddSingleton<IGiveawayService>(_giveaways)
            .AddSingleton<IUserService>(provider =>
                AuthTestBuilder.UserService(
                    _db,
                    Substitute.For<ICurrentUserService>(),
                    provider.GetRequiredService<IServiceScopeFactory>()
                )
            )
            .BuildServiceProvider();
        _listener = new(
            _services.GetRequiredService<IServiceScopeFactory>(),
            _services.GetRequiredService<IUserService>(),
            Substitute.For<IChannelRegistry>(),
            NullLogger<GiveawayKeywordListener>.Instance
        );
    }

    private GiveawayService ServiceOver(AuthDbContext db) =>
        new(
            db,
            new PassThroughUnitOfWork(),
            new RecordingEventBus(),
            Substitute.For<ICurrencyAccountService>().RunningSteps<GiveawayEntry>(),
            ReservingFulfillment(),
            _ageConsent,
            _clock,
            NullLogger<GiveawayService>.Instance
        );

    private static IGiveawayFulfillment ReservingFulfillment()
    {
        IGiveawayFulfillment fulfillment = Substitute.For<IGiveawayFulfillment>();
        fulfillment
            .ReserveAsync(
                Arg.Any<Giveaway>(),
                Arg.Any<GiveawayWinner>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success());
        return fulfillment;
    }

    // ── The keyword ──

    [Fact]
    public async Task The_keyword_enters_the_open_giveaway_when_an_older_drawn_one_has_the_same_keyword()
    {
        AddGiveaway(GiveawayStatus.Drawn);
        Giveaway open = AddGiveaway(GiveawayStatus.Open);
        Guid viewer = AddViewer((Twitch, "111"));

        await _listener.HandleAsync(Chat(Main, Twitch, "111", "!win"));

        GiveawayEntry entry = _db.GiveawayEntries.Should().ContainSingle().Subject;
        entry.GiveawayId.Should().Be(open.Id);
        entry.ViewerUserId.Should().Be(viewer);
    }

    [Fact]
    public async Task A_drawn_winner_claims_the_prize_while_the_next_giveaway_is_open()
    {
        AddGiveaway(GiveawayStatus.Open);
        Giveaway drawn = AddGiveaway(GiveawayStatus.Drawn, claimWindowMinutes: 10);
        AddDrawnWinner(drawn, AddViewer((Twitch, "111")));

        await _listener.HandleAsync(Chat(Main, Twitch, "111", "I am here"));

        _db.GiveawayWinners.Single().Status.Should().Be(GiveawayWinnerStatus.Claimed);
        _db.GiveawayEntries.Should().BeEmpty();
    }

    [Fact]
    public async Task A_drawn_winner_claims_the_prize_from_the_streamers_kick_chat()
    {
        Giveaway drawn = AddGiveaway(GiveawayStatus.Drawn, claimWindowMinutes: 10);
        AddDrawnWinner(drawn, AddViewer((Kick, "kick-1")));

        await _listener.HandleAsync(Chat(KickChannel, Kick, "kick-1", "I am here"));

        _db.GiveawayWinners.Single().Status.Should().Be(GiveawayWinnerStatus.Claimed);
    }

    [Theory]
    [InlineData(Kick)]
    [InlineData(YouTube)]
    public async Task The_keyword_on_another_platform_enters_the_streamers_giveaway(string platform)
    {
        Giveaway open = AddGiveaway(GiveawayStatus.Open);
        Guid viewer = AddViewer((platform, "native-1"));
        Guid channel = platform == Kick ? KickChannel : YouTubeChannel;

        await _listener.HandleAsync(Chat(channel, platform, "native-1", "!win"));

        GiveawayEntry entry = _db.GiveawayEntries.Should().ContainSingle().Subject;
        entry.GiveawayId.Should().Be(open.Id);
        entry.BroadcasterId.Should().Be(Main);
        entry.ViewerUserId.Should().Be(viewer);
        entry.Provider.Should().Be(platform);
        entry.ProviderUserId.Should().Be("native-1");
    }

    [Fact]
    public async Task The_keyword_on_another_streamers_channels_enters_nothing()
    {
        AddGiveaway(GiveawayStatus.Open);
        AddViewer((Twitch, "111"), (Kick, "kick-1"));

        await _listener.HandleAsync(Chat(OtherMain, Twitch, "111", "!win"));
        await _listener.HandleAsync(Chat(OtherKick, Kick, "kick-1", "!win"));

        _db.GiveawayEntries.Should().BeEmpty();
    }

    [Fact]
    public async Task A_viewer_with_linked_accounts_gets_one_entry_from_two_platforms()
    {
        AddGiveaway(GiveawayStatus.Open);
        Guid viewer = AddViewer((Twitch, "111"), (Kick, "kick-1"));

        await _listener.HandleAsync(Chat(KickChannel, Kick, "kick-1", "!win"));
        await _listener.HandleAsync(Chat(Main, Twitch, "111", "!win"));

        GiveawayEntry entry = _db.GiveawayEntries.Should().ContainSingle().Subject;
        entry.ViewerUserId.Should().Be(viewer);
        entry.EntryCount.Should().Be(1);
        entry.Provider.Should().Be(Kick, "the first message made the entry");
    }

    [Fact]
    public async Task Two_accounts_that_are_not_linked_count_as_two_viewers()
    {
        AddGiveaway(GiveawayStatus.Open);
        Guid onTwitch = AddViewer((Twitch, "111"));
        Guid onKick = AddViewer((Kick, "kick-1"));

        await _listener.HandleAsync(Chat(Main, Twitch, "111", "!win"));
        await _listener.HandleAsync(Chat(KickChannel, Kick, "kick-1", "!win"));

        List<Guid> entered = [.. _db.GiveawayEntries.Select(entry => entry.ViewerUserId)];
        entered.Should().BeEquivalentTo([onTwitch, onKick]);
    }

    // ── The rules, at the entry and at the draw ──

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task An_active_viewer_without_readable_18_plus_consent_cannot_win(bool readable)
    {
        Giveaway giveaway = AddGiveaway(GiveawayStatus.Open, GiveawayEntryMode.ActiveViewers);
        giveaway.Requires18Plus = true;
        giveaway.WinnerCount = 2;
        Guid adult = AddViewer((Twitch, "111"));
        Guid unknown = AddViewer((Twitch, "222"));
        AddChatLine(Main, Twitch, "111");
        AddChatLine(Main, Twitch, "222");
        RefuseConsent(unknown, readable);

        Result<IReadOnlyList<GiveawayWinnerDto>> drawn = await _giveaways.DrawAsync(
            Main,
            giveaway.Id
        );

        drawn.IsSuccess.Should().BeTrue(drawn.ErrorMessage);
        drawn.Value.Select(winner => winner.ViewerUserId).Should().Equal(adult);
    }

    [Fact]
    public async Task An_entry_made_before_the_18_plus_rule_cannot_win_a_draw_without_consent()
    {
        Giveaway giveaway = AddGiveaway(GiveawayStatus.Open);
        Guid viewer = AddViewer((Twitch, "111"));
        (await _giveaways.EnterAsync(Main, giveaway.Id, viewer)).IsSuccess.Should().BeTrue();
        giveaway.Requires18Plus = true;
        _db.SaveChanges();
        RefuseConsent(viewer, readable: true);

        Result<IReadOnlyList<GiveawayWinnerDto>> drawn = await _giveaways.DrawAsync(
            Main,
            giveaway.Id
        );

        drawn.IsFailure.Should().BeTrue();
        drawn.ErrorCode.Should().Be("NO_ENTRIES");
        _db.GiveawayWinners.Should().BeEmpty();
    }

    [Fact]
    public async Task A_redraw_does_not_pick_a_viewer_without_consent()
    {
        Giveaway giveaway = AddGiveaway(GiveawayStatus.Open);
        Guid first = AddViewer((Twitch, "111"));
        (await _giveaways.EnterAsync(Main, giveaway.Id, first)).IsSuccess.Should().BeTrue();
        Guid winnerId = (await _giveaways.DrawAsync(Main, giveaway.Id)).Value.Single().Id;
        Guid second = AddViewer((Twitch, "222"));
        _db.GiveawayEntries.Add(
            new()
            {
                BroadcasterId = Main,
                GiveawayId = giveaway.Id,
                ViewerUserId = second,
                ViewerTwitchUserId = "222",
                ProviderUserId = "222",
                EnteredAt = _clock.GetUtcNow().UtcDateTime,
            }
        );
        giveaway.Requires18Plus = true;
        _db.SaveChanges();
        RefuseConsent(second, readable: true);

        Result<GiveawayWinnerDto> redrawn = await _giveaways.RedrawAsync(
            Main,
            giveaway.Id,
            winnerId
        );

        redrawn.IsFailure.Should().BeTrue();
        redrawn.ErrorCode.Should().Be("NO_ENTRIES");
        _db.GiveawayWinners.Single().ViewerUserId.Should().Be(first);
    }

    [Fact]
    public async Task An_active_viewer_the_bot_ignores_cannot_win()
    {
        Giveaway giveaway = AddGiveaway(GiveawayStatus.Open, GiveawayEntryMode.ActiveViewers);
        AddViewer((Kick, "kick-1"));
        AddChatLine(Main, Kick, "kick-1");
        Mute(Kick, "kick-1");

        Result<IReadOnlyList<GiveawayWinnerDto>> drawn = await _giveaways.DrawAsync(
            Main,
            giveaway.Id
        );

        drawn.IsFailure.Should().BeTrue();
        drawn.ErrorCode.Should().Be("NO_ENTRIES");
        _db.GiveawayWinners.Should().BeEmpty();
    }

    [Fact]
    public async Task A_draw_of_several_winners_reads_the_ignored_accounts_once_and_leaves_them_out()
    {
        Giveaway giveaway = AddGiveaway(GiveawayStatus.Open);
        giveaway.WinnerCount = 3;
        Guid first = AddViewer((Twitch, "111"));
        Guid second = AddViewer((Twitch, "222"));
        Guid mutedLater = AddViewer((Twitch, "333"));
        foreach (Guid viewer in new[] { first, second, mutedLater })
            (await _giveaways.EnterAsync(Main, giveaway.Id, viewer)).IsSuccess.Should().BeTrue();
        Mute(Twitch, "333");
        StandingReadCounter counter = new();
        await using AuthDbContext counted = new(
            new DbContextOptionsBuilder<AuthDbContext>()
                .UseSqlite(AuthTestBuilder.SharedDatabase(_databaseName) + ";Foreign Keys=False")
                .AddInterceptors(counter)
                .Options
        );

        Result<IReadOnlyList<GiveawayWinnerDto>> drawn = await ServiceOver(counted)
            .DrawAsync(Main, giveaway.Id);

        drawn.IsSuccess.Should().BeTrue(drawn.ErrorMessage);
        drawn.Value.Select(winner => winner.ViewerUserId).Should().BeEquivalentTo([first, second]);
        counter.Reads.Should().Be(1);
    }

    [Fact]
    public async Task The_active_viewers_draw_reads_every_chat_of_the_streamer_and_no_other_chat()
    {
        Giveaway giveaway = AddGiveaway(GiveawayStatus.Open, GiveawayEntryMode.ActiveViewers);
        giveaway.WinnerCount = 5;
        Guid onKick = AddViewer((Kick, "kick-1"));
        Guid onYouTube = AddViewer((YouTube, "yt-1"));
        AddViewer((Kick, "kick-2"));
        AddChatLine(KickChannel, Kick, "kick-1");
        AddChatLine(YouTubeChannel, YouTube, "yt-1");
        AddChatLine(OtherKick, Kick, "kick-2");

        Result<IReadOnlyList<GiveawayWinnerDto>> drawn = await _giveaways.DrawAsync(
            Main,
            giveaway.Id
        );

        drawn.IsSuccess.Should().BeTrue(drawn.ErrorMessage);
        drawn
            .Value.Select(winner => winner.ViewerUserId)
            .Should()
            .BeEquivalentTo([onKick, onYouTube]);
    }

    [Fact]
    public async Task Watch_time_on_the_streamers_kick_channel_counts_for_the_watch_time_rule()
    {
        Giveaway giveaway = AddGiveaway(GiveawayStatus.Open);
        giveaway.EligibilityJson = """{"min_watch_minutes":30}""";
        DateTime now = _clock.GetUtcNow().UtcDateTime;
        _db.ChannelChatterDays.Add(
            new()
            {
                BroadcasterId = KickChannel,
                ActivityDate = DateOnly.FromDateTime(now),
                ChatterHash = ChatterIdentityHash.Compute(Kick, "kick-1"),
                FirstSeenAt = now.AddMinutes(-45),
                LastSeenAt = now,
            }
        );
        Guid watched = AddViewer((Kick, "kick-1"));
        AddViewer((Kick, "kick-2"));

        await _listener.HandleAsync(Chat(KickChannel, Kick, "kick-1", "!win"));
        await _listener.HandleAsync(Chat(KickChannel, Kick, "kick-2", "!win"));

        List<Guid> entered = [.. _db.GiveawayEntries.Select(entry => entry.ViewerUserId)];
        entered.Should().Equal(watched);
    }

    [Fact]
    public async Task A_viewer_the_bot_ignores_cannot_be_entered()
    {
        Giveaway open = AddGiveaway(GiveawayStatus.Open);
        Guid viewer = AddViewer((Twitch, "111"));
        Mute(Twitch, "111");

        Result<GiveawayEntryDto> entered = await _giveaways.EnterAsync(Main, open.Id, viewer);

        entered.IsFailure.Should().BeTrue();
        entered.ErrorCode.Should().Be("NOT_ELIGIBLE");
        _db.GiveawayEntries.Should().BeEmpty();
    }

    // ── The pipeline steps ──

    [Fact]
    public async Task The_enter_step_enters_the_kick_chatter_who_started_the_run()
    {
        Giveaway open = AddGiveaway(GiveawayStatus.Open);
        Guid viewer = AddViewer((Kick, "kick-1"));

        ActionResult result = await RunFromKickAsync<EnterGiveawayAction>("enter_giveaway");

        result.Succeeded.Should().BeTrue(result.ErrorMessage);
        GiveawayEntry entry = _db.GiveawayEntries.Should().ContainSingle().Subject;
        entry.GiveawayId.Should().Be(open.Id);
        entry.ViewerUserId.Should().Be(viewer);
        entry.Provider.Should().Be(Kick);
        entry.ProviderUserId.Should().Be("kick-1");
    }

    [Fact]
    public async Task The_open_step_opens_the_streamers_giveaway_from_kick_chat()
    {
        Giveaway draft = AddGiveaway(GiveawayStatus.Draft);

        ActionResult result = await RunFromKickAsync<OpenGiveawayAction>("open_giveaway", draft.Id);

        result.Succeeded.Should().BeTrue(result.ErrorMessage);
        _db.Giveaways.Single().Status.Should().Be(GiveawayStatus.Open);
    }

    [Fact]
    public async Task The_draw_step_draws_the_streamers_giveaway_from_kick_chat()
    {
        Giveaway open = AddGiveaway(GiveawayStatus.Open);
        Guid viewer = AddViewer((Twitch, "111"));
        (await _giveaways.EnterAsync(Main, open.Id, viewer)).IsSuccess.Should().BeTrue();

        ActionResult result = await RunFromKickAsync<DrawGiveawayAction>("draw_giveaway");

        result.Succeeded.Should().BeTrue(result.ErrorMessage);
        _db.GiveawayWinners.Single().ViewerUserId.Should().Be(viewer);
    }

    // ── Setup ──

    private Task<ActionResult> RunFromKickAsync<TAction>(string type, Guid? giveawayId = null)
        where TAction : ICommandAction
    {
        Dictionary<string, JsonElement> parameters = [];
        if (giveawayId is { } id)
            parameters["giveaway_id"] = JsonSerializer.SerializeToElement(id.ToString());
        PipelineExecutionContext run = new()
        {
            BroadcasterId = KickChannel,
            TriggeredByUserId = "kick-1",
            TriggeredByDisplayName = "kick-1",
            TriggeredByPlatform = Kick,
            MessageId = "m1",
            RawMessage = "",
        };
        TAction action = ActivatorUtilities.CreateInstance<TAction>(_services);
        return action.ExecuteAsync(run, new() { Type = type, Parameters = parameters });
    }

    private void AddChannel(Guid id, Guid owner, string platform, string externalId) =>
        _db.Channels.Add(
            new()
            {
                Id = id,
                OwnerUserId = owner,
                Provider = platform,
                ExternalChannelId = externalId,
                TwitchChannelId = platform == Twitch ? externalId : null,
                Name = externalId,
                NameNormalized = externalId,
                IsOnboarded = true,
                DeploymentMode = AuthEnums.DeploymentMode.Saas,
                BillingTierKey = "free",
            }
        );

    private Giveaway AddGiveaway(
        string status,
        string entryMode = GiveawayEntryMode.Keyword,
        int? claimWindowMinutes = null
    )
    {
        Giveaway giveaway = new()
        {
            BroadcasterId = Main,
            Title = "Drop",
            EntryMode = entryMode,
            Keyword = entryMode == GiveawayEntryMode.Keyword ? "!win" : null,
            PrizeMode = GiveawayPrizeMode.Announce,
            Status = status,
            ClaimWindowMinutes = claimWindowMinutes,
        };
        _db.Giveaways.Add(giveaway);
        _db.SaveChanges();
        return giveaway;
    }

    private Guid AddViewer(params (string Platform, string Id)[] accounts)
    {
        Guid viewer = Guid.CreateVersion7();
        string name = accounts[0].Id;
        _db.Users.Add(
            new()
            {
                Id = viewer,
                Username = name,
                UsernameNormalized = name,
                DisplayName = name,
                TwitchUserId = accounts
                    .Where(account => account.Platform == Twitch)
                    .Select(account => account.Id)
                    .FirstOrDefault(),
            }
        );
        foreach ((string platform, string id) in accounts)
            _db.UserIdentities.Add(
                new()
                {
                    UserId = viewer,
                    Provider = platform,
                    ProviderUserId = id,
                    ProviderUsername = id,
                    IsPrimary = id == name,
                    LinkedAt = _clock.GetUtcNow().UtcDateTime,
                }
            );
        _db.SaveChanges();
        return viewer;
    }

    private void AddDrawnWinner(Giveaway giveaway, Guid viewer)
    {
        _db.GiveawayWinners.Add(
            new()
            {
                BroadcasterId = Main,
                GiveawayId = giveaway.Id,
                ViewerUserId = viewer,
                ViewerTwitchUserId = "111",
                DrawnAt = _clock.GetUtcNow().UtcDateTime,
                Status = GiveawayWinnerStatus.Drawn,
            }
        );
        _db.SaveChanges();
    }

    private void AddChatLine(Guid channel, string platform, string userId)
    {
        _db.ChatMessages.Add(
            new()
            {
                Id = $"{platform}-{userId}",
                BroadcasterId = channel,
                Provider = platform,
                UserId = userId,
                Username = userId,
                DisplayName = userId,
                UserType = "viewer",
                Message = "hello",
                CreatedAt = _clock.GetUtcNow().UtcDateTime,
            }
        );
        _db.SaveChanges();
    }

    private sealed class StandingReadCounter : DbCommandInterceptor
    {
        public int Reads { get; private set; }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default
        )
        {
            if (command.CommandText.Contains(nameof(AuthDbContext.ChannelModerationStandings)))
                Reads++;
            return ValueTask.FromResult(result);
        }
    }

    private void Mute(string platform, string userId)
    {
        _db.ChannelModerationStandings.Add(
            new()
            {
                Id = Guid.CreateVersion7(),
                BroadcasterId = Main,
                Provider = platform,
                UserId = userId,
                Standing = ModerationStanding.Muted,
            }
        );
        _db.SaveChanges();
    }

    private void RefuseConsent(Guid viewer, bool readable)
    {
        Result<bool> answer = readable switch
        {
            true => Result.Success(false),
            false => Result.Failure<bool>("The consent cannot be read.", "UNAVAILABLE"),
        };
        _ageConsent.HasGrantedAsync(Main, viewer, Arg.Any<CancellationToken>()).Returns(answer);
    }

    private ChatMessageReceivedEvent Chat(
        Guid channel,
        string platform,
        string userId,
        string message
    ) =>
        new()
        {
            BroadcasterId = channel,
            Provider = platform,
            OccurredAt = _clock.GetUtcNow(),
            MessageId = Guid.NewGuid().ToString(),
            TwitchBroadcasterId = "native-channel",
            UserId = userId,
            UserDisplayName = userId,
            UserLogin = userId,
            Message = message,
            Fragments = [new() { Type = "text", Text = message }],
            Badges = [],
            IsSubscriber = false,
            IsVip = false,
            IsModerator = false,
            IsBroadcaster = false,
        };
}
