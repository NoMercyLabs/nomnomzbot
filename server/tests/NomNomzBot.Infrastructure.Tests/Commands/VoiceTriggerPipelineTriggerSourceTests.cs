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
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Abstractions.Templating;
using NomNomzBot.Application.Chat.Services;
using NomNomzBot.Application.Commands.Services;
using NomNomzBot.Application.Contracts.Security;
using NomNomzBot.Application.Contracts.Tts;
using NomNomzBot.Domain.Chat.Interfaces;
using NomNomzBot.Domain.Commands.Events;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Commands;
using NomNomzBot.Infrastructure.Platform.Eventing;
using NomNomzBot.Infrastructure.Platform.Security;
using NomNomzBot.Infrastructure.Platform.Templating;
using NomNomzBot.Infrastructure.Tests.Chat;
using NomNomzBot.Infrastructure.Tests.Supporters;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Commands;

/// <summary>
/// Drives the real handler path for <c>voice.trigger_fired</c> (VoiceTriggerPipelineTriggerSource → the real
/// EventResponseExecutor → the real TemplateResolver) and asserts the chat message actually sent carries the
/// voice variables the trigger source set.
/// </summary>
public sealed class VoiceTriggerPipelineTriggerSourceTests
{
    private static readonly Guid Channel = Guid.Parse("0192c500-0000-7000-9000-0000000d4a2e");

    [Fact]
    public async Task A_voice_trigger_response_template_resolves_word_count_and_sticker()
    {
        using SupporterTestDbContext db = SupporterTestDbContext.New();
        db.EventResponses.Add(
            new()
            {
                Id = Guid.CreateVersion7(),
                BroadcasterId = Channel,
                EventType = "voice.trigger_fired",
                ResponseType = "chat_message",
                Message = "Heard {voice.word} x{voice.count} {voice.sticker}",
                IsEnabled = true,
            }
        );
        await db.SaveChangesAsync();

        IChatProvider chat = Substitute.For<IChatProvider>();
        chat.SendMessageAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(true));

        ServiceCollection services = new();
        services.AddSingleton<IApplicationDbContext>(db);
        services.AddSingleton<IChannelRegistry>(Substitute.For<IChannelRegistry>());
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<ILogger<TemplateResolver>>(NullLogger<TemplateResolver>.Instance);
        services.AddSingleton<ITemplateResolver, TemplateResolver>();
        services.AddSingleton(chat);
        services.AddSingleton<IReplyDispatcher>(TestReplyDispatcher.OverProvider(chat));
        services.AddSingleton<IOutboundSanctionAccessor>(new OutboundSanctionAccessor());
        services.AddSingleton<IEventResponseOverlayNotifier>(
            Substitute.For<IEventResponseOverlayNotifier>()
        );
        services.AddSingleton(Substitute.For<ITtsDispatchService>());
        services.AddSingleton<IPipelineEngine>(Substitute.For<IPipelineEngine>());
        services.AddSingleton(Substitute.For<ICommandInvoker>());
        services.AddSingleton<ILogger<EventResponseExecutor>>(
            NullLogger<EventResponseExecutor>.Instance
        );
        services.AddSingleton<IEventResponseExecutor, EventResponseExecutor>();
        services.AddSingleton<ILogger<VoiceTriggerPipelineTriggerSource>>(
            NullLogger<VoiceTriggerPipelineTriggerSource>.Instance
        );
        ServiceProvider provider = services.BuildServiceProvider();

        VoiceTriggerPipelineTriggerSource handler = new(
            provider.GetRequiredService<IServiceScopeFactory>(),
            provider.GetRequiredService<IPipelineEngine>(),
            provider.GetRequiredService<ILogger<VoiceTriggerPipelineTriggerSource>>()
        );

        VoiceTriggerFiredEvent fired = new()
        {
            EventId = Guid.CreateVersion7(),
            BroadcasterId = Channel,
            VoiceTriggerId = Guid.CreateVersion7(),
            Word = "hello",
            NewCount = 3,
            StickerImageUrl = "https://cdn.example/sticker.png",
        };

        await handler.HandleAsync(fired);

        await chat.Received(1)
            .SendMessageAsync(
                Channel,
                "Heard hello x3 https://cdn.example/sticker.png",
                Arg.Any<CancellationToken>()
            );
    }
}
