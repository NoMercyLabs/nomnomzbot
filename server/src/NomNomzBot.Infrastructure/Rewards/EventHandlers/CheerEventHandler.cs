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
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Chat.Services;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Domain.Rewards.Events;
using NomNomzBot.Infrastructure.Platform.Eventing;

namespace NomNomzBot.Infrastructure.Rewards.EventHandlers;

/// <summary>Handles bits/cheer events.</summary>
public sealed class CheerEventHandler
    : TwitchAlertHandlerBase<CheerEvent>,
        IEventHandler<CheerEvent>
{
    protected override string EventTypeKey => "channel.cheer";

    public CheerEventHandler(
        IServiceScopeFactory s,
        IPipelineEngine p,
        ILogger<CheerEventHandler> l
    )
        : base(s, p, l) { }

    protected override string? GetUserId(CheerEvent e) => e.IsAnonymous ? null : e.UserId;

    protected override string? GetUserDisplayName(CheerEvent e) =>
        e.IsAnonymous ? "Anonymous" : e.UserDisplayName;

    protected override string? GetUserLogin(CheerEvent e) => e.IsAnonymous ? null : e.UserLogin;

    protected override string? HeldViewerText(CheerEvent e) => e.IsAnonymous ? null : e.Message;

    protected override Dictionary<string, string> BuildVariables(CheerEvent e)
    {
        // Only Twitch has cheermotes: a Super Chat or a Kicks message is the viewer's own words.
        string message = (e.Provider == AuthEnums.Platform.Twitch) switch
        {
            true => CheermoteText.Strip(e.Message, e.Bits, []),
            false => e.Message,
        };
        return new(StringComparer.OrdinalIgnoreCase)
        {
            ["user.id"] = e.IsAnonymous ? string.Empty : e.UserId,
            ["bits"] = e.Bits.ToString(),
            // The bits of the message, the key {chat.message.bits} reads (a chat line seeds it the same way).
            ["user.bits"] = e.Bits.ToString(),
            ["message"] = message,
            ["also_said"] = AlsoSaidClause.From(message),
            ["anonymous"] = e.IsAnonymous ? "true" : "false",
            ["provider"] = e.Provider,
            // What the viewer paid, as the platform shows it: "$5.00" for a Super Chat, "500 bits" for a cheer.
            ["amount"] = e.AmountDisplay ?? $"{e.Bits} bits",
            ["currency"] = e.Currency ?? string.Empty,
        };
    }

    protected override async Task CompleteVariablesAsync(
        IServiceProvider services,
        CheerEvent e,
        Dictionary<string, string> variables,
        CancellationToken ct
    )
    {
        if (
            e.Provider != AuthEnums.Platform.Twitch
            || services.GetService<ICheermoteResolver>() is not { } cheermotes
        )
            return;

        IReadOnlyList<string> prefixes = await cheermotes.PrefixesAsync(e.BroadcasterId, ct);
        string message = CheermoteText.Strip(e.Message, e.Bits, prefixes);
        variables["message"] = message;
        variables["also_said"] = AlsoSaidClause.From(message);
    }

    protected override CheerEvent SampleEvent(DateTimeOffset now) =>
        new()
        {
            UserId = "100000002",
            UserDisplayName = "BitBaron",
            UserLogin = "bitbaron",
            Bits = 500,
            Message = "Cheer500 keep it up!",
            IsAnonymous = false,
        };

    public Task HandleAsync(CheerEvent @event, CancellationToken ct = default) =>
        HandleCoreAsync(@event, ct);
}
