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
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Moderation.Dtos;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Moderation.SpamDefense;

namespace NomNomzBot.Infrastructure.Moderation;

/// <inheritdoc cref="IPipelineRoomService"/>
public sealed class PipelineRoomService(
    IApplicationDbContext db,
    IModerationService moderation,
    IModerationListService lists,
    ITwitchChatApi chat,
    ILockdownService lockdown,
    IActingModeratorResolverService actingModerator,
    ITwitchModerationApi twitchModeration
) : IPipelineRoomService
{
    public async Task<Result> SetAutomodLevelAsync(
        Guid broadcasterId,
        int level,
        CancellationToken ct = default
    )
    {
        Result<Guid> signer = await TwitchOnlyAsync(broadcasterId, "AutoMod", ct);
        if (signer.IsFailure)
            return signer;

        return await twitchModeration.UpdateAutoModSettingsAsync(
            broadcasterId,
            new(OverallLevel: level),
            ct
        );
    }

    public async Task<Result> ClearChatAsync(Guid broadcasterId, CancellationToken ct = default)
    {
        Result<Guid> signer = await TwitchOnlyAsync(broadcasterId, "Clearing all chat", ct);
        if (signer.IsFailure)
            return signer;

        return await moderation.ClearChatAsync(broadcasterId.ToString(), ct);
    }

    public async Task<Result> SetChatModeAsync(
        Guid broadcasterId,
        UpdateChatSettingsRequest change,
        CancellationToken ct = default
    )
    {
        Result<Guid> signer = await TwitchOnlyAsync(broadcasterId, "Changing the chat mode", ct);
        if (signer.IsFailure)
            return signer;

        return await chat.UpdateChatSettingsAsync(broadcasterId, change, ct);
    }

    public async Task<Result> SetShieldModeAsync(
        Guid broadcasterId,
        bool on,
        CancellationToken ct = default
    )
    {
        Result<Guid> signer = await TwitchOnlyAsync(broadcasterId, "Shield Mode", ct);
        if (signer.IsFailure)
            return signer;

        return await moderation.SetShieldModeAsync(broadcasterId.ToString(), signer.Value, on, ct);
    }

    public async Task<Result> SetBlockedTermAsync(
        Guid broadcasterId,
        string term,
        bool blocked,
        CancellationToken ct = default
    )
    {
        Result<Guid> signer = await TwitchOnlyAsync(broadcasterId, "The blocked terms list", ct);
        if (signer.IsFailure)
            return signer;

        string channelId = broadcasterId.ToString();
        Result<List<string>> changed = blocked switch
        {
            true => await moderation.AddBlockedTermAsync(channelId, signer.Value, term, ct),
            false => await moderation.RemoveBlockedTermAsync(channelId, signer.Value, term, ct),
        };
        await lists.ForgetBlockedTermsAsync(channelId, signer.Value, ct);
        return changed;
    }

    public async Task<Result<LockdownWindowStatus>> StartLockdownAsync(
        Guid broadcasterId,
        string reason,
        IReadOnlyList<LockdownControl> controls,
        CancellationToken ct = default
    )
    {
        Result<Guid> signer = await TwitchOnlyAsync(broadcasterId, "A lockdown", ct);
        if (signer.IsFailure)
            return signer.WithValue<LockdownWindowStatus>(default!);

        return await lockdown.EngageByHandAsync(
            broadcasterId,
            new(AuthEnums.Platform.Twitch, reason, controls),
            ct
        );
    }

    public async Task<Result<LockdownWindowStatus>> ExtendLockdownAsync(
        Guid broadcasterId,
        CancellationToken ct = default
    )
    {
        Result<Guid> signer = await TwitchOnlyAsync(broadcasterId, "A lockdown", ct);
        if (signer.IsFailure)
            return signer.WithValue<LockdownWindowStatus>(default!);

        return await lockdown.AddTimeAsync(broadcasterId, AuthEnums.Platform.Twitch, ct);
    }

    public Task<Result<LockdownWindowStatus>> EndLockdownAsync(
        Guid broadcasterId,
        CancellationToken ct = default
    ) => lockdown.EndAsync(broadcasterId, AuthEnums.Platform.Twitch, ct);

    // Who signs a call that only Twitch has.
    private Task<Result<Guid>> TwitchOnlyAsync(
        Guid broadcasterId,
        string feature,
        CancellationToken ct
    ) => PipelineChannelOwner.TwitchOnlyAsync(db, actingModerator, broadcasterId, feature, ct);
}
