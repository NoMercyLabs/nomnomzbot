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

using Microsoft.Extensions.Logging;
using NomNomzBot.Application.Abstractions.Eventing;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Games.Services;
using NomNomzBot.Application.Obs.Dtos;
using NomNomzBot.Application.Obs.Services;
using NomNomzBot.Application.Widgets.Services;
using NomNomzBot.Infrastructure.Obs.Recovery;

namespace NomNomzBot.Infrastructure.Games;

/// <summary>
/// The start gate for live rounds. Overlay presence comes from <see cref="IOverlayPresenceRegistry"/> (widget
/// attachment, which a dashboard preview never makes). With no OBS bridge a connected overlay is enough; with one,
/// the OBS browser source whose address carries the widget id must be on stream. A bot that cannot read OBS lets the
/// round start: a false refusal costs more than an unseen round.
/// </summary>
public sealed class LiveGameStartGate(
    IOverlayPresenceRegistry presence,
    IObsBridgeRegistry bridges,
    IObsControlService obs,
    IRealTimeNotifier notifier,
    LiveGameBlockedWarnings warnings,
    ILogger<LiveGameStartGate> logger
) : ILiveGameStartGate
{
    public const string OverlayNotConnected = "OVERLAY_NOT_CONNECTED";
    public const string OverlayNotOnStream = "OVERLAY_NOT_ON_STREAM";
    public const string BlockedEvent = "live-game.start-blocked";

    public async Task<Result> CheckAsync(
        Guid broadcasterId,
        string gameName,
        Guid? overlayWidgetId,
        CancellationToken ct = default
    )
    {
        if (
            overlayWidgetId is not { } widgetId
            || !presence.IsWidgetAttached(broadcasterId, widgetId)
        )
            return await RefuseAsync(
                broadcasterId,
                gameName,
                OverlayNotConnected,
                $"{gameName} did not start: its overlay is not connected. Add the overlay to OBS and make sure it is open.",
                ct
            );

        ObsBridgeStatusDto bridge = await bridges.GetStatusAsync(broadcasterId, ct);
        if (!bridge.HasLeader)
            return Result.Success();

        Result<IReadOnlyList<ObsBrowserSourceDto>> sources = await obs.GetBrowserSourcesAsync(
            broadcasterId,
            ct
        );
        if (sources.IsFailure)
            return Result.Success();

        List<string> names =
        [
            .. sources
                .Value.Where(s =>
                    ObsWidgetSourceAddress.TryGetWidgetId(s.Url, out Guid id) && id == widgetId
                )
                .Select(s => s.Name),
        ];
        if (names.Count == 0)
        {
            // No browser source maps to this widget (a channel-wide page, a proxied path): unknown, so allow.
            logger.LogInformation(
                "No OBS source maps to widget {WidgetId} for {BroadcasterId}; not gating {Game}",
                widgetId,
                broadcasterId,
                gameName
            );
            return Result.Success();
        }

        foreach (string name in names)
        {
            Result<ObsSourceStreamState> state = await obs.IsSourceOnStreamAsync(
                broadcasterId,
                name,
                ct
            );
            if (state.IsFailure || state.Value == ObsSourceStreamState.OnStream)
                return Result.Success();
        }

        return await RefuseAsync(
            broadcasterId,
            gameName,
            OverlayNotOnStream,
            $"{gameName} did not start: its OBS source is not on stream. Show its scene, or run the Studio Mode transition.",
            ct
        );
    }

    private async Task<Result> RefuseAsync(
        Guid broadcasterId,
        string gameName,
        string code,
        string message,
        CancellationToken ct
    )
    {
        if (!warnings.TryClaim(broadcasterId, gameName, code))
            return Result.Failure(message, code);

        try
        {
            await notifier.NotifyChannelAsync(
                broadcasterId.ToString(),
                BlockedEvent,
                new
                {
                    game = gameName,
                    code,
                    message,
                },
                ct
            );
        }
        catch (Exception ex)
        {
            logger.LogWarning(
                ex,
                "Could not warn {BroadcasterId} that {Game} cannot start",
                broadcasterId,
                gameName
            );
        }
        return Result.Failure(message, code);
    }
}
