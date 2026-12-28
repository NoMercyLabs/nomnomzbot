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

using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Abstractions.Templating;
using NomNomzBot.Application.Chat.Services;
using NomNomzBot.Application.Commands.Builtin;
using NomNomzBot.Application.Contracts.CustomCode;
using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Application.Obs.Services;
using NomNomzBot.Domain.Chat.Interfaces;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Chat;
using NomNomzBot.Infrastructure.Commands;
using NomNomzBot.Infrastructure.Platform.Security;
using NomNomzBot.Infrastructure.Tests.Chat;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Commands;

/// <summary>
/// One <see cref="CommandInvoker"/> over faked neighbours (chat, bot identity, templates, built-in catalog),
/// shared by every test that fires a command. The caller brings the database and the pipeline engine.
/// </summary>
internal sealed record CommandInvokerRig(
    CommandInvoker Invoker,
    IOwnerActionService Actions,
    IChannelTwitchBotResolver Bots,
    IChatProvider Chat,
    ITemplateResolver Templates,
    IBuiltinCommandCatalog Catalog,
    RecordingChatOverlayLineSender Overlay,
    IObsBrowserSourceRecoveryScheduler Recovery,
    BotMessageTagLedger Tags
)
{
    public static CommandInvokerRig Build(
        IApplicationDbContext db,
        IPipelineEngine engine,
        Guid channel,
        IChannelRegistry? channels = null,
        IOwnerActionService? ownerActions = null
    )
    {
        IOwnerActionService actions = ownerActions ?? Substitute.For<IOwnerActionService>();
        IChannelTwitchBotResolver bots = Substitute.For<IChannelTwitchBotResolver>();
        bots.ResolveAsync(channel, Arg.Any<CancellationToken>())
            .Returns(new ChannelTwitchBot("bot-9", "NomNomzBotLive"));

        ITemplateResolver templates = Substitute.For<ITemplateResolver>();
        templates
            .ResolveAsync(
                Arg.Any<string>(),
                Arg.Any<IDictionary<string, string>>(),
                Arg.Any<Guid?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(call => "resolved:" + call.Arg<string>());
        IChatProvider chat = Substitute.For<IChatProvider>();
        chat.SendMessageAsync(channel, Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(true);

        IBuiltinCommandCatalog catalog = Substitute.For<IBuiltinCommandCatalog>();
        catalog.Get(Arg.Any<string>()).Returns((IBuiltinCommand?)null);

        RecordingChatOverlayLineSender overlay = new();
        IObsBrowserSourceRecoveryScheduler recovery =
            Substitute.For<IObsBrowserSourceRecoveryScheduler>();
        BotMessageTagLedger tags = new(TimeProvider.System);

        CommandInvoker invoker = new(
            db,
            engine,
            actions,
            bots,
            templates,
            TestReplyDispatcher.Over(
                Substitute.For<IInboundOriginChatSender>(),
                overlay,
                chat,
                recovery,
                bots,
                tags: tags
            ),
            catalog,
            new OutboundSanctionAccessor(),
            Substitute.For<IScriptRunner>(),
            channels: channels
        );
        return new CommandInvokerRig(
            invoker,
            actions,
            bots,
            chat,
            templates,
            catalog,
            overlay,
            recovery,
            tags
        );
    }
}
