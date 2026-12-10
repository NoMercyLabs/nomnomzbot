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
using Microsoft.Extensions.Logging;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Community.Services;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Infrastructure.Identity;

namespace NomNomzBot.Infrastructure.Community;

/// <summary>
/// Twitch reconciliation for the Community moderator roster (<c>ChannelModerators</c>). It get-or-creates a
/// <c>User</c> for every moderator and VIP returned by Helix, then upserts the moderator rows by
/// (channel, user). The upsert is idempotent: a member already present is left as-is, so re-running on every
/// onboarding + backfill never duplicates a row. Twitch ids (mod/VIP <c>UserId</c>) live in Twitch-user-id
/// space and are joined to <see cref="User.TwitchUserId"/>; the moderator FK is the internal <see cref="User.Id"/>.
/// </summary>
public sealed class CommunityRosterService(
    IApplicationDbContext db,
    ITwitchModeratorsApi moderators,
    ITwitchScopeGateService scopeGate,
    TimeProvider clock,
    ILogger<CommunityRosterService> logger
) : ICommunityRosterService
{
    public async Task<Result<int>> SyncModeratorsFromTwitchAsync(
        Guid broadcasterId,
        CancellationToken cancellationToken = default
    )
    {
        bool channelExists = await db.Channels.AnyAsync(
            c => c.Id == broadcasterId,
            cancellationToken
        );
        if (!channelExists)
            return Errors.ChannelNotFound<int>(broadcasterId.ToString());

        // Pull the current rosters from Helix. A read can legitimately be empty (no mods/VIPs) OR fail
        // (no token / missing scope / Twitch error). The two must not be conflated: a failed read that
        // silently became "0 moderators" is exactly the bug this fix closes — it hides a missing
        // `moderation:read` / `channel:read:vips` grant behind a real-looking empty Community page. Each
        // failed read is logged with its actual Helix error code so the cause is observable, and a read
        // that failed (rather than returned empty) propagates as a failure so the onboarding seed handler
        // and the dashboard surface "could not read your moderators" instead of a false zero.
        // A token without the scope skips that read (no Twitch call, one inbox item); the failure then carries
        // the missing_scope code, which logs below Warning because the inbox already tells the streamer.
        Result<TwitchPage<TwitchModerator>> modsResult = (
            await scopeGate.HasScopeOrRecordAsync(
                broadcasterId,
                TwitchScopes.ModerationRead,
                cancellationToken
            )
        ) switch
        {
            true => await moderators.GetModeratorsAsync(broadcasterId, new(), cancellationToken),
            false => ITwitchScopeGateService.MissingScope<TwitchPage<TwitchModerator>>(
                TwitchScopes.ModerationRead
            ),
        };
        if (modsResult.IsFailure)
            logger.Log(
                TwitchSnapshotLogLevel.For(modsResult.ErrorCode),
                "Community roster sync: reading moderators from Twitch failed for {BroadcasterId}: {Error} ({Code}){Detail}",
                broadcasterId,
                modsResult.ErrorMessage,
                modsResult.ErrorCode,
                modsResult.ErrorDetail is null ? "" : $" — {modsResult.ErrorDetail}"
            );

        Result<TwitchPage<TwitchVip>> vipsResult = (
            await scopeGate.HasScopeOrRecordAsync(
                broadcasterId,
                TwitchScopes.ChannelReadVips,
                cancellationToken
            )
        ) switch
        {
            true => await moderators.GetVipsAsync(broadcasterId, new(), cancellationToken),
            false => ITwitchScopeGateService.MissingScope<TwitchPage<TwitchVip>>(
                TwitchScopes.ChannelReadVips
            ),
        };
        if (vipsResult.IsFailure)
            logger.Log(
                TwitchSnapshotLogLevel.For(vipsResult.ErrorCode),
                "Community roster sync: reading VIPs from Twitch failed for {BroadcasterId}: {Error} ({Code}){Detail}",
                broadcasterId,
                vipsResult.ErrorMessage,
                vipsResult.ErrorCode,
                vipsResult.ErrorDetail is null ? "" : $" — {vipsResult.ErrorDetail}"
            );

        // Both reads failed (e.g. the streamer's token lacks `moderation:read` + `channel:read:vips`) —
        // there is nothing to seed and the channel's real roster is unknown, not empty. Surface the
        // moderator failure (the primary signal) rather than reporting a misleading success.
        if (modsResult.IsFailure && vipsResult.IsFailure)
            return modsResult.WithValue(0);

        IReadOnlyList<TwitchModerator> mods = modsResult.IsSuccess ? modsResult.Value.Items : [];
        IReadOnlyList<TwitchVip> vips = vipsResult.IsSuccess ? vipsResult.Value.Items : [];

        if (mods.Count == 0 && vips.Count == 0)
            return Result.Success(0);

        // mod/VIP .UserId are Twitch user string ids; the moderator FK target is the internal User.Id Guid.
        List<string> allTwitchUserIds =
        [
            .. mods.Select(m => m.UserId).Concat(vips.Select(v => v.UserId)).Distinct(),
        ];

        List<string> existingTwitchUserIds = await db
            .Users.Where(u => allTwitchUserIds.Contains(u.TwitchUserId!))
            .Select(u => u.TwitchUserId!)
            .ToListAsync(cancellationToken);

        // Get-or-create a User for every moderator (then every VIP not already covered by a moderator).
        foreach (TwitchModerator mod in mods.Where(m => !existingTwitchUserIds.Contains(m.UserId)))
            db.Users.Add(
                new()
                {
                    TwitchUserId = mod.UserId,
                    Username = mod.UserLogin,
                    UsernameNormalized = mod.UserLogin.ToLowerInvariant(),
                    DisplayName = mod.UserName ?? mod.UserLogin,
                }
            );

        foreach (
            TwitchVip vip in vips.Where(v =>
                !existingTwitchUserIds.Contains(v.UserId) && mods.All(m => m.UserId != v.UserId)
            )
        )
            db.Users.Add(
                new()
                {
                    TwitchUserId = vip.UserId,
                    Username = vip.UserLogin,
                    UsernameNormalized = vip.UserLogin.ToLowerInvariant(),
                    DisplayName = vip.UserName ?? vip.UserLogin,
                }
            );

        await db.SaveChangesAsync(cancellationToken);

        // Resolve Twitch user ids → internal User.Id Guids for the moderator FK.
        Dictionary<string, Guid> userIdByTwitchId = await db
            .Users.Where(u => allTwitchUserIds.Contains(u.TwitchUserId!))
            .ToDictionaryAsync(u => u.TwitchUserId!, u => u.Id, cancellationToken);

        HashSet<Guid> existingModUserIds = await db
            .ChannelModerators.Where(cm => cm.ChannelId == broadcasterId)
            .Select(cm => cm.UserId)
            .ToHashSetAsync(cancellationToken);

        DateTime now = clock.GetUtcNow().UtcDateTime;
        int created = 0;
        foreach (TwitchModerator mod in mods)
        {
            if (!userIdByTwitchId.TryGetValue(mod.UserId, out Guid modUserId))
                continue;
            if (existingModUserIds.Contains(modUserId))
                continue;

            db.ChannelModerators.Add(
                new()
                {
                    ChannelId = broadcasterId,
                    UserId = modUserId,
                    GrantedAt = now,
                }
            );
            existingModUserIds.Add(modUserId);
            created++;
        }

        await db.SaveChangesAsync(cancellationToken);

        logger.LogInformation(
            "Community roster sync upserted {Created} new moderator(s) ({ModCount} mods, {VipCount} VIPs from Twitch) for {BroadcasterId}",
            created,
            mods.Count,
            vips.Count,
            broadcasterId
        );
        return Result.Success(created);
    }
}
