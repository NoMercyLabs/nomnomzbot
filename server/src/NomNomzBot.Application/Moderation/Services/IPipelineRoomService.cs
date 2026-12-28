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
using NomNomzBot.Application.Moderation.Dtos;
using NomNomzBot.Domain.Moderation.SpamDefense;

namespace NomNomzBot.Application.Moderation.Services;

/// <summary>
/// The pipeline steps that change the chat room. Each call acts as the channel owner through the same services the
/// dashboard uses; on a Twitch channel that is not signed up nothing is sent. All of it is Twitch only.
/// </summary>
public interface IPipelineRoomService
{
    Task<Result> ClearChatAsync(Guid broadcasterId, CancellationToken ct = default);

    /// <summary>Sends only the settings that are set in <paramref name="change"/>; the others keep their value.</summary>
    Task<Result> SetChatModeAsync(
        Guid broadcasterId,
        UpdateChatSettingsRequest change,
        CancellationToken ct = default
    );

    Task<Result> SetShieldModeAsync(Guid broadcasterId, bool on, CancellationToken ct = default);

    /// <summary>Sets the overall level of Twitch's AutoMod, from 0 (off) to 4 (strictest).</summary>
    Task<Result> SetAutomodLevelAsync(
        Guid broadcasterId,
        int level,
        CancellationToken ct = default
    );

    /// <summary>Adds the term to Twitch's blocked terms, or takes it off.</summary>
    Task<Result> SetBlockedTermAsync(
        Guid broadcasterId,
        string term,
        bool blocked,
        CancellationToken ct = default
    );

    /// <summary>
    /// Tightens the room. Refused off Twitch: no other platform can be tightened yet, and a lockdown there would
    /// only keep the stream's own alerts quiet.
    /// </summary>
    Task<Result<LockdownWindowStatus>> StartLockdownAsync(
        Guid broadcasterId,
        string reason,
        IReadOnlyList<LockdownControl> controls,
        CancellationToken ct = default
    );

    /// <summary>
    /// Adds the channel's lockdown length to the running lockdown, up to the longest the spam settings allow. Never
    /// starts one.
    /// </summary>
    Task<Result<LockdownWindowStatus>> ExtendLockdownAsync(
        Guid broadcasterId,
        CancellationToken ct = default
    );

    /// <summary>Ends the lockdown and puts the room back. Always allowed, so a room never stays tightened.</summary>
    Task<Result<LockdownWindowStatus>> EndLockdownAsync(
        Guid broadcasterId,
        CancellationToken ct = default
    );
}
