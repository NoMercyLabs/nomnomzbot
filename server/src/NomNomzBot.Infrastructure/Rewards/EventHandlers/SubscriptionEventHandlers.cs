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
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Domain.Rewards.Events;
using NomNomzBot.Infrastructure.Platform.Eventing;

namespace NomNomzBot.Infrastructure.Rewards.EventHandlers;

/// <summary>Twitch's own sub-tier codes ("1000"/"2000"/"3000"/"Prime") are not what a viewer reads as a tier —
/// the {{tier}} template variable must carry the human label ("1"/"2"/"3"/"Prime"), never the raw Helix code.</summary>
public static class TwitchSubTier
{
    public static string ToLabel(string? tier) =>
        tier switch
        {
            "1000" => "1",
            "2000" => "2",
            "3000" => "3",
            "Prime" or "prime" => "Prime",
            _ => tier ?? string.Empty,
        };
}

/// <summary>Handles new subscription events.</summary>
public sealed class NewSubscriptionEventHandler
    : TwitchAlertHandlerBase<NewSubscriptionEvent>,
        IEventHandler<NewSubscriptionEvent>
{
    protected override string EventTypeKey => "channel.subscribe";

    public NewSubscriptionEventHandler(
        IServiceScopeFactory s,
        IPipelineEngine p,
        ILogger<NewSubscriptionEventHandler> l
    )
        : base(s, p, l) { }

    protected override string? GetUserId(NewSubscriptionEvent e) => e.UserId;

    protected override string? GetUserDisplayName(NewSubscriptionEvent e) => e.UserDisplayName;

    protected override string? GetUserLogin(NewSubscriptionEvent e) => e.UserLogin;

    protected override Dictionary<string, string> BuildVariables(NewSubscriptionEvent e) =>
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["tier"] = TwitchSubTier.ToLabel(e.Tier),
            ["provider"] = e.Provider,
        };

    /// <summary>A gifted recipient did not subscribe themselves, so "just subscribed" must not fire for them —
    /// they are announced through <see cref="GiftSubscriptionReceivedEventHandler"/> instead.</summary>
    protected override bool Announces(NewSubscriptionEvent e) => !e.IsGift;

    protected override NewSubscriptionEvent SampleEvent(DateTimeOffset now) =>
        new()
        {
            UserId = "100000003",
            UserDisplayName = "SubSally",
            UserLogin = "subsally",
            Tier = "1000",
            IsGift = false,
        };

    public Task HandleAsync(NewSubscriptionEvent @event, CancellationToken ct = default) =>
        HandleCoreAsync(@event, ct);
}

/// <summary>Announces a gift recipient together with their gifter — the "X was gifted a sub by Y" response.</summary>
public sealed class GiftSubscriptionReceivedEventHandler
    : TwitchAlertHandlerBase<GiftSubscriptionReceivedEvent>,
        IEventHandler<GiftSubscriptionReceivedEvent>
{
    protected override string EventTypeKey => "channel.subscription.gift.received";

    /// <summary>An anonymous gifter has no name to put in the sentence, so it gets its own response wording.</summary>
    protected override string ResponseKeyFor(GiftSubscriptionReceivedEvent e) =>
        e.IsAnonymous ? "channel.subscription.gift.received.anonymous" : EventTypeKey;

    public GiftSubscriptionReceivedEventHandler(
        IServiceScopeFactory s,
        IPipelineEngine p,
        ILogger<GiftSubscriptionReceivedEventHandler> l
    )
        : base(s, p, l) { }

    protected override string? GetUserId(GiftSubscriptionReceivedEvent e) => e.RecipientUserId;

    protected override string? GetUserDisplayName(GiftSubscriptionReceivedEvent e) =>
        e.RecipientDisplayName;

    protected override string? GetUserLogin(GiftSubscriptionReceivedEvent e) => e.RecipientLogin;

    protected override Dictionary<string, string> BuildVariables(GiftSubscriptionReceivedEvent e) =>
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["gifter"] = e.IsAnonymous ? "Anonymous" : e.GifterDisplayName,
            ["gifter.id"] = e.IsAnonymous ? string.Empty : e.GifterUserId,
            ["tier"] = TwitchSubTier.ToLabel(e.Tier),
            ["anonymous"] = e.IsAnonymous ? "true" : "false",
            ["provider"] = e.Provider,
        };

    /// <summary>Every recipient is named, including each one inside a gift bomb — a big gift earns the noise
    /// (owner decision 2026-09-29); the bomb's own <see cref="GiftSubscriptionEvent"/> still announces the batch.</summary>
    protected override GiftSubscriptionReceivedEvent SampleEvent(DateTimeOffset now) =>
        new()
        {
            RecipientUserId = "100000010",
            RecipientDisplayName = "LuckyLuna",
            RecipientLogin = "luckyluna",
            GifterUserId = "100000011",
            GifterDisplayName = "GenerousGus",
            IsAnonymous = false,
            Tier = "1000",
        };

    public Task HandleAsync(GiftSubscriptionReceivedEvent @event, CancellationToken ct = default) =>
        HandleCoreAsync(@event, ct);
}

/// <summary>Handles resubscription events.</summary>
public sealed class ResubscriptionEventHandler
    : TwitchAlertHandlerBase<ResubscriptionEvent>,
        IEventHandler<ResubscriptionEvent>
{
    protected override string EventTypeKey => "channel.subscription.message";

    public ResubscriptionEventHandler(
        IServiceScopeFactory s,
        IPipelineEngine p,
        ILogger<ResubscriptionEventHandler> l
    )
        : base(s, p, l) { }

    protected override string? GetUserId(ResubscriptionEvent e) => e.UserId;

    protected override string? GetUserDisplayName(ResubscriptionEvent e) => e.UserDisplayName;

    protected override string? GetUserLogin(ResubscriptionEvent e) => e.UserLogin;

    protected override string? HeldViewerText(ResubscriptionEvent e) => e.Message;

    protected override Dictionary<string, string> BuildVariables(ResubscriptionEvent e) =>
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["tier"] = TwitchSubTier.ToLabel(e.Tier),
            ["months"] = e.CumulativeMonths.ToString(),
            // A hidden streak is empty: a long subscriber never reads "0 months in a row".
            ["streak"] = e.StreakMonths?.ToString() ?? string.Empty,
            ["message"] = e.Message ?? string.Empty,
            ["also_said"] = AlsoSaidClause.From(e.Message),
            ["provider"] = e.Provider,
        };

    protected override ResubscriptionEvent SampleEvent(DateTimeOffset now) =>
        new()
        {
            UserId = "100000003",
            UserDisplayName = "SubSally",
            UserLogin = "subsally",
            Tier = "2000",
            CumulativeMonths = 14,
            StreakMonths = 9,
            Message = "Fourteen months and still loving it!",
        };

    public Task HandleAsync(ResubscriptionEvent @event, CancellationToken ct = default) =>
        HandleCoreAsync(@event, ct);
}

/// <summary>Handles gift subscription events.</summary>
public sealed class GiftSubscriptionEventHandler
    : TwitchAlertHandlerBase<GiftSubscriptionEvent>,
        IEventHandler<GiftSubscriptionEvent>
{
    protected override string EventTypeKey => "channel.subscription.gift";

    // An anonymous gift keeps the regular gift key: that key carries the "Gift subs response" pipeline, whose
    // anonymous branch ({anonymous} = true) speaks the anonymous wording. With no pipeline on that key, the
    // executor falls back to the "channel.subscription.gift.anonymous" response text.
    public GiftSubscriptionEventHandler(
        IServiceScopeFactory s,
        IPipelineEngine p,
        ILogger<GiftSubscriptionEventHandler> l
    )
        : base(s, p, l) { }

    protected override string? GetUserId(GiftSubscriptionEvent e) =>
        e.IsAnonymous ? null : e.GifterUserId;

    protected override string? GetUserDisplayName(GiftSubscriptionEvent e) =>
        e.IsAnonymous ? "Anonymous" : e.GifterDisplayName;

    protected override string? GetUserLogin(GiftSubscriptionEvent e) =>
        e.IsAnonymous ? null : e.GifterLogin;

    protected override Dictionary<string, string> BuildVariables(GiftSubscriptionEvent e) =>
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["user.id"] = e.IsAnonymous ? string.Empty : e.GifterUserId,
            ["tier"] = TwitchSubTier.ToLabel(e.Tier),
            ["count"] = e.GiftCount.ToString(),
            ["anonymous"] = e.IsAnonymous ? "true" : "false",
            ["provider"] = e.Provider,
        };

    protected override GiftSubscriptionEvent SampleEvent(DateTimeOffset now) =>
        new()
        {
            GifterUserId = "100000011",
            GifterDisplayName = "GenerousGus",
            GifterLogin = "generousgus",
            Tier = "1000",
            GiftCount = 2,
            IsAnonymous = false,
            Recipients =
            [
                new GiftRecipient("100000010", "LuckyLuna"),
                new GiftRecipient("100000012", "HappyHana"),
            ],
        };

    public Task HandleAsync(GiftSubscriptionEvent @event, CancellationToken ct = default) =>
        HandleCoreAsync(@event, ct);
}
