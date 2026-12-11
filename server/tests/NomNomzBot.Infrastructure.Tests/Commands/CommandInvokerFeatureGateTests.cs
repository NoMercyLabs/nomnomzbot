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
using NomNomzBot.Application.Abstractions.Templating;
using NomNomzBot.Application.Chat.Services;
using NomNomzBot.Application.Commands.Builtin;
using NomNomzBot.Application.Commands.Services;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.CustomCode;
using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Application.Obs.Services;
using NomNomzBot.Domain.Chat.Interfaces;
using NomNomzBot.Domain.Commands.Enums;
using NomNomzBot.Domain.Commands.ValueObjects;
using NomNomzBot.Infrastructure.Commands;
using NomNomzBot.Infrastructure.Platform.Security;
using NomNomzBot.Infrastructure.Tests.AutomationApi;
using NomNomzBot.Infrastructure.Tests.Chat;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Commands;

/// <summary>
/// A direct run (dashboard, Deck) of a built-in whose feature area is inactive returns the reason to the caller
/// and never speaks in chat.
/// </summary>
public sealed class CommandInvokerFeatureGateTests
{
    private static readonly Guid Channel = Guid.Parse("0192a000-0000-7000-8000-00000000f311");

    [Fact]
    public async Task A_direct_sr_with_song_requests_off_fails_with_the_reason_and_sends_no_chat_message()
    {
        MusicChannelFixture music = new(songRequestsOn: false, provider: "spotify");
        (CommandInvoker invoker, IChatProvider chat) = Build(music);

        Result<InvocationOutcome> result = await invoker.InvokeAsync(
            Channel,
            new BindingTarget(BindingTargetKind.Command, "sr"),
            new InvocationContext(null, null, "some song", "deck")
        );

        result.IsSuccess.Should().BeTrue();
        result.Value.Succeeded.Should().BeFalse();
        result.Value.Error.Should().Be("Song requests are turned off.");
        await chat.DidNotReceiveWithAnyArgs().SendMessageAsync(default, default!, default);
        await music
            .Music.DidNotReceiveWithAnyArgs()
            .RequestTrackAsync(default!, default!, default, default, default, default);
    }

    [Fact]
    public async Task A_direct_sr_with_no_provider_fails_with_the_reason()
    {
        MusicChannelFixture music = new(songRequestsOn: true, provider: null);
        (CommandInvoker invoker, _) = Build(music);

        Result<InvocationOutcome> result = await invoker.InvokeAsync(
            Channel,
            new BindingTarget(BindingTargetKind.Command, "sr"),
            new InvocationContext(null, null, "some song", "deck")
        );

        result.Value.Succeeded.Should().BeFalse();
        result.Value.Error.Should().Be("No music provider is connected.");
    }

    [Fact]
    public async Task A_direct_sr_on_an_active_channel_still_runs_and_posts_its_reply()
    {
        MusicChannelFixture music = new(songRequestsOn: true, provider: "spotify");
        (CommandInvoker invoker, IChatProvider chat) = Build(music);

        Result<InvocationOutcome> result = await invoker.InvokeAsync(
            Channel,
            new BindingTarget(BindingTargetKind.Command, "sr"),
            new InvocationContext(null, null, "some song", "deck")
        );

        result.Value.Succeeded.Should().BeTrue();
        await chat.Received(1)
            .SendMessageAsync(Channel, Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    private static (CommandInvoker Invoker, IChatProvider Chat) Build(MusicChannelFixture music)
    {
        IChannelTwitchBotResolver bots = Substitute.For<IChannelTwitchBotResolver>();
        bots.ResolveAsync(Channel, Arg.Any<CancellationToken>())
            .Returns(new ChannelTwitchBot("bot-9", "NomNomzBotLive"));
        IChatProvider chat = Substitute.For<IChatProvider>();
        chat.SendMessageAsync(Channel, Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(true);
        IBuiltinCommandCatalog catalog = Substitute.For<IBuiltinCommandCatalog>();
        catalog.Get("sr").Returns(music.SongRequest);

        CommandInvoker invoker = new(
            AutomationTestDbContext.New(),
            Substitute.For<IPipelineEngine>(),
            Substitute.For<IOwnerActionService>(),
            bots,
            Substitute.For<ITemplateResolver>(),
            chat,
            TestReplyDispatcher.Over(
                Substitute.For<IInboundOriginChatSender>(),
                new RecordingChatOverlayLineSender(),
                chat,
                Substitute.For<IObsBrowserSourceRecoveryScheduler>(),
                bots
            ),
            catalog,
            new OutboundSanctionAccessor(),
            Substitute.For<IScriptRunner>(),
            music.Gate
        );
        return (invoker, chat);
    }
}
