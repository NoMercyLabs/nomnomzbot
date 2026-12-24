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

using Microsoft.EntityFrameworkCore;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Notifications.Dtos;
using NomNomzBot.Application.Notifications.Services;
using NomNomzBot.Domain.EventStore.Entities;
using NomNomzBot.Domain.Obs.Events;
using NomNomzBot.Domain.Widgets.Events;

namespace NomNomzBot.Infrastructure.Notifications.Sources;

/// <summary>
/// Actions a widget or script ran as the owner that started and then failed
/// (<see cref="OwnerActionFailedEvent"/>): an OBS input that stayed loud, a sound that never played. The streamer
/// would otherwise see nothing but a console line in the widget. The event is read back from the journal over the
/// last <see cref="Window"/>. Repeats of one action by one caller are one item that counts them. The item names
/// the caller, says the cause in plain words and links to the thing itself; the raw error stays in the journal.
/// <para>
/// One exception: failures caused by OBS not being connected share ONE root cause, so they fold into a single
/// "OBS is not connected" item that counts them (<see cref="ObsNotConnectedKey"/>). The folded failures stay in
/// the journal; only the warning surface folds them. The item disappears when OBS connects again (a direct
/// session established, or a bridge leader online), and a failure after that starts a new item.
/// </para>
/// </summary>
public sealed class OwnerActionFailureSource(IApplicationDbContext db, TimeProvider clock)
    : IActionRequiredSource
{
    private const string KeyPrefix = "owner-action-failed:";
    private const string ObsNotConnectedKey = KeyPrefix + "obs-not-connected";

    // The transport codes that mean "there is no OBS to talk to", as opposed to OBS refusing one request.
    private static readonly string[] ObsNotConnectedCodes =
    [
        "OBS_NOT_CONNECTED",
        "OBS_BRIDGE_OFFLINE",
        "OBS_ADDRESS_NOT_PUBLIC",
    ];

    /// <summary>How long a failure stays in the inbox — long enough to cover one stream.</summary>
    public static readonly TimeSpan Window = TimeSpan.FromHours(24);

    public string SourceKey => "owner_action_failed";

    public IReadOnlyCollection<string> KeyPrefixes { get; } = [KeyPrefix];

    // The connect signals are here so the notice clears over the socket the moment OBS comes back.
    public IReadOnlyCollection<string> InvalidatingEventTypes { get; } =
    [
        nameof(OwnerActionFailedEvent),
        nameof(ObsConnectionEstablishedEvent),
        nameof(ObsBridgeStateChangedEvent),
    ];

    public async Task<Result<List<ActionRequiredItemDto>>> GetItemsAsync(
        Guid channelId,
        IReadOnlySet<string> dismissedKeys,
        CancellationToken cancellationToken = default
    )
    {
        DateTime since = clock.GetUtcNow().UtcDateTime - Window;
        List<EventJournal> failures = await LoadFailuresAsync(channelId, since, cancellationToken);
        DateTime? lastConnectedAt = await LastObsConnectedAtAsync(
            channelId,
            since,
            cancellationToken
        );

        List<OwnerActionFailure> open =
        [
            .. failures
                .Select(OwnerActionFailure.FromJournal)
                .Where(failure => !dismissedKeys.Contains(KeyPrefix + failure.EventId)),
        ];

        OwnerActionCallers callers = await LoadCallersAsync(channelId, cancellationToken);
        List<ActionRequiredItemDto> items =
        [
            .. Fold(open.Where(failure => !IsObsNotConnected(failure)))
                .Select(repeats => ToItem(repeats, callers)),
        ];

        // A failure from before OBS connected again is history, not a standing problem.
        List<OwnerActionFailure> notConnected =
        [
            .. open.Where(failure =>
                IsObsNotConnected(failure)
                && (lastConnectedAt is null || failure.OccurredAt > lastConnectedAt)
            ),
        ];
        if (notConnected.Count > 0)
            items.Add(ToObsNotConnectedItem(notConnected));

        return Result.Success(items);
    }

    public async Task<Result<List<string>>> ResolveDismissalKeysAsync(
        Guid channelId,
        string itemId,
        CancellationToken cancellationToken = default
    )
    {
        // A folded item stands for every failure it counts, so dismissing it dismisses each of them.
        DateTime since = clock.GetUtcNow().UtcDateTime - Window;
        List<OwnerActionFailure> failures =
        [
            .. (await LoadFailuresAsync(channelId, since, cancellationToken)).Select(
                OwnerActionFailure.FromJournal
            ),
        ];

        IEnumerable<OwnerActionFailure> counted = (itemId == ObsNotConnectedKey) switch
        {
            true => failures.Where(IsObsNotConnected),
            false => Fold(failures.Where(failure => !IsObsNotConnected(failure)))
                .FirstOrDefault(repeats =>
                    repeats.Any(failure => KeyPrefix + failure.EventId == itemId)
                )
                ?? [],
        };
        List<string> keys = [.. counted.Select(failure => KeyPrefix + failure.EventId)];

        return Result.Success<List<string>>(keys.Count > 0 ? keys : [itemId]);
    }

    // One item per action and caller; the events arrive oldest first, so the last of a group is the newest.
    private static IEnumerable<IEnumerable<OwnerActionFailure>> Fold(
        IEnumerable<OwnerActionFailure> failures
    ) =>
        failures.GroupBy(failure =>
            (
                failure.Source,
                failure.ActionType,
                Caller: failure.CallerId?.ToString() ?? failure.Caller
            )
        );

    private async Task<OwnerActionCallers> LoadCallersAsync(
        Guid channelId,
        CancellationToken cancellationToken
    )
    {
        Dictionary<Guid, string> widgets = await db
            .Widgets.AsNoTracking()
            .Where(widget => widget.BroadcasterId == channelId && widget.DeletedAt == null)
            .ToDictionaryAsync(widget => widget.Id, widget => widget.Name, cancellationToken);
        Dictionary<Guid, string> scripts = await db
            .CodeScripts.AsNoTracking()
            .Where(script => script.BroadcasterId == channelId && script.DeletedAt == null)
            .ToDictionaryAsync(script => script.Id, script => script.Name, cancellationToken);
        return new(widgets, scripts);
    }

    private Task<List<EventJournal>> LoadFailuresAsync(
        Guid channelId,
        DateTime since,
        CancellationToken cancellationToken
    ) =>
        db
            .EventJournals.AsNoTracking()
            .Where(e =>
                e.BroadcasterId == channelId
                && e.EventType == nameof(OwnerActionFailedEvent)
                && e.OccurredAt >= since
            )
            .OrderBy(e => e.OccurredAt)
            .ToListAsync(cancellationToken);

    // When OBS last became reachable: a direct session was established, or a bridge reported a leader.
    private async Task<DateTime?> LastObsConnectedAtAsync(
        Guid channelId,
        DateTime since,
        CancellationToken cancellationToken
    )
    {
        List<EventJournal> signals = await db
            .EventJournals.AsNoTracking()
            .Where(e =>
                e.BroadcasterId == channelId
                && e.OccurredAt >= since
                && (
                    e.EventType == nameof(ObsConnectionEstablishedEvent)
                    || e.EventType == nameof(ObsBridgeStateChangedEvent)
                )
            )
            .OrderByDescending(e => e.OccurredAt)
            .ToListAsync(cancellationToken);

        EventJournal? latest = signals.FirstOrDefault(IsConnectSignal);
        return latest?.OccurredAt;
    }

    private static bool IsConnectSignal(EventJournal signal)
    {
        if (signal.EventType == nameof(ObsConnectionEstablishedEvent))
            return true;

        JObject? payload = signal.PayloadIsEncrypted ? null : ParsePayload(signal.Payload);
        return payload?.Value<bool>(nameof(ObsBridgeStateChangedEvent.HasLeader)) == true;
    }

    private static bool IsObsNotConnected(OwnerActionFailure failure) =>
        failure.ErrorCode is not null && ObsNotConnectedCodes.Contains(failure.ErrorCode);

    private static ActionRequiredItemDto ToObsNotConnectedItem(List<OwnerActionFailure> failures) =>
        new(
            Id: ObsNotConnectedKey,
            Kind: "obs_not_connected",
            Severity: "warning",
            TitleKey: "attention_obs_not_connected_title",
            MessageKey: "attention_obs_not_connected_message",
            Parameters: new() { ["count"] = failures.Count.ToString() },
            DetectedAt: failures.Max(failure => failure.OccurredAt),
            DeepLinkRoute: DeepLinkRoutes.Obs,
            SourceUserId: null,
            SourceUserName: null,
            Count: failures.Count,
            QueueItemIds: []
        );

    private static ActionRequiredItemDto ToItem(
        IEnumerable<OwnerActionFailure> repeats,
        OwnerActionCallers callers
    )
    {
        List<OwnerActionFailure> failures = [.. repeats];
        OwnerActionFailure latest = failures[^1];
        OwnerActionCaller caller = callers.Describe(latest);

        // Older raid recap events carry no code, and that step fails only when the overlay is closed.
        string cause = (latest is { Source: "pipeline", ErrorCode: null }) switch
        {
            true => ActionFailureCause.OverlayClosed,
            false => ActionFailureCause.FromCode(latest.ErrorCode ?? latest.Error),
        };

        return new ActionRequiredItemDto(
            Id: KeyPrefix + latest.EventId,
            Kind: "owner_action_failed",
            Severity: "warning",
            TitleKey: $"attention_action_failed_{caller.Kind}_title",
            MessageKey: $"attention_action_failed_{cause}_message",
            Parameters: new() { ["action"] = latest.ActionType, ["caller"] = caller.Name },
            DetectedAt: latest.OccurredAt,
            DeepLinkRoute: caller.Route,
            SourceUserId: null,
            SourceUserName: null,
            Count: failures.Count,
            QueueItemIds: []
        );
    }

    private static JObject? ParsePayload(string payload)
    {
        try
        {
            return JObject.Parse(payload);
        }
        catch (JsonReaderException)
        {
            return null;
        }
    }
}
