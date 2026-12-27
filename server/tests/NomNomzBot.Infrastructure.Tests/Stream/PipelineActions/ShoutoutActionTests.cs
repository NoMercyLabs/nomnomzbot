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
using NomNomzBot.Application.Abstractions.Templating;
using NomNomzBot.Application.Commands.Builtin.Personality;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Tts;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Stream.PipelineActions;
using NomNomzBot.Infrastructure.Tests.Identity;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Stream.PipelineActions;

/// <summary>
/// Proves the shoutout action's target resolution: a numeric Twitch id passes straight through, a
/// login/channel name (the form a curated auto-shoutout list holds, @ tolerated) resolves to its id via
/// Helix Get Users before the shoutout is sent, and an unknown login fails without hitting the shoutout API.
/// </summary>
public sealed class ShoutoutActionTests
{
    private static readonly Guid Channel = Guid.Parse("0192a000-0000-7000-8000-00000000b201");

    private static PipelineExecutionContext Ctx() =>
        new()
        {
            BroadcasterId = Channel,
            TriggeredByUserId = "tw-1",
            TriggeredByDisplayName = "Viewer",
            MessageId = "m1",
            RawMessage = "!so target",
        };

    /// <summary>A run no chat message started (timer, event response, owner action): no message id.</summary>
    private static PipelineExecutionContext AutomatedCtx() =>
        new()
        {
            BroadcasterId = Channel,
            TriggeredByUserId = "tw-1",
            TriggeredByDisplayName = "Viewer",
            MessageId = string.Empty,
            RawMessage = string.Empty,
        };

    private static ActionDefinition Shoutout(string userId) =>
        new()
        {
            Type = "shoutout",
            Parameters = new() { ["user_id"] = JsonSerializer.SerializeToElement(userId) },
        };

    private static TwitchUser User(string id, string login) =>
        new(
            Id: id,
            Login: login,
            DisplayName: login,
            Type: "",
            BroadcasterType: "",
            Description: "",
            ProfileImageUrl: "",
            OfflineImageUrl: "",
            ViewCount: 0,
            CreatedAt: DateTimeOffset.UnixEpoch
        );

    private static (ShoutoutAction Sut, ITwitchChatApi Chat, ITwitchUsersApi Users) Build(
        AuthDbContext? db = null,
        ITtsDispatchService? tts = null
    )
    {
        ITwitchChatApi chat = Substitute.For<ITwitchChatApi>();
        chat.SendShoutoutAsync(Channel, Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success());
        chat.SendAnnouncementAsync(
                Channel,
                Arg.Any<string>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success());

        ITwitchUsersApi users = Substitute.For<ITwitchUsersApi>();
        users
            .GetUsersByIdsAsync(Arg.Any<IReadOnlyList<string>>(), Arg.Any<CancellationToken>())
            .Returns(callInfo =>
                Result.Success<IReadOnlyList<TwitchUser>>([
                    User(((IReadOnlyList<string>)callInfo[0])[0], "numerictarget"),
                ])
            );

        ShoutoutAction sut = ShoutoutTestFactory.Create(
            chat,
            users,
            Substitute.For<IChannelRegistry>(),
            db ?? AuthTestBuilder.NewContext(),
            TestTemplateResolver.Create(),
            tts ?? Substitute.For<ITtsDispatchService>(),
            TimeProvider.System
        );
        return (sut, chat, users);
    }

    /// <summary>
    /// Stoney, 2026-12-27: "i did not get a tts" on a replayed moderator anniversary. A replay still announces and
    /// speaks; only the native Twitch shoutout, which Twitch rate-limits, is left out.
    /// </summary>
    [Fact]
    public async Task A_replay_announces_and_speaks_but_never_calls_the_native_shoutout()
    {
        AuthDbContext db = AuthTestBuilder.NewContext();
        db.Channels.Add(
            new()
            {
                Id = Channel,
                Name = "stoney",
                NameNormalized = "stoney",
                OwnerUserId = Guid.NewGuid(),
            }
        );
        await db.SaveChangesAsync();
        ITtsDispatchService tts = Substitute.For<ITtsDispatchService>();
        tts.RequestSpeakAsync(Arg.Any<TtsSpeakRequest>(), Arg.Any<CancellationToken>())
            .Returns(
                Result.Success(
                    new TtsDispatchOutcome(TtsDispatchDisposition.Dispatched, "v", "p", 0, 0, null)
                )
            );
        (ShoutoutAction sut, ITwitchChatApi chat, ITwitchUsersApi _) = Build(db, tts);
        PipelineExecutionContext ctx = new()
        {
            BroadcasterId = Channel,
            TriggeredByUserId = "tw-1",
            TriggeredByDisplayName = "Viewer",
            MessageId = "m1",
            RawMessage = "!so target",
            IsReplay = true,
        };
        ActionDefinition step = new()
        {
            Type = "shoutout",
            Parameters = new()
            {
                ["user_id"] = JsonSerializer.SerializeToElement("123456"),
                ["tts"] = JsonSerializer.SerializeToElement(value: true),
            },
        };

        ActionResult result = await sut.ExecuteAsync(ctx, step);

        result.Succeeded.Should().BeTrue(result.ErrorMessage);
        await tts.Received(1)
            .RequestSpeakAsync(
                Arg.Is<TtsSpeakRequest>(r => r.RequestedByTwitchUserId == "123456"),
                Arg.Any<CancellationToken>()
            );
        await chat.DidNotReceiveWithAnyArgs().SendShoutoutAsync(default, default!);
        await chat.Received(1)
            .SendAnnouncementAsync(
                Channel,
                Arg.Any<string>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task A_sassy_channel_with_no_template_announces_a_line_from_the_snarky_pool()
    {
        AuthDbContext db = AuthTestBuilder.NewContext();
        db.Channels.Add(
            new()
            {
                Id = Channel,
                Name = "stoney",
                NameNormalized = "stoney",
                OwnerUserId = Guid.NewGuid(),
                Personality = PersonalityTone.Sassy,
            }
        );
        await db.SaveChangesAsync();
        (ShoutoutAction sut, ITwitchChatApi chat, ITwitchUsersApi _) = Build(db);

        ActionResult result = await sut.ExecuteAsync(Ctx(), Shoutout("123456"));

        result.Succeeded.Should().BeTrue();
        string announced = (string)
            chat.ReceivedCalls()
                .Single(c => c.GetMethodInfo().Name == nameof(ITwitchChatApi.SendAnnouncementAsync))
                .GetArguments()[1]!;
        IReadOnlyList<string> pool = ToneTemplateCatalog.Get(
            PersonalityTone.Sassy,
            BuiltinResponseSlots.Shoutout.Key,
            BuiltinResponseSlots.Shoutout.Announcement
        );
        pool.Should().HaveCount(9);
        ITemplateResolver resolver = TestTemplateResolver.Create();
        Dictionary<string, string> seeds = new()
        {
            ["target.displayname"] = "numerictarget",
            ["target.link"] = "twitch.tv/numerictarget",
            ["target.game"] = "something awesome",
        };
        List<string> filled = [];
        foreach (string line in pool)
            filled.Add(await resolver.ResolveAsync(line, seeds, Channel));
        filled.Should().Contain(announced);
        announced.Should().Contain("numerictarget");
    }

    [Fact]
    public async Task An_informative_channel_with_no_template_announces_a_plain_line_without_a_link()
    {
        AuthDbContext db = AuthTestBuilder.NewContext();
        db.Channels.Add(
            new()
            {
                Id = Channel,
                Name = "stoney",
                NameNormalized = "stoney",
                OwnerUserId = Guid.NewGuid(),
                Personality = PersonalityTone.Informative,
            }
        );
        await db.SaveChangesAsync();
        (ShoutoutAction sut, ITwitchChatApi chat, ITwitchUsersApi _) = Build(db);

        ActionResult result = await sut.ExecuteAsync(Ctx(), Shoutout("123456"));

        result.Succeeded.Should().BeTrue();
        string announced = (string)
            chat.ReceivedCalls()
                .Single(c => c.GetMethodInfo().Name == nameof(ITwitchChatApi.SendAnnouncementAsync))
                .GetArguments()[1]!;
        ITemplateResolver resolver = TestTemplateResolver.Create();
        Dictionary<string, string> seeds = new()
        {
            ["target.displayname"] = "numerictarget",
            ["target.game"] = "something awesome",
        };
        List<string> filled = [];
        foreach (
            string line in ToneTemplateCatalog.Get(
                PersonalityTone.Informative,
                BuiltinResponseSlots.Shoutout.Key,
                BuiltinResponseSlots.Shoutout.Announcement
            )
        )
            filled.Add(await resolver.ResolveAsync(line, seeds, Channel));
        filled.Should().Contain(announced);
        announced.Should().NotContain("twitch.tv");
    }

    [Fact]
    public async Task A_sassy_channel_with_its_own_template_still_announces_that_template()
    {
        AuthDbContext db = AuthTestBuilder.NewContext();
        db.Channels.Add(
            new()
            {
                Id = Channel,
                Name = "stoney",
                NameNormalized = "stoney",
                OwnerUserId = Guid.NewGuid(),
                Personality = PersonalityTone.Sassy,
                ShoutoutTemplate = "Go follow {target.name} at {target.link}!",
            }
        );
        await db.SaveChangesAsync();
        (ShoutoutAction sut, ITwitchChatApi chat, ITwitchUsersApi _) = Build(db);

        ActionResult result = await sut.ExecuteAsync(Ctx(), Shoutout("123456"));

        result.Succeeded.Should().BeTrue();
        await chat.Received(1)
            .SendAnnouncementAsync(
                Channel,
                "Go follow numerictarget at twitch.tv/numerictarget!",
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task A_numeric_id_is_shouted_out_without_a_login_lookup()
    {
        (ShoutoutAction sut, ITwitchChatApi chat, ITwitchUsersApi users) = Build();

        ActionResult result = await sut.ExecuteAsync(Ctx(), Shoutout("123456"));

        result.Succeeded.Should().BeTrue();
        await chat.Received(1).SendShoutoutAsync(Channel, "123456", Arg.Any<CancellationToken>());
        await users.DidNotReceiveWithAnyArgs().GetUsersByLoginsAsync(default!);
    }

    [Fact]
    public async Task A_login_with_leading_at_resolves_to_its_id_before_the_shoutout()
    {
        (ShoutoutAction sut, ITwitchChatApi chat, ITwitchUsersApi users) = Build();
        users
            .GetUsersByLoginsAsync(
                Arg.Is<IReadOnlyList<string>>(l => l.Count == 1 && l[0] == "coolstreamer"),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success<IReadOnlyList<TwitchUser>>([User("789", "coolstreamer")]));

        ActionResult result = await sut.ExecuteAsync(Ctx(), Shoutout("@CoolStreamer"));

        result.Succeeded.Should().BeTrue();
        await chat.Received(1).SendShoutoutAsync(Channel, "789", Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task An_unknown_login_fails_without_calling_the_shoutout_api()
    {
        (ShoutoutAction sut, ITwitchChatApi chat, ITwitchUsersApi users) = Build();
        users
            .GetUsersByLoginsAsync(Arg.Any<IReadOnlyList<string>>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success<IReadOnlyList<TwitchUser>>([]));

        ActionResult result = await sut.ExecuteAsync(Ctx(), Shoutout("ghost_channel"));

        result.Succeeded.Should().BeFalse();
        result.ErrorMessage.Should().Contain("ghost_channel");
        await chat.DidNotReceiveWithAnyArgs().SendShoutoutAsync(default, default!);
    }

    [Fact]
    public async Task A_variable_reference_resolves_from_the_pipeline_context_then_the_login_resolves()
    {
        // The rotating auto-shoutout shape: shoutout(user_id="{timer.message}") over a curated list.
        (ShoutoutAction sut, ITwitchChatApi chat, ITwitchUsersApi users) = Build();
        users
            .GetUsersByLoginsAsync(
                Arg.Is<IReadOnlyList<string>>(l => l.Count == 1 && l[0] == "rotationtarget"),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success<IReadOnlyList<TwitchUser>>([User("456", "rotationtarget")]));

        PipelineExecutionContext ctx = Ctx();
        ctx.Variables["timer.message"] = "RotationTarget";

        ActionResult result = await sut.ExecuteAsync(ctx, Shoutout("{timer.message}"));

        result.Succeeded.Should().BeTrue();
        await chat.Received(1).SendShoutoutAsync(Channel, "456", Arg.Any<CancellationToken>());
    }

    /// <summary>
    /// Old-bot parity (S-SHOUTOUT-TARGET-TEMPLATE): the announcement template is the TARGET's own — a
    /// streamer sets how THEY want to be announced, and it's honored whoever gives the shoutout — not the
    /// shouting streamer's own default template, which the target's own (when they have one) takes priority
    /// over (ShoutoutQueueService.ExecuteShoutoutAsync read the template off the target's own Channel row).
    /// </summary>
    [Fact]
    public async Task The_targets_own_ShoutoutTemplate_wins_over_the_shouting_channels_default()
    {
        ITwitchChatApi chat = Substitute.For<ITwitchChatApi>();
        chat.SendShoutoutAsync(Channel, Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success());
        chat.SendAnnouncementAsync(
                Channel,
                Arg.Any<string>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success());
        ITwitchUsersApi users = Substitute.For<ITwitchUsersApi>();
        users
            .GetUsersByIdsAsync(Arg.Any<IReadOnlyList<string>>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success<IReadOnlyList<TwitchUser>>([User("123456", "numerictarget")]));
        ITemplateResolver resolver = TestTemplateResolver.Create();

        AuthDbContext db = AuthTestBuilder.NewContext();
        db.Channels.Add(
            new()
            {
                Id = Channel,
                Name = "stoney",
                NameNormalized = "stoney",
                OwnerUserId = Guid.NewGuid(),
                ShoutoutTemplate = "This is MY default template, never used here",
            }
        );
        db.Channels.Add(
            new()
            {
                Id = Guid.NewGuid(),
                Name = "numerictarget",
                NameNormalized = "numerictarget",
                OwnerUserId = Guid.NewGuid(),
                TwitchChannelId = "123456",
                ShoutoutTemplate = "Go watch {target.name} being awesome!",
            }
        );
        await db.SaveChangesAsync();

        ShoutoutAction sut = ShoutoutTestFactory.Create(
            chat,
            users,
            Substitute.For<IChannelRegistry>(),
            db,
            resolver,
            Substitute.For<ITtsDispatchService>(),
            TimeProvider.System
        );

        ActionResult result = await sut.ExecuteAsync(Ctx(), Shoutout("123456"));

        result.Succeeded.Should().BeTrue();
        await chat.Received(1)
            .SendAnnouncementAsync(
                Channel,
                "Go watch numerictarget being awesome!",
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            );
    }

    /// <summary>
    /// The broadcaster's own per-target note (old-bot parity: the legacy bot's <c>Shoutout</c> table, keyed
    /// by channel+target) wins over BOTH the target's own self-set template AND this channel's default —
    /// it is this broadcaster's own deliberate choice about how THEY introduce this specific person.
    /// </summary>
    [Fact]
    public async Task The_shouting_channels_own_per_target_override_wins_over_everything_else()
    {
        ITwitchChatApi chat = Substitute.For<ITwitchChatApi>();
        chat.SendShoutoutAsync(Channel, Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success());
        chat.SendAnnouncementAsync(
                Channel,
                Arg.Any<string>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success());
        ITwitchUsersApi users = Substitute.For<ITwitchUsersApi>();
        users
            .GetUsersByIdsAsync(Arg.Any<IReadOnlyList<string>>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success<IReadOnlyList<TwitchUser>>([User("123456", "numerictarget")]));
        ITemplateResolver resolver = TestTemplateResolver.Create();

        AuthDbContext db = AuthTestBuilder.NewContext();
        db.Channels.Add(
            new()
            {
                Id = Channel,
                Name = "stoney",
                NameNormalized = "stoney",
                OwnerUserId = Guid.NewGuid(),
                ShoutoutTemplate = "My default template, never used here",
            }
        );
        db.Channels.Add(
            new()
            {
                Id = Guid.NewGuid(),
                Name = "numerictarget",
                NameNormalized = "numerictarget",
                OwnerUserId = Guid.NewGuid(),
                TwitchChannelId = "123456",
                ShoutoutTemplate = "The target's own self-set template, never used here either",
            }
        );
        db.ShoutoutOverrides.Add(
            new()
            {
                BroadcasterId = Channel,
                TargetTwitchUserId = "123456",
                TargetDisplayName = "numerictarget",
                MessageTemplate = "My personal note for {target.name} specifically!",
            }
        );
        await db.SaveChangesAsync();

        ShoutoutAction sut = ShoutoutTestFactory.Create(
            chat,
            users,
            Substitute.For<IChannelRegistry>(),
            db,
            resolver,
            Substitute.For<ITtsDispatchService>(),
            TimeProvider.System
        );

        ActionResult result = await sut.ExecuteAsync(Ctx(), Shoutout("123456"));

        result.Succeeded.Should().BeTrue();
        await chat.Received(1)
            .SendAnnouncementAsync(
                Channel,
                "My personal note for numerictarget specifically!",
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task Always_posts_a_templated_announcement_alongside_the_native_shoutout()
    {
        (ShoutoutAction sut, ITwitchChatApi chat, ITwitchUsersApi _) = Build();

        ActionResult result = await sut.ExecuteAsync(Ctx(), Shoutout("123456"));

        result.Succeeded.Should().BeTrue();
        await chat.Received(1)
            .SendAnnouncementAsync(
                Channel,
                Arg.Is<string>(text => text.Contains("numerictarget")),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            );
    }

    /// <summary>
    /// S014: the announcement's own Result was previously logged on failure but never folded into the
    /// returned ActionResult — a broadcaster whose custom announcement failed to post (e.g. a missing
    /// user:write:chat scope) saw the pipeline step report success anyway, because only the native Helix
    /// shoutout's outcome was checked. Proves the returned outcome, not merely that nothing threw.
    /// </summary>
    [Fact]
    public async Task A_failed_announcement_is_reported_as_a_failure_even_though_the_native_shoutout_succeeded()
    {
        (ShoutoutAction sut, ITwitchChatApi chat, ITwitchUsersApi _) = Build();
        chat.SendAnnouncementAsync(
                Channel,
                Arg.Any<string>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Failure("missing scope", "TWITCH_ERROR"));

        ActionResult result = await sut.ExecuteAsync(Ctx(), Shoutout("123456"));

        // The native shoutout was still sent (best-effort, independent of the announcement)...
        await chat.Received(1).SendShoutoutAsync(Channel, "123456", Arg.Any<CancellationToken>());
        // ...but the reported outcome is truthful: nothing claims success when the announcement failed.
        result.Succeeded.Should().BeFalse();
        result.ErrorMessage.Should().Contain("was not posted");
    }

    [Fact]
    public async Task A_non_latin_target_is_named_by_login_in_chat_and_by_display_name_in_speech()
    {
        ITwitchChatApi chat = Substitute.For<ITwitchChatApi>();
        chat.SendShoutoutAsync(Channel, Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success());
        chat.SendAnnouncementAsync(
                Channel,
                Arg.Any<string>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success());
        ITwitchUsersApi users = Substitute.For<ITwitchUsersApi>();
        TwitchUser korean = User("123456", "keiraravt") with { DisplayName = "케이라라" };
        users
            .GetUsersByIdsAsync(Arg.Any<IReadOnlyList<string>>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success<IReadOnlyList<TwitchUser>>([korean]));
        ITemplateResolver resolver = TestTemplateResolver.Create();
        ITtsDispatchService tts = Substitute.For<ITtsDispatchService>();
        tts.RequestSpeakAsync(Arg.Any<TtsSpeakRequest>(), Arg.Any<CancellationToken>())
            .Returns(
                Result.Success(
                    new TtsDispatchOutcome(TtsDispatchDisposition.Dispatched, "v", "p", 0, 0, null)
                )
            );
        AuthDbContext db = AuthTestBuilder.NewContext();
        db.Channels.Add(
            new()
            {
                Id = Channel,
                Name = "stoney",
                NameNormalized = "stoney",
                OwnerUserId = Guid.NewGuid(),
                ShoutoutTemplate = "Go follow @{target.name}, they stream great!",
            }
        );
        await db.SaveChangesAsync();
        ShoutoutAction sut = ShoutoutTestFactory.Create(
            chat,
            users,
            Substitute.For<IChannelRegistry>(),
            db,
            resolver,
            tts,
            TimeProvider.System
        );

        await sut.ExecuteAsync(
            Ctx(),
            new()
            {
                Type = "shoutout",
                Parameters = new()
                {
                    ["user_id"] = JsonSerializer.SerializeToElement("123456"),
                    ["tts"] = JsonSerializer.SerializeToElement(true),
                },
            }
        );

        await chat.Received(1)
            .SendAnnouncementAsync(
                Channel,
                "Go follow @keiraravt, they stream great!",
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            );
        await tts.Received(1)
            .RequestSpeakAsync(
                Arg.Is<TtsSpeakRequest>(r =>
                    r.Text == "Go follow @케이라라, they stream great!"
                    && !r.Text.Contains("keiraravt")
                ),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task Tts_true_speaks_the_announcement_but_tts_omitted_stays_silent()
    {
        ITwitchChatApi chat = Substitute.For<ITwitchChatApi>();
        chat.SendShoutoutAsync(Channel, Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success());
        chat.SendAnnouncementAsync(
                Channel,
                Arg.Any<string>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success());
        ITwitchUsersApi users = Substitute.For<ITwitchUsersApi>();
        users
            .GetUsersByIdsAsync(Arg.Any<IReadOnlyList<string>>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success<IReadOnlyList<TwitchUser>>([User("123456", "numerictarget")]));
        ITemplateResolver resolver = TestTemplateResolver.Create();
        ITtsDispatchService tts = Substitute.For<ITtsDispatchService>();
        tts.RequestSpeakAsync(Arg.Any<TtsSpeakRequest>(), Arg.Any<CancellationToken>())
            .Returns(
                Result.Success(
                    new TtsDispatchOutcome(TtsDispatchDisposition.Dispatched, "v", "p", 0, 0, null)
                )
            );
        AuthDbContext db = AuthTestBuilder.NewContext();
        db.Channels.Add(
            new()
            {
                Id = Channel,
                Name = "stoney",
                NameNormalized = "stoney",
                OwnerUserId = Guid.NewGuid(),
            }
        );
        await db.SaveChangesAsync();
        ShoutoutAction sut = ShoutoutTestFactory.Create(
            chat,
            users,
            Substitute.For<IChannelRegistry>(),
            db,
            resolver,
            tts,
            TimeProvider.System
        );

        // Manual invocation (e.g. chat-triggered !so): tts:true speaks the announcement.
        await sut.ExecuteAsync(
            Ctx(),
            new()
            {
                Type = "shoutout",
                Parameters = new()
                {
                    ["user_id"] = JsonSerializer.SerializeToElement("123456"),
                    ["tts"] = JsonSerializer.SerializeToElement(true),
                },
            }
        );
        // The bot gives the shoutout, so the line speaks in the bot's voice. The target is attribution
        // only (RequestedByTwitchUserId), never the voice.
        await tts.Received(1)
            .RequestSpeakAsync(
                Arg.Is<TtsSpeakRequest>(r =>
                    r.RequestedByTwitchUserId == "123456"
                    && r.RequestedByDisplayName == "numerictarget"
                    && r.Speaker == TtsSpeaker.Bot
                ),
                Arg.Any<CancellationToken>()
            );

        // Automated invocation (e.g. presence-detection): tts omitted stays silent.
        tts.ClearReceivedCalls();
        await sut.ExecuteAsync(Ctx(), Shoutout("123456"));
        await tts.DidNotReceiveWithAnyArgs().RequestSpeakAsync(default!);
    }

    /// <summary>
    /// An automated (not manual, not raid) shoutout skipped by cooldown must be visible to the invoker as a distinguishable, non-generic
    /// outcome — not collapsed into the same bare "success" a real shoutout produces, and not silent (a
    /// debug-only log the chat-side caller never sees). Proves the returned Output actually names the reason,
    /// and that no shoutout/announcement Helix calls happen while the cooldown is live.
    /// </summary>
    [Fact]
    public async Task A_shoutout_skipped_by_global_cooldown_reports_a_distinguishable_visible_outcome()
    {
        ITwitchChatApi chat = Substitute.For<ITwitchChatApi>();
        chat.SendShoutoutAsync(Channel, Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success());
        chat.SendAnnouncementAsync(
                Channel,
                Arg.Any<string>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success());
        ITwitchUsersApi users = Substitute.For<ITwitchUsersApi>();
        users
            .GetUsersByIdsAsync(Arg.Any<IReadOnlyList<string>>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success<IReadOnlyList<TwitchUser>>([User("123456", "numerictarget")]));
        IChannelRegistry registry = Substitute.For<IChannelRegistry>();
        ChannelContext channelCtx = new()
        {
            BroadcasterId = Channel,
            TwitchChannelId = "tw-channel",
            ChannelName = "stoney",
        };
        channelCtx.LastGlobalShoutout = TimeProvider.System.GetUtcNow();
        registry.Get(Channel).Returns(channelCtx);

        ShoutoutAction sut = ShoutoutTestFactory.Create(
            chat,
            users,
            registry,
            AuthTestBuilder.NewContext(),
            TestTemplateResolver.Create(),
            Substitute.For<ITtsDispatchService>(),
            TimeProvider.System
        );

        ActionResult result = await sut.ExecuteAsync(AutomatedCtx(), Shoutout("123456"));

        result.Succeeded.Should().BeTrue();
        result.Output.Should().NotBeNullOrWhiteSpace();
        result.Output.Should().Contain("cooldown");
        await chat.DidNotReceiveWithAnyArgs().SendShoutoutAsync(default, default!);
        await chat.DidNotReceiveWithAnyArgs().SendAnnouncementAsync(default, default!, default);
    }

    [Fact]
    public async Task A_template_override_wins_over_the_channels_stored_template_and_resolves_variables()
    {
        (ShoutoutAction sut, ITwitchChatApi chat, ITwitchUsersApi _) = Build();

        PipelineExecutionContext ctx = Ctx();
        ctx.Variables["line"] = "Certified banger alert: {target}!";

        ActionResult result = await sut.ExecuteAsync(
            ctx,
            new()
            {
                Type = "shoutout",
                Parameters = new()
                {
                    ["user_id"] = JsonSerializer.SerializeToElement("123456"),
                    ["template"] = JsonSerializer.SerializeToElement("{line}"),
                },
            }
        );

        result.Succeeded.Should().BeTrue();
        await chat.Received(1)
            .SendAnnouncementAsync(
                Channel,
                "Certified banger alert: numerictarget!",
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            );
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("@")]
    public async Task A_missing_user_fails_with_the_legacy_text_that_reaches_chat(string userId)
    {
        (ShoutoutAction sut, ITwitchChatApi chat, ITwitchUsersApi _) = Build();

        PipelineExecutionContext ctx = Ctx();

        ActionResult result = await sut.ExecuteAsync(ctx, Shoutout(userId));

        result.Succeeded.Should().BeFalse();
        result.ErrorMessage.Should().Be("You need to specify a user to shoutout!");
        ctx.FailureReply.Should().Be("You need to specify a user to shoutout!");
        await chat.DidNotReceiveWithAnyArgs().SendShoutoutAsync(default, default!);
    }

    [Fact]
    public async Task A_shoutout_twitch_refuses_while_offline_says_the_stream_must_be_live()
    {
        ITwitchChatApi chat = Substitute.For<ITwitchChatApi>();
        chat.SendShoutoutAsync(Channel, Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Result.Failure("Bad Request", TwitchErrorCodes.TwitchError));
        ITwitchUsersApi users = Substitute.For<ITwitchUsersApi>();
        users
            .GetUsersByIdsAsync(Arg.Any<IReadOnlyList<string>>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success<IReadOnlyList<TwitchUser>>([User("123456", "numerictarget")]));
        IChannelRegistry registry = Substitute.For<IChannelRegistry>();
        registry
            .Get(Channel)
            .Returns(
                new ChannelContext
                {
                    BroadcasterId = Channel,
                    TwitchChannelId = "tw-channel",
                    ChannelName = "stoney",
                    IsLive = false,
                }
            );
        ShoutoutAction sut = ShoutoutTestFactory.Create(
            chat,
            users,
            registry,
            AuthTestBuilder.NewContext(),
            TestTemplateResolver.Create(),
            Substitute.For<ITtsDispatchService>(),
            TimeProvider.System
        );
        PipelineExecutionContext ctx = Ctx();

        ActionResult result = await sut.ExecuteAsync(ctx, Shoutout("123456"));

        result.Succeeded.Should().BeFalse();
        ctx.FailureReply.Should().Be("Shoutouts only work while the stream is live.");
    }

    [Fact]
    public async Task An_unexpected_error_fails_with_the_legacy_text_and_sends_nothing()
    {
        (ShoutoutAction sut, ITwitchChatApi chat, ITwitchUsersApi users) = Build();
        users
            .GetUsersByIdsAsync(Arg.Any<IReadOnlyList<string>>(), Arg.Any<CancellationToken>())
            .Returns<Result<IReadOnlyList<TwitchUser>>>(_ =>
                throw new InvalidOperationException("boom")
            );

        ActionResult result = await sut.ExecuteAsync(Ctx(), Shoutout("123456"));

        result.Succeeded.Should().BeFalse();
        result.ErrorMessage.Should().Be("An error occurred while processing the shoutout.");
        await chat.DidNotReceiveWithAnyArgs().SendShoutoutAsync(default, default!);
        await chat.DidNotReceiveWithAnyArgs().SendAnnouncementAsync(default, default!, default);
    }
}
