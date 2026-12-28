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

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Abstractions.Templating;
using NomNomzBot.Application.Commands.Builtin;
using NomNomzBot.Application.Commands.Services;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Security;
using NomNomzBot.Application.Contracts.Tts;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Domain.Chat.Interfaces;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Commands.Builtins;
using NomNomzBot.Infrastructure.Platform.Security;
using NomNomzBot.Infrastructure.Stream;
using NomNomzBot.Infrastructure.Stream.Clips;
using NomNomzBot.Infrastructure.Stream.PipelineActions;
using NomNomzBot.Infrastructure.Tests.Chat;
using NomNomzBot.Infrastructure.Tests.Commands.Builtins;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Stream.PipelineActions;

/// <summary>Wires the real shoutout action, sender, queue and worker around substituted Twitch seams.</summary>
internal static class ShoutoutTestFactory
{
    public static ShoutoutAction Create(
        ITwitchChatApi chat,
        ITwitchUsersApi users,
        IChannelRegistry registry,
        IApplicationDbContext db,
        ITemplateResolver resolver,
        ITtsDispatchService tts,
        TimeProvider time,
        IShoutoutQueue? queue = null,
        ITwitchChannelsApi? channels = null,
        IChatProvider? botChat = null,
        ITwitchStreamsApi? streams = null,
        ICommandInvoker? invoker = null,
        IYouTubeShoutoutSender? youTube = null,
        IShoutoutClipPlayer? clipPlayer = null
    ) =>
        new(
            users,
            channels ?? NoChannelInfo(),
            streams ?? NoStream(),
            registry,
            queue ?? new ShoutoutQueue(),
            Sender(chat, registry, db, tts, time, invoker),
            botChat ?? Substitute.For<IChatProvider>(),
            resolver,
            Composer(resolver),
            time,
            NullLogger<ShoutoutAction>.Instance,
            TestMentionTargets.LoginsOnly(),
            db,
            youTube,
            clipPlayer
        );

    /// <summary>A channels client whose category lookup fails — the shoutout then falls back to its default game text.</summary>
    public static ITwitchChannelsApi NoChannelInfo()
    {
        ITwitchChannelsApi channels = Substitute.For<ITwitchChannelsApi>();
        channels
            .GetChannelInformationByTwitchIdsAsync(
                Arg.Any<IReadOnlyList<string>>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(
                Task.FromResult(
                    Result.Failure<IReadOnlyList<TwitchChannelInformation>>(
                        "no info",
                        TwitchErrorCodes.TwitchError
                    )
                )
            );
        return channels;
    }

    /// <summary>A streams client that reports nobody live: the target is offline.</summary>
    public static ITwitchStreamsApi NoStream()
    {
        ITwitchStreamsApi streams = Substitute.For<ITwitchStreamsApi>();
        streams
            .GetStreamsAsync(
                Arg.Any<TwitchStreamsFilter>(),
                Arg.Any<TwitchPageRequest>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Task.FromResult(Result.Success(new TwitchPage<TwitchStream>([], null, 0))));
        return streams;
    }

    /// <summary>The real composer over the given resolver, with no platform text and no channel override set.</summary>
    public static BuiltinResponseComposer Composer(ITemplateResolver resolver)
    {
        IPlatformBuiltinReplyDefaults platform = Substitute.For<IPlatformBuiltinReplyDefaults>();
        platform
            .GetAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<string?>(null));
        return new(resolver, platform, FakeChannelBuiltinReplies.None);
    }

    public static ShoutoutSender Sender(
        ITwitchChatApi chat,
        IChannelRegistry registry,
        IApplicationDbContext db,
        ITtsDispatchService tts,
        TimeProvider time,
        ICommandInvoker? invoker = null
    )
    {
        ServiceCollection services = new();

        if (invoker is not null)
            services.AddSingleton(invoker);

        return new(
            chat,
            registry,
            db,
            tts,
            time,
            services.BuildServiceProvider(),
            NullLogger<ShoutoutSender>.Instance
        );
    }

    public static ShoutoutQueueWorker Worker(
        IShoutoutQueue queue,
        ITwitchChatApi chat,
        IChannelRegistry registry,
        IApplicationDbContext db,
        ITtsDispatchService tts,
        TimeProvider time,
        IOutboundSanctionAccessor? sanctions = null
    )
    {
        ServiceCollection services = new();
        services.AddScoped<IShoutoutSender>(_ => Sender(chat, registry, db, tts, time));
        services.AddSingleton(db);
        ServiceProvider provider = services.BuildServiceProvider();
        return new(
            queue,
            sanctions ?? new OutboundSanctionAccessor(),
            registry,
            provider.GetRequiredService<IServiceScopeFactory>(),
            time,
            NullLogger<ShoutoutQueueWorker>.Instance
        );
    }
}
