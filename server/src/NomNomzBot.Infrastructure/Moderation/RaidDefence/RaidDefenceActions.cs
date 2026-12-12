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

using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Domain.Moderation.Events;
using NomNomzBot.Domain.Platform.Interfaces;

namespace NomNomzBot.Infrastructure.Moderation.RaidDefence;

/// <summary>
/// The calls the raid defence makes on Twitch: restrict a stranger, lift it, and turn Shield Mode on or off.
/// A refusal never stops the output silence; it is reported once per wave and action so the moderators
/// learn what to fix. The bot never bans here.
/// </summary>
public sealed class RaidDefenceActions(ITwitchModerationApi twitch, IEventBus bus)
{
    private const string Restricted = "RESTRICTED";

    public async Task<bool> RestrictAsync(
        RaidChannelWindow window,
        Guid broadcasterId,
        Guid waveId,
        string platformUserId,
        CancellationToken ct
    )
    {
        Result<TwitchSuspiciousUserStatus> result = await twitch.AddSuspiciousStatusAsync(
            broadcasterId,
            platformUserId,
            Restricted,
            ct
        );
        if (result.IsSuccess)
            return true;

        await ReportOnceAsync(window, broadcasterId, waveId, "restrict", result, ct);
        return false;
    }

    public async Task<bool> LiftAsync(
        Guid broadcasterId,
        string platformUserId,
        CancellationToken ct
    )
    {
        Result<TwitchSuspiciousUserStatus> result = await twitch.RemoveSuspiciousStatusAsync(
            broadcasterId,
            platformUserId,
            ct
        );
        return result.IsSuccess;
    }

    /// <summary>Turns Shield Mode on unless it already is. True when the bot turned it on.</summary>
    public async Task<bool> StartShieldAsync(
        RaidChannelWindow window,
        Guid broadcasterId,
        Guid waveId,
        CancellationToken ct
    )
    {
        Result<TwitchShieldModeStatus> current = await twitch.GetShieldModeStatusAsync(
            broadcasterId,
            ct
        );
        if (current.IsFailure)
        {
            await ReportOnceAsync(window, broadcasterId, waveId, "shield", current, ct);
            return false;
        }

        if (current.Value.IsActive)
            return false;

        Result<TwitchShieldModeStatus> started = await twitch.UpdateShieldModeStatusAsync(
            broadcasterId,
            true,
            ct
        );
        if (started.IsSuccess)
            return true;

        await ReportOnceAsync(window, broadcasterId, waveId, "shield", started, ct);
        return false;
    }

    public async Task<bool> StopShieldAsync(Guid broadcasterId, CancellationToken ct)
    {
        Result<TwitchShieldModeStatus> stopped = await twitch.UpdateShieldModeStatusAsync(
            broadcasterId,
            false,
            ct
        );
        return stopped.IsSuccess;
    }

    private async Task ReportOnceAsync(
        RaidChannelWindow window,
        Guid broadcasterId,
        Guid waveId,
        string action,
        Result failure,
        CancellationToken ct
    )
    {
        if (!window.AlertsSent.Add($"{waveId}:{action}"))
            return;

        await bus.PublishAsync(
            new RaidDefenceActionFailedEvent
            {
                BroadcasterId = broadcasterId,
                WaveId = waveId,
                Action = action,
                MissingScope = MissingScopeFor(action, failure.ErrorCode),
                Error = failure.ErrorMessage ?? "Twitch refused the call.",
            },
            ct
        );
    }

    private static string? MissingScopeFor(string action, string? errorCode)
    {
        bool refused =
            errorCode
            is TwitchErrorCodes.MissingScope
                or TwitchErrorCodes.Forbidden
                or TwitchErrorCodes.Unauthorized
                or TwitchErrorCodes.NoToken;
        if (!refused)
            return null;

        return action switch
        {
            "restrict" => TwitchScopes.ModeratorManageSuspiciousUsers,
            _ => TwitchScopes.ModeratorManageShieldMode,
        };
    }
}
