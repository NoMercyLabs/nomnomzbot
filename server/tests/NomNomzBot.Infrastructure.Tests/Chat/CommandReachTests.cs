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
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Chat.Services;
using NomNomzBot.Application.Commands.Builtin;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Authorization;
using NomNomzBot.Application.Contracts.Gdpr;
using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Application.Music.Services;
using NomNomzBot.Application.Services;
using NomNomzBot.Domain.Chat.Events;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Chat.EventHandlers;
using NomNomzBot.Infrastructure.Commands.Builtins;
using NomNomzBot.Infrastructure.Games;
using NomNomzBot.Infrastructure.Identity.Builtins;
using NomNomzBot.Infrastructure.Platform.RateLimiting;
using NomNomzBot.Infrastructure.Platform.Security;
using NomNomzBot.Infrastructure.Tests.Commands.Builtins;
using NomNomzBot.Infrastructure.Tests.Music;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Chat;

/// <summary>
/// A command keeps to the same rules however a viewer reaches it: a channel command never takes the place of an
/// always-on command, a refusal costs nobody a wait, the refusal names the command as typed and the role in
/// words, and of several matching chat triggers the first one that is ready answers.
/// </summary>
public sealed class CommandReachTests
{
    private static readonly Guid Broadcaster = Guid.Parse("0198a000-0000-7000-8000-00000000d014");
    private static readonly Guid ViewerId = Guid.Parse("0198a000-0000-7000-8000-00000000d015");
    private static readonly Guid LowId = Guid.Parse("00000000-0000-7000-8000-000000000001");
    private static readonly Guid HighId = Guid.Parse("ffffffff-ffff-7fff-bfff-fffffffffffe");
    private static readonly DateTime Made = new(2026, 7, 1, 12, 0, 0, DateTimeKind.Utc);

    // ─── Always-on commands ──────────────────────────────────────────────────

    [Theory]
    [InlineData("StartsWith")]
    [InlineData("Contains")]
    public async Task A_data_rights_command_answers_over_a_channel_command_that_reaches_its_word(
        string matchMode
    )
    {
        ChannelContext ctx = NewContext();
        ctx.Commands["socials"] = new()
        {
            Name = "socials",
            Aliases = ["mydata"],
            MatchMode = matchMode,
            TemplateResponses = ["follow me everywhere"],
            GlobalCooldown = 0,
            UserCooldown = 0,
            MinPermissionLevel = 0,
            Tier = "template",
        };
        IErasureService erasure = Substitute.For<IErasureService>();
        MyDataBuiltin myData = MyData(erasure);
        Harness harness = Build(ctx, myData);

        await harness.Sut.HandleAsync(Line("viewer-1", "!mydata"), CancellationToken.None);

        await erasure
            .ReceivedWithAnyArgs(1)
            .RequestExportAsync(default!, Arg.Any<CancellationToken>());
        harness.Sent.Should().NotContain("follow me everywhere");
    }

    [Fact]
    public async Task Permit_answers_over_a_channel_alias_and_gets_the_words_the_viewer_typed()
    {
        ChannelContext ctx = NewContext();
        ctx.Commands["allow"] = new()
        {
            Name = "allow",
            Aliases = ["permit"],
            TemplateResponses = ["nothing to allow"],
            GlobalCooldown = 0,
            UserCooldown = 0,
            MinPermissionLevel = 0,
            Tier = "template",
        };
        RecordingAlwaysOnBuiltin permit = new("permit");
        Harness harness = Build(ctx, permit);

        await harness.Sut.HandleAsync(
            Line("viewer-1", "!permit @friend 10"),
            CancellationToken.None
        );

        permit.Args.Should().Equal("@friend 10");
        harness.Sent.Should().Equal("permit ran");
    }

    // ─── A refusal starts no cooldown ────────────────────────────────────────

    [Fact]
    public async Task A_refused_pause_is_followed_at_once_by_a_permit_holder_who_pauses_the_player()
    {
        IMusicService music = Substitute.For<IMusicService>();
        music
            .PauseAsync(Broadcaster.ToString(), Arg.Any<CancellationToken>())
            .Returns(Result.Success());
        MusicModerationGate gate = MusicGateTestKit.Gate(false, out IRoleResolver roles);
        Harness harness = Build(
            NewContext(),
            new PauseBuiltin(music, TestBuiltinComposer.Create(), gate)
        );

        await harness.Sut.HandleAsync(Line("viewer-1", "!pause"), CancellationToken.None);
        await music.DidNotReceiveWithAnyArgs().PauseAsync(default!);
        Grant(roles);
        await harness.Sut.HandleAsync(Line("viewer-2", "!pause"), CancellationToken.None);

        await music.Received(1).PauseAsync(Broadcaster.ToString(), Arg.Any<CancellationToken>());
        harness.Sent.Should().HaveCount(2);
        harness.Sent[1].Should().Be("Paused the music.");
    }

    [Theory]
    [InlineData("resume", "")]
    [InlineData("bansong", "")]
    [InlineData("clearsongs", " @viewer-3")]
    [InlineData("closequeue", "")]
    [InlineData("openqueue", "")]
    [InlineData("volume", " 40")]
    [InlineData("skip", "")]
    public async Task A_refused_music_command_leaves_no_wait_behind(string key, string args)
    {
        IMusicService music = MusicPlayingSomeoneElsesSong();
        ISongRequestIntakeService intake = Substitute.For<ISongRequestIntakeService>();
        CooldownManager cooldowns = new(new FakeTimeProvider());
        IBuiltinCommand builtin = MusicBuiltin(
            key,
            music,
            intake,
            MusicGateTestKit.Gate(holdsGrant: false),
            cooldowns
        );
        ChannelContext ctx = NewContext();
        ctx.BuiltinUserCooldownOverrides[key] = 12;
        Harness harness = Build(ctx, builtin, cooldowns);

        await harness.Sut.HandleAsync(Line("viewer-1", $"!{key}{args}"), CancellationToken.None);
        await harness.Sut.HandleAsync(Line("viewer-1", $"!{key}{args}"), CancellationToken.None);

        harness.Sent.Should().HaveCount(2);
        harness
            .Sent[1]
            .Should()
            .Be(harness.Sent[0], "the second try gets the refusal again, not a wait");
        cooldowns.GetRemainingCooldown(Broadcaster.ToString(), key).Should().BeNull();
        cooldowns
            .GetRemainingCooldown(Broadcaster.ToString(), key, "tw-viewer-1")
            .Should()
            .BeNull();
    }

    [Fact]
    public async Task A_refused_volume_change_leaves_reading_the_volume_open()
    {
        IMusicService music = MusicPlayingSomeoneElsesSong();
        Harness harness = Build(
            NewContext(),
            new VolumeBuiltin(
                music,
                TestBuiltinComposer.Create(),
                MusicGateTestKit.Gate(holdsGrant: false)
            )
        );

        await harness.Sut.HandleAsync(Line("viewer-1", "!volume 40"), CancellationToken.None);
        await harness.Sut.HandleAsync(Line("viewer-2", "!volume"), CancellationToken.None);

        await music.DidNotReceiveWithAnyArgs().SetVolumeAsync(default!, default);
        harness.Sent.Should().HaveCount(2);
        harness.Sent[1].Should().Contain("50");
    }

    [Fact]
    public async Task A_command_that_did_run_still_starts_its_cooldown()
    {
        IMusicService music = Substitute.For<IMusicService>();
        music
            .PauseAsync(Broadcaster.ToString(), Arg.Any<CancellationToken>())
            .Returns(Result.Success());
        Harness harness = Build(
            NewContext(),
            new PauseBuiltin(
                music,
                TestBuiltinComposer.Create(),
                MusicGateTestKit.Gate(holdsGrant: true)
            )
        );

        await harness.Sut.HandleAsync(Line("viewer-1", "!pause"), CancellationToken.None);
        await harness.Sut.HandleAsync(Line("viewer-2", "!pause"), CancellationToken.None);

        await music.Received(1).PauseAsync(Broadcaster.ToString(), Arg.Any<CancellationToken>());
    }

    // ─── The permission line ─────────────────────────────────────────────────

    [Theory]
    [InlineData("en", "?secret needs lead moderator.")]
    [InlineData("nl", "?secret vereist hoofdmoderator.")]
    public async Task The_permission_line_shows_the_channels_prefix_and_the_role_in_words(
        string language,
        string expected
    )
    {
        ChannelContext ctx = NewContext(prefix: "?", language: language);
        ctx.Commands["secret"] = Secret(prefixMode: "Default", customPrefix: null);
        Harness harness = Build(ctx, builtin: null);

        await harness.Sut.HandleAsync(Line("viewer-1", "?secret"), CancellationToken.None);

        harness.Sent.Should().Equal(expected);
    }

    [Fact]
    public async Task The_permission_line_shows_a_commands_own_prefix()
    {
        ChannelContext ctx = NewContext(prefix: "?", language: "en");
        ctx.Commands["secret"] = Secret(prefixMode: "Custom", customPrefix: "$");
        Harness harness = Build(ctx, builtin: null);

        await harness.Sut.HandleAsync(Line("viewer-1", "$secret"), CancellationToken.None);

        harness.Sent.Should().Equal("$secret needs lead moderator.");
    }

    [Fact]
    public async Task A_refused_music_command_names_itself_and_the_role_it_needs()
    {
        ChannelContext ctx = NewContext(prefix: "?", language: "nl");
        IMusicService music = Substitute.For<IMusicService>();
        Harness harness = Build(
            ctx,
            new PauseBuiltin(music, ComposerFor(ctx), MusicGateTestKit.Gate(holdsGrant: false))
        );

        await harness.Sut.HandleAsync(Line("viewer-1", "?pause"), CancellationToken.None);

        harness.Sent.Should().Equal("?pause vereist moderator.");
    }

    [Theory]
    [InlineData("en", "?hydrate is ready in 30s.")]
    [InlineData("nl", "?hydrate is klaar over 30s.")]
    public async Task The_cooldown_line_shows_the_channels_prefix(string language, string expected)
    {
        ChannelContext ctx = NewContext(prefix: "?", language: language);
        ctx.Commands["hydrate"] = new()
        {
            Name = "hydrate",
            TemplateResponses = ["drink water"],
            GlobalCooldown = 30,
            UserCooldown = 0,
            MinPermissionLevel = 0,
            Tier = "template",
        };
        Harness harness = Build(ctx, builtin: null);

        await harness.Sut.HandleAsync(Line("viewer-1", "?hydrate"), CancellationToken.None);
        await harness.Sut.HandleAsync(Line("viewer-2", "?hydrate"), CancellationToken.None);

        harness.Sent.Should().Equal("drink water", expected);
    }

    // ─── Chat triggers ───────────────────────────────────────────────────────

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task The_longer_matching_phrase_answers_and_the_shorter_one_takes_over_while_it_waits(
        bool swapIds
    )
    {
        ChannelContext ctx = NewContext();
        // Both id orders are tried, so an answer that only follows the store's own order cannot pass twice.
        AddTrigger(ctx, swapIds ? HighId : LowId, "hello", "short", cooldownSeconds: 60);
        AddTrigger(ctx, swapIds ? LowId : HighId, "hello everyone", "long", cooldownSeconds: 60);
        Harness harness = Build(ctx, builtin: null);

        await harness.Sut.HandleAsync(Line("viewer-1", "hello everyone"), CancellationToken.None);
        await harness.Sut.HandleAsync(Line("viewer-2", "hello everyone"), CancellationToken.None);
        await harness.Sut.HandleAsync(Line("viewer-3", "hello everyone"), CancellationToken.None);

        harness.Sent.Should().Equal("long", "short");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Of_two_equally_long_phrases_the_one_made_first_answers(bool swapIds)
    {
        ChannelContext ctx = NewContext();
        AddTrigger(
            ctx,
            swapIds ? HighId : LowId,
            "hello",
            "newer",
            cooldownSeconds: 60,
            createdAt: Made.AddDays(1)
        );
        AddTrigger(
            ctx,
            swapIds ? LowId : HighId,
            "there",
            "older",
            cooldownSeconds: 60,
            createdAt: Made
        );
        Harness harness = Build(ctx, builtin: null);

        await harness.Sut.HandleAsync(Line("viewer-1", "hello there"), CancellationToken.None);

        harness.Sent.Should().Equal("older");
    }

    // ─── Harness ─────────────────────────────────────────────────────────────

    private sealed record Harness(ChatMessageHandler Sut, List<string> Sent);

    private static ChannelContext NewContext(string prefix = "!", string? language = null) =>
        new()
        {
            BroadcasterId = Broadcaster,
            TwitchChannelId = "tw-888",
            ChannelName = "stoney_eagle",
            CommandPrefix = prefix,
            Language = language,
        };

    private static CachedCommand Secret(string prefixMode, string? customPrefix) =>
        new()
        {
            Name = "secret",
            TemplateResponses = ["the secret"],
            GlobalCooldown = 0,
            UserCooldown = 0,
            MinPermissionLevel = PermissionLevel.LeadModerator.ToLevelValue(),
            Tier = "template",
            PrefixMode = prefixMode,
            CustomPrefix = customPrefix,
        };

    private static void AddTrigger(
        ChannelContext ctx,
        Guid id,
        string pattern,
        string response,
        int cooldownSeconds,
        DateTime createdAt = default
    ) =>
        ctx.ChatTriggers[id] = new()
        {
            Id = id,
            CreatedAt = createdAt,
            Pattern = pattern,
            MatchType = "contains",
            CaseSensitive = false,
            Response = response,
            CooldownSeconds = cooldownSeconds,
            MinPermissionLevel = 0,
        };

    private static void Grant(IRoleResolver roles) =>
        roles
            .HasCapabilityAsync(
                Arg.Any<Guid>(),
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success(true));

    private static IMusicService MusicPlayingSomeoneElsesSong()
    {
        IMusicService music = Substitute.For<IMusicService>();
        music
            .GetNowPlayingAsync(Broadcaster.ToString(), Arg.Any<CancellationToken>())
            .Returns(
                new NowPlaying(
                    "Song",
                    "Artist",
                    null,
                    null,
                    1000,
                    0,
                    true,
                    50,
                    "SomeoneElse",
                    "spotify"
                )
            );
        return music;
    }

    private static IBuiltinCommand MusicBuiltin(
        string key,
        IMusicService music,
        ISongRequestIntakeService intake,
        MusicModerationGate gate,
        CooldownManager cooldowns
    )
    {
        IBuiltinResponseComposer composer = TestBuiltinComposer.Create();
        return key switch
        {
            "resume" => new ResumeBuiltin(music, composer, gate),
            "bansong" => new BanSongBuiltin(
                music,
                Substitute.For<IBlockedTrackService>(),
                composer,
                gate
            ),
            "clearsongs" => new ClearSongsBuiltin(music, composer, gate),
            "closequeue" => new CloseQueueBuiltin(intake, composer, gate),
            "openqueue" => new OpenQueueBuiltin(intake, composer, gate),
            "volume" => new VolumeBuiltin(music, composer, gate),
            "skip" => new SkipBuiltin(music, composer, gate, cooldowns),
            _ => throw new ArgumentOutOfRangeException(nameof(key), key, "Not a music command."),
        };
    }

    private static MyDataBuiltin MyData(IErasureService erasure)
    {
        IUserService users = Substitute.For<IUserService>();
        users
            .GetOrCreateAsync(default!, default!, default!)
            .ReturnsForAnyArgs(
                Result.Success(
                    new UserDto(
                        ViewerId.ToString(),
                        "viewer-1",
                        "viewer-1",
                        null,
                        null,
                        DateTime.UnixEpoch,
                        DateTime.UnixEpoch
                    )
                )
            );
        erasure
            .RequestExportAsync(default!, Arg.Any<CancellationToken>())
            .ReturnsForAnyArgs(Result.Failure<DataExportDto>("not needed here"));
        return new(
            new GdprSelfServiceExecutor(
                erasure,
                users,
                TestBuiltinComposer.Create(),
                new ErasureConfirmationTracker(new FakeTimeProvider())
            )
        );
    }

    /// <summary>The real composer, speaking the language of <paramref name="ctx"/>.</summary>
    private static IBuiltinResponseComposer ComposerFor(ChannelContext ctx) =>
        new BuiltinResponseComposer(
            TestTemplateResolver.Create(),
            NoPlatformBuiltinReplies.Instance,
            FakeChannelBuiltinReplies.None,
            RegistryWith(ctx)
        );

    private static IChannelRegistry RegistryWith(ChannelContext ctx)
    {
        IChannelRegistry registry = Substitute.For<IChannelRegistry>();
        registry.Get(Broadcaster).Returns(ctx);
        return registry;
    }

    private static Harness Build(
        ChannelContext ctx,
        IBuiltinCommand? builtin,
        CooldownManager? cooldowns = null
    )
    {
        FakeTimeProvider clock = new();
        List<string> sent = [];
        IInboundOriginChatSender chat = Substitute.For<IInboundOriginChatSender>();
        chat.SendReplyAsync(default, default!, default!, default!)
            .ReturnsForAnyArgs(call =>
            {
                sent.Add(call.ArgAt<string>(3));
                return Task.FromResult(Result.Success());
            });
        chat.SendMessageAsync(default, default!, default!)
            .ReturnsForAnyArgs(call =>
            {
                sent.Add(call.ArgAt<string>(2));
                return Task.FromResult(Result.Success());
            });

        IBuiltinCommandCatalog builtins = Substitute.For<IBuiltinCommandCatalog>();
        builtins.Get(Arg.Any<string>()).Returns((IBuiltinCommand?)null);
        if (builtin is not null)
            builtins.Get(builtin.BuiltinKey).Returns(builtin);

        ChatMessageHandler sut = new(
            RegistryWith(ctx),
            Substitute.For<IServiceScopeFactory>(),
            cooldowns ?? new CooldownManager(clock),
            TestReplyDispatcher.Over(chat),
            Substitute.For<IPipelineEngine>(),
            builtins,
            TestTemplateResolver.Create(),
            Substitute.For<IEventBus>(),
            new LiveGameSessionRegistry(),
            clock,
            new OutboundSanctionAccessor(),
            ComposerFor(ctx),
            NullLogger<ChatMessageHandler>.Instance
        );
        return new(sut, sent);
    }

    private static ChatMessageReceivedEvent Line(string login, string text) =>
        new()
        {
            BroadcasterId = Broadcaster,
            MessageId = $"msg-{Guid.NewGuid()}",
            TwitchBroadcasterId = "tw-888",
            UserId = $"tw-{login}",
            UserDisplayName = login,
            UserLogin = login,
            Message = text,
            Fragments = [],
            Badges = [],
            IsSubscriber = false,
            IsVip = false,
            IsModerator = false,
            IsBroadcaster = false,
        };

    /// <summary>An always-on command that keeps the arguments of each run.</summary>
    private sealed class RecordingAlwaysOnBuiltin(string key) : IBuiltinCommand
    {
        public List<string> Args { get; } = [];
        public bool IsAlwaysOn => true;
        public string BuiltinKey => key;
        public int DefaultCooldownSeconds => 0;
        public int DefaultMinPermissionLevel => 0;
        public IReadOnlyList<CommandArgument> Arguments => [];

        public Task<Result<string>> ExecuteAsync(
            BuiltinCommandContext context,
            CancellationToken ct = default
        )
        {
            Args.Add(context.Args);
            return Task.FromResult(Result.Success($"{key} ran"));
        }
    }
}
