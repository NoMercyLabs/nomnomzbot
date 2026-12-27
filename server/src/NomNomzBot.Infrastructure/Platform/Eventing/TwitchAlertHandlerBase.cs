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
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Abstractions.Templating;
using NomNomzBot.Application.Commands.Services;
using NomNomzBot.Application.Contracts.CustomCode;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Platform;
using NomNomzBot.Infrastructure.Identity;

namespace NomNomzBot.Infrastructure.Platform.Eventing;

/// <summary>
/// Base class for stream engagement event handlers: builds the event's template variables, logs the event
/// to <c>ChannelEvents</c> (so the activity feed and analytics projections pick it up), and dispatches the
/// operator-configured response through <see cref="IEventResponseExecutor"/> — the one execution path all
/// trigger sources share. The response half is also an <see cref="IEventResponsePresenter"/>, so a dashboard
/// replay runs the exact same variables and response key without logging or re-running anything else.
/// </summary>
public abstract class TwitchAlertHandlerBase<TEvent> : IEventResponsePresenter, ITriggerSampleSource
    where TEvent : class, IDomainEvent
{
    protected abstract string EventTypeKey { get; }

    protected readonly IServiceScopeFactory ScopeFactory;
    protected readonly IPipelineEngine Pipeline;
    protected readonly ILogger Logger;

    protected TwitchAlertHandlerBase(
        IServiceScopeFactory scopeFactory,
        IPipelineEngine pipeline,
        ILogger logger
    )
    {
        ScopeFactory = scopeFactory;
        Pipeline = pipeline;
        Logger = logger;
    }

    /// <summary>
    /// The event-response key whose configured response runs for this event. Defaults to <see cref="EventTypeKey"/>
    /// (which still names the logged <c>ChannelEvents</c> row); a handler overrides it when one event needs a
    /// differently-worded response — e.g. an anonymous gifter — so that wording stays an editable template.
    /// </summary>
    protected virtual string ResponseKeyFor(TEvent @event) => EventTypeKey;

    protected abstract string? GetUserId(TEvent @event);
    protected abstract string? GetUserDisplayName(TEvent @event);

    /// <summary>
    /// The login of the viewer the event is about (lowercase, no spaces), or null when the event has none.
    /// Never derived from the display name: a display name in another script lowercases to a wrong login.
    /// </summary>
    protected virtual string? GetUserLogin(TEvent @event) => null;

    /// <summary>
    /// The event's own keys. The viewer identity (<c>user</c>, <c>user.name</c>, <c>user.id</c>) and the
    /// <c>target</c> copy of it are added by the base from <see cref="GetUserId"/>, <see cref="GetUserLogin"/>
    /// and <see cref="GetUserDisplayName"/>, so an override only adds what is specific to the event.
    /// </summary>
    protected abstract Dictionary<string, string> BuildVariables(TEvent @event);

    protected virtual string? HeldViewerText(TEvent @event) => null;

    /// <summary>
    /// Lets a handler fill the keys that need a service to read. Runs for a live event and a replay, before the
    /// held-text rule, so a held viewer's words are still emptied.
    /// </summary>
    protected virtual Task CompleteVariablesAsync(
        IServiceProvider services,
        TEvent @event,
        Dictionary<string, string> variables,
        CancellationToken ct
    ) => Task.CompletedTask;

    /// <summary>
    /// Runs the shared spam gate on the viewer's own text before anything else of a live event runs. A replay
    /// never calls it: the live event was already judged.
    /// </summary>
    private async Task<bool> CarriesSpamAsync(
        IServiceScope scope,
        TEvent @event,
        CancellationToken ct
    )
    {
        string? viewerText = HeldViewerText(@event);
        string? userId = GetUserId(@event);
        if (string.IsNullOrWhiteSpace(viewerText) || userId is null)
            return false;
        IViewerTextSpamGate? gate = scope.ServiceProvider.GetService<IViewerTextSpamGate>();
        return gate is not null
            && await gate.BlocksAsync(
                new ViewerTextEntry(
                    @event.BroadcasterId,
                    PlatformOf(@event),
                    EventTypeKey,
                    userId,
                    GetUserLogin(@event) ?? userId,
                    GetUserDisplayName(@event) ?? userId,
                    viewerText
                ),
                ct
            );
    }

    private static string PlatformOf(TEvent @event) =>
        @event switch
        {
            IProviderScopedEvent scoped => scoped.Provider,
            _ => AuthEnums.Platform.Twitch,
        };

    private async Task<Dictionary<string, string>> OutputVariablesAsync(
        IServiceScope scope,
        TEvent @event,
        CancellationToken ct
    )
    {
        Dictionary<string, string> variables = ComposeVariables(@event);
        await CompleteVariablesAsync(scope.ServiceProvider, @event, variables, ct);
        string? viewerText = HeldViewerText(@event);
        string? userId = GetUserId(@event);
        IHeldTextService? heldText = scope.ServiceProvider.GetService<IHeldTextService>();
        if (
            heldText is not null
            && userId is not null
            && !string.IsNullOrWhiteSpace(viewerText)
            && await heldText.IsTextHeldAsync(
                @event.BroadcasterId,
                userId,
                viewerText,
                ct,
                @event.OccurredAt,
                PlatformOf(@event)
            )
        )
        {
            variables["message"] = string.Empty;
            variables["also_said"] = string.Empty;
        }
        return variables;
    }

    /// <summary>Everything a template can use for one event: the event's own keys plus the viewer identity.</summary>
    private Dictionary<string, string> ComposeVariables(TEvent @event)
    {
        Dictionary<string, string> variables = BuildVariables(@event);
        variables.TryAdd("provider", PlatformOf(@event));
        TemplateSubject.SeedUser(
            variables,
            GetUserId(@event),
            GetUserLogin(@event),
            GetUserDisplayName(@event)
        );
        TemplateSubject.SeedUserPlatform(variables);
        return variables;
    }

    /// <summary>A realistic instance of the event, for a test run.</summary>
    protected abstract TEvent SampleEvent(DateTimeOffset now);

    public TriggerSample Sample(DateTimeOffset now)
    {
        ResponseTrigger trigger = TriggerFor(SampleEvent(now));
        return new(
            typeof(TEvent).Name,
            trigger.ResponseKey,
            trigger.UserId,
            trigger.UserDisplayName,
            trigger.Variables
        );
    }

    /// <summary>Renders a seconds count as chat-friendly text ("3 minutes", "45 seconds") instead of a raw
    /// number — shared by every handler that seeds a duration-typed template variable (ad breaks, timeouts,
    /// polls). Twitch-sourced durations run in whole minutes far more often than not, so a clean minute count
    /// only falls back to seconds when the value doesn't divide evenly.</summary>
    internal static string HumanDuration(int seconds)
    {
        if (seconds >= 60 && seconds % 60 == 0)
        {
            int minutes = seconds / 60;
            return $"{minutes} minute{(minutes == 1 ? "" : "s")}";
        }

        return $"{seconds} second{(seconds == 1 ? "" : "s")}";
    }

    /// <summary>
    /// Whether this event gets announced at all. Defaults to always; a handler overrides it when some events of
    /// its type must stay silent (e.g. a gifted sub's recipient-side notice). The live path and a replay both
    /// honour it, so a replay never says something the stream never heard.
    /// </summary>
    protected virtual bool Announces(TEvent @event) => true;

    /// <summary>
    /// Whether this event may speak in chat. Unlike <see cref="Announces"/> it still logs the event; a handler
    /// overrides it when only some events of its type get a response (a poll that was cut short stays silent).
    /// </summary>
    protected virtual bool Responds(TEvent @event) => true;

    /// <summary>
    /// Whether the live event may speak. Unlike <see cref="Responds"/> a replay ignores it: a person pressing
    /// replay asked for the response, so a ban made by hand stays quiet live yet still replays on request.
    /// </summary>
    protected virtual bool RespondsLive(TEvent @event) => true;

    /// <summary>
    /// Whether an event that gets no response still wakes the pipeline runs that wait for it. An event with a
    /// response always wakes them.
    /// </summary>
    protected virtual bool WakesWaits(TEvent @event) => false;

    public Type EventType => typeof(TEvent);

    protected async Task HandleCoreAsync(TEvent @event, CancellationToken ct)
    {
        Guid broadcasterId = @event.BroadcasterId;
        if (broadcasterId == Guid.Empty || !Announces(@event))
            return;

        using IServiceScope scope = ScopeFactory.CreateScope();
        IApplicationDbContext db =
            scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();

        if (await CarriesSpamAsync(scope, @event, ct))
        {
            Logger.LogWarning(
                "{EventType} for {BroadcasterId} carried spam text — nothing of it ran",
                EventTypeKey,
                broadcasterId
            );
            return;
        }

        Dictionary<string, string> variables = await OutputVariablesAsync(scope, @event, ct);
        await LogChannelEventAsync(db, @event, broadcasterId, ct, variables);
        ResponseTrigger trigger = TriggerFor(@event, variables);
        if (!Responds(@event) || !RespondsLive(@event))
        {
            if (WakesWaits(@event))
                await WakeWaitsAsync(scope, broadcasterId, trigger, ct);
            return;
        }

        // THE one execution path for configured responses — shared with every other trigger source. Live, it runs
        // beside the overlay alert instead of before it (DetachedEventResponseRunner).
        if (scope.ServiceProvider.GetService<DetachedEventResponseRunner>() is { } runner)
        {
            await runner.Start(
                broadcasterId,
                trigger.ResponseKey,
                trigger.UserId,
                trigger.UserDisplayName,
                trigger.Variables
            );
            return;
        }

        IEventResponseExecutor executor =
            scope.ServiceProvider.GetRequiredService<IEventResponseExecutor>();
        await executor.ExecuteAsync(
            broadcasterId,
            trigger.ResponseKey,
            trigger.UserId,
            trigger.UserDisplayName,
            trigger.Variables,
            ct
        );
    }

    private static async Task WakeWaitsAsync(
        IServiceScope scope,
        Guid broadcasterId,
        ResponseTrigger trigger,
        CancellationToken ct
    )
    {
        if (scope.ServiceProvider.GetService<DetachedEventResponseRunner>() is { } runner)
        {
            await runner.StartWaits(broadcasterId, trigger.ResponseKey, trigger.Variables);
            return;
        }

        IEventResponseExecutor executor =
            scope.ServiceProvider.GetRequiredService<IEventResponseExecutor>();
        await executor.WakeWaitsAsync(broadcasterId, trigger.ResponseKey, trigger.Variables, ct);
    }

    public async Task<EventResponseOutcome> ReplayAsync(IDomainEvent @event, CancellationToken ct)
    {
        if (
            @event is not TEvent typed
            || typed.BroadcasterId == Guid.Empty
            || !Announces(typed)
            || !Responds(typed)
        )
            return EventResponseOutcome.None;

        using IServiceScope scope = ScopeFactory.CreateScope();
        IEventResponseExecutor executor =
            scope.ServiceProvider.GetRequiredService<IEventResponseExecutor>();
        Dictionary<string, string> variables = await OutputVariablesAsync(scope, typed, ct);
        ResponseTrigger trigger = TriggerFor(typed, variables);
        return await executor.RunByHandAsync(
            typed.BroadcasterId,
            trigger.ResponseKey,
            trigger.UserId,
            trigger.UserDisplayName,
            trigger.Variables,
            EventResponseRun.Replay,
            ct
        );
    }

    private ResponseTrigger TriggerFor(
        TEvent @event,
        Dictionary<string, string>? variables = null
    ) =>
        new(
            ResponseKeyFor(@event),
            GetUserId(@event),
            GetUserDisplayName(@event),
            SeedTargetAlias(variables ?? ComposeVariables(@event))
        );

    /// <summary>Everything the executor needs for one event — built once, so live and replay never drift.</summary>
    private sealed record ResponseTrigger(
        string ResponseKey,
        string? UserId,
        string? UserDisplayName,
        Dictionary<string, string> Variables
    );

    /// <summary>
    /// {target.*} is documented (and, on the command path, wired via <c>ChatMessageHandler
    /// .BuildInitialVariables</c>) to resolve from a command argument — e.g. <c>!so &lt;name&gt;</c> seeds
    /// <c>target</c> from <c>{args.1}</c>. An event-response pipeline (raid/follow/sub/…) never has a
    /// command argument, so a shoutout (or any other action) referencing <c>{target.name}</c> in an
    /// automated event pipeline silently resolved empty. Since every built-in event trigger already has
    /// exactly one obvious subject — the triggering user — <c>target</c> transparently aliases to <c>user</c>
    /// here when the handler didn't set one explicitly, so <c>{target}</c> works the same way in both a
    /// command and an event-response pipeline without the operator needing to know the distinction.
    /// </summary>
    private static Dictionary<string, string> SeedTargetAlias(Dictionary<string, string> variables)
    {
        TemplateSubject.SeedTargetFromUser(variables);
        return variables;
    }

    // protected (not private) so the id-convergence + idempotency behavior can be unit-tested in isolation
    // against a ChannelEvents+Users context without wiring the full event-response execution path.
    protected async Task LogChannelEventAsync(
        IApplicationDbContext db,
        TEvent @event,
        Guid broadcasterId,
        CancellationToken ct,
        Dictionary<string, string>? variables = null
    )
    {
        try
        {
            // Key the row by the domain event's EventId — the SAME id TwitchChannelEventLogProjection uses (the
            // journal preserves it as EventRecord.EventId). This collapses the instant alert-handler write and the
            // later projection enrichment into ONE ChannelEvents row: the handler writes first (resolved UserId +
            // alert variables), the projection then folds its richer Data onto the same row. A fresh id here made
            // every alert event show up TWICE in the activity feed. Idempotent: if the projection (or an EventSub
            // re-delivery) already logged this EventId, skip — no duplicate, no spurious error log.
            string eventId = @event.EventId.ToString();
            if (await db.ChannelEvents.AnyAsync(e => e.Id == eventId, ct))
                return;

            variables ??= ComposeVariables(@event);

            // GetUserId returns the id on the event's platform; ChannelEvent.UserId is the internal Users.Id
            // Guid FK, so resolve it (null when the event has no user or the user is not yet persisted).
            string? externalUserId = GetUserId(@event);
            string platform =
                (@event as IProviderScopedEvent)?.Provider ?? AuthEnums.Platform.Twitch;
            Guid? userId = (externalUserId is null) switch
            {
                true => null,
                false => await db.UsersOnPlatform(platform, externalUserId)
                    .Select(u => (Guid?)u.Id)
                    .FirstOrDefaultAsync(ct),
            };

            db.ChannelEvents.Add(
                new()
                {
                    Id = eventId,
                    ChannelId = broadcasterId,
                    UserId = userId,
                    Type = EventTypeKey,
                    Data = JsonSerializer.Serialize(variables),
                    CreatedAt = @event.OccurredAt.UtcDateTime,
                }
            );
            await db.SaveChangesAsync(ct);
        }
        catch (Exception ex)
        {
            Logger.LogError(
                ex,
                "Failed to log ChannelEvent {EventType} for {Channel}",
                EventTypeKey,
                broadcasterId
            );
        }
    }
}
