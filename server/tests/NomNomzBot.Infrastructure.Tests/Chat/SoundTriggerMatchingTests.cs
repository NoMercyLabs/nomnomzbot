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
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Abstractions.Templating;
using NomNomzBot.Application.Chat.Services;
using NomNomzBot.Application.Commands.Builtin;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Sound.Services;
using NomNomzBot.Domain.Chat.Events;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Chat.EventHandlers;
using NomNomzBot.Infrastructure.Platform.Persistence;
using NomNomzBot.Infrastructure.Platform.RateLimiting;
using NomNomzBot.Infrastructure.Platform.Security;
using NomNomzBot.Infrastructure.Tests.Commands.Builtins;
using NomNomzBot.Infrastructure.Tests.Platform;
using NomNomzBot.Infrastructure.Tests.Sound;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Chat;

/// <summary>
/// Proves the soundboard trigger hot path: a bare, prefix-less chat word equal to a clip's trigger word resolves
/// the clip and pushes it to the overlay audio bus; the per-clip cooldown suppresses a second play inside the
/// window; a below-floor speaker is refused; and a clip that resolves as missing/disabled never plays. The
/// trigger word CLAIMS the line, so a keyword chat trigger never also fires for the same word.
/// </summary>
public sealed class SoundTriggerMatchingTests
{
    /// <summary>
    /// S021: a substitute <see cref="IInboundOriginChatSender"/> that mirrors the pre-S021
    /// <c>IChatProvider</c> mock default — an unconfigured send is a FAILURE (never a null-dereferencing
    /// <c>Result</c>, and never a silent success) — so <c>ChatMessageHandler.SendResponseAsync</c>'s
    /// reply-then-mention-fallback still exercises exactly as it did when the mock's default return was
    /// <c>false</c>. Tests that care about the actual send outcome configure their own <c>.Returns(...)</c>
    /// on top of this.
    /// </summary>
    private static IInboundOriginChatSender NoopChatSender()
    {
        IInboundOriginChatSender chat = Substitute.For<IInboundOriginChatSender>();
        chat.SendMessageAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Failure("not configured in this test"));
        chat.SendReplyAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Failure("not configured in this test"));
        return chat;
    }

    private static readonly Guid Broadcaster = Guid.Parse("019f6d00-6666-7000-8000-000000000001");
    private static readonly Guid ClipId = Guid.Parse("019f6d00-6666-7000-8000-0000000000c1");

    private static ChannelContext NewContext() =>
        new()
        {
            BroadcasterId = Broadcaster,
            TwitchChannelId = "tw-1",
            ChannelName = "stoney_eagle",
        };

    private static CachedSoundTrigger SoundTrigger(
        string word = "airhorn",
        int cooldownSeconds = 0,
        int minLevel = 0,
        Guid? clip = null
    ) =>
        new()
        {
            ClipId = clip ?? ClipId,
            TriggerWord = word,
            CooldownSeconds = cooldownSeconds,
            MinPermissionLevel = minLevel,
        };

    private static (
        ChatMessageHandler Sut,
        ISoundClipService Clips,
        ISoundClipOverlayNotifier Overlay,
        IInboundOriginChatSender Chat
    ) Build(ChannelContext ctx, bool resolveSucceeds = true)
    {
        ISoundClipService clips = Substitute.For<ISoundClipService>();
        clips
            .ResolveForPlaybackAsync(
                Broadcaster,
                ClipId.ToString(),
                Arg.Any<int?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(
                resolveSucceeds switch
                {
                    true => Result<SoundPlaybackDto>.Success(
                        new(ClipId, "https://cdn/clip.mp3", 80, 1200)
                    ),
                    false => Result<SoundPlaybackDto>.Failure(
                        "Sound clip not found or disabled.",
                        "NOT_FOUND"
                    ),
                }
            );
        return Build(ctx, clips);
    }

    private static (
        ChatMessageHandler Sut,
        ISoundClipService Clips,
        ISoundClipOverlayNotifier Overlay,
        IInboundOriginChatSender Chat
    ) Build(ChannelContext ctx, ISoundClipService clips)
    {
        IChannelRegistry registry = Substitute.For<IChannelRegistry>();
        registry.Get(ctx.BroadcasterId).Returns(ctx);
        ISoundClipOverlayNotifier overlay = Substitute.For<ISoundClipOverlayNotifier>();

        // The handler resolves the (scoped) sound services from a fresh scope on the hot path.
        ServiceProvider provider = new ServiceCollection()
            .AddScoped(_ => clips)
            .AddScoped(_ => overlay)
            .BuildServiceProvider();

        IInboundOriginChatSender chat = NoopChatSender();

        // Empty catalog + template resolver so no chat-trigger/builtin path interferes.
        IBuiltinCommandCatalog builtins = Substitute.For<IBuiltinCommandCatalog>();
        builtins.Get(Arg.Any<string>()).Returns((IBuiltinCommand?)null);

        ChatMessageHandler sut = new(
            registry,
            provider.GetRequiredService<IServiceScopeFactory>(),
            new CooldownManager(TimeProvider.System),
            TestReplyDispatcher.Over(chat),
            Substitute.For<IPipelineEngine>(),
            builtins,
            Substitute.For<ITemplateResolver>(),
            Substitute.For<IEventBus>(),
            new(),
            TimeProvider.System,
            new OutboundSanctionAccessor(),
            TestBuiltinComposer.Create(),
            NullLogger<ChatMessageHandler>.Instance
        );
        return (sut, clips, overlay, chat);
    }

    private static ChatMessageReceivedEvent Line(
        string message,
        bool isModerator = false,
        string userId = "tw-viewer-1",
        Guid? channel = null
    ) =>
        new()
        {
            BroadcasterId = channel ?? Broadcaster,
            MessageId = "msg-1",
            TwitchBroadcasterId = "tw-1",
            UserId = userId,
            UserDisplayName = "Viewer",
            UserLogin = "viewer",
            Message = message,
            Fragments = [],
            Badges = [],
            IsSubscriber = false,
            IsVip = false,
            IsModerator = isModerator,
            IsBroadcaster = false,
        };

    [Fact]
    public async Task The_trigger_word_resolves_the_clip_and_pushes_it_to_the_overlay()
    {
        ChannelContext ctx = NewContext();
        ctx.SoundTriggers["airhorn"] = SoundTrigger();
        (ChatMessageHandler sut, _, ISoundClipOverlayNotifier overlay, _) = Build(ctx);

        // Case-insensitive whole-message match — the bare word plays the clip.
        await sut.HandleAsync(Line("AIRHORN"), CancellationToken.None);

        await overlay
            .Received(1)
            .PlaySoundAsync(
                Broadcaster,
                Arg.Is<SoundPlaybackDto>(p => p.ClipId == ClipId && p.Volume == 80),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task The_trigger_word_in_a_linked_chat_plays_the_clip_of_the_main_channel()
    {
        using LinkedChannelsDatabase database = new();
        Guid clip = await LinkedChannelSounds.SaveClipAsync(
            database,
            LinkedChannelsDatabase.Twitch
        );
        await using AppDbContext db = database.NewContext();
        ChannelContext ctx = LinkedChannelsDatabase.YouTubeInMemory();
        ctx.SoundTriggers["airhorn"] = SoundTrigger(clip: clip);
        (ChatMessageHandler sut, _, ISoundClipOverlayNotifier overlay, _) = Build(
            ctx,
            LinkedChannelSounds.Service(db)
        );

        await sut.HandleAsync(
            Line("airhorn", channel: LinkedChannelsDatabase.YouTube),
            CancellationToken.None
        );

        overlay
            .ReceivedCalls()
            .SelectMany(call => call.GetArguments())
            .OfType<SoundPlaybackDto>()
            .Select(playback => (playback.ClipId, playback.Volume))
            .Should()
            .Equal((clip, 40));
    }

    [Fact]
    public async Task The_cooldown_blocks_a_second_play_inside_the_window()
    {
        ChannelContext ctx = NewContext();
        ctx.SoundTriggers["airhorn"] = SoundTrigger(cooldownSeconds: 300);
        (ChatMessageHandler sut, _, ISoundClipOverlayNotifier overlay, _) = Build(ctx);

        await sut.HandleAsync(Line("airhorn"), CancellationToken.None);
        await sut.HandleAsync(Line("airhorn"), CancellationToken.None);

        await overlay
            .Received(1)
            .PlaySoundAsync(
                Arg.Any<Guid>(),
                Arg.Any<SoundPlaybackDto>(),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task A_below_permission_viewer_is_refused()
    {
        ChannelContext ctx = NewContext();
        ctx.SoundTriggers["airhorn"] = SoundTrigger(minLevel: 10); // moderator floor
        (ChatMessageHandler sut, ISoundClipService clips, ISoundClipOverlayNotifier overlay, _) =
            Build(ctx);

        await sut.HandleAsync(Line("airhorn"), CancellationToken.None);

        await overlay
            .DidNotReceiveWithAnyArgs()
            .PlaySoundAsync(default, default!, Arg.Any<CancellationToken>());
        await clips
            .DidNotReceiveWithAnyArgs()
            .ResolveForPlaybackAsync(default, default!, default, Arg.Any<CancellationToken>());

        // A moderator clears the floor and the clip plays.
        await sut.HandleAsync(Line("airhorn", isModerator: true), CancellationToken.None);
        await overlay
            .Received(1)
            .PlaySoundAsync(
                Arg.Any<Guid>(),
                Arg.Any<SoundPlaybackDto>(),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task A_clip_that_resolves_as_missing_or_disabled_does_not_fire()
    {
        ChannelContext ctx = NewContext();
        ctx.SoundTriggers["airhorn"] = SoundTrigger();
        (ChatMessageHandler sut, _, ISoundClipOverlayNotifier overlay, _) = Build(
            ctx,
            resolveSucceeds: false
        );

        await sut.HandleAsync(Line("airhorn"), CancellationToken.None);

        await overlay
            .DidNotReceiveWithAnyArgs()
            .PlaySoundAsync(default, default!, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task A_command_line_never_reaches_the_sound_trigger_surface()
    {
        ChannelContext ctx = NewContext();
        ctx.SoundTriggers["airhorn"] = SoundTrigger();
        (ChatMessageHandler sut, _, ISoundClipOverlayNotifier overlay, _) = Build(ctx);

        // The command prefix short-circuits before the non-command trigger surface.
        await sut.HandleAsync(Line("!airhorn"), CancellationToken.None);

        await overlay
            .DidNotReceiveWithAnyArgs()
            .PlaySoundAsync(default, default!, Arg.Any<CancellationToken>());
    }
}
