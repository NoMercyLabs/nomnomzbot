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

using System.Globalization;
using NomNomzBot.Application.Commands.Builtin;
using NomNomzBot.Application.Commands.Builtin.Personality;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Music.Dtos;
using NomNomzBot.Application.Music.Services;

namespace NomNomzBot.Infrastructure.Commands.Builtins;

/// <summary>
/// <c>!bansong</c> (legacy parity, S068c) — mod/broadcaster-only. Blocks the currently playing track from
/// future song requests by reading it off <see cref="IMusicService.GetNowPlayingAsync"/> and handing it to
/// <see cref="IBlockedTrackService"/>, the existing legacy <c>!bansong</c> list (music-sr.md) already
/// enforced on the song-request admission path — this builtin only adds the chat trigger, no new state.
/// </summary>
public sealed class BanSongBuiltin(
    IMusicService music,
    IBlockedTrackService blockedTracks,
    IBuiltinResponseComposer composer,
    MusicModerationGate gate
) : IBuiltinCommand
{
    public string BuiltinKey => "bansong";
    public string? FeatureArea => BuiltinFeatureAreas.SongRequests;
    public int DefaultCooldownSeconds => 30;

    // Banning a track is a moderation action: a moderator badge or the music:queue:moderate grant (the
    // dashboard's ban-track action) passes. Checked in ExecuteAsync (MusicModerationGate), so the door
    // stays open for a non-mod chatter who holds the grant.
    public int DefaultMinPermissionLevel => 0;
    public IReadOnlyList<CommandArgument> Arguments =>
        [CommandArgument.Text("reason", required: false)];

    public Task<bool> IsAvailableToAsync(
        BuiltinCommandContext context,
        CancellationToken ct = default
    ) => gate.IsAllowedAsync(context, ct);

    public async Task<Result<string>> ExecuteAsync(
        BuiltinCommandContext context,
        CancellationToken ct = default
    )
    {
        if (!await gate.IsAllowedAsync(context, ct))
            return Result.Success(
                await composer.ComposePermissionDeniedAsync(context, BuiltinKey, ct)
            );

        NowPlaying? nowPlaying = await music.GetNowPlayingAsync(
            context.BroadcasterId.ToString(),
            ct
        );

        if (nowPlaying is null || string.IsNullOrWhiteSpace(nowPlaying.TrackUri))
        {
            string nothing = await composer.ComposeAsync(
                new()
                {
                    BroadcasterId = context.BroadcasterId,
                    Personality = context.Personality,
                    BuiltinKey = BuiltinResponseSlots.BanSong.Key,
                    Slot = BuiltinResponseSlots.BanSong.Nothing,
                    NeutralFallback = "No song is currently playing!",
                },
                ct
            );
            return Result.Success(nothing);
        }

        Result<BlockedTrackDto> blocked = await blockedTracks.BlockAsync(
            context.BroadcasterId,
            new BlockTrackRequest(
                nowPlaying.Provider,
                nowPlaying.TrackUri,
                nowPlaying.TrackName ?? nowPlaying.TrackUri,
                Reason: string.IsNullOrWhiteSpace(context.Args) ? null : context.Args.Trim(),
                BlockedByUserId: BlockerKeyOf(context)
            ),
            ct
        );

        if (blocked.IsFailure)
        {
            // The service's own sentence (a validation detail) stays in logs — chat gets the re-wordable slot.
            string couldNotBan = await composer.ComposeAsync(
                new()
                {
                    BroadcasterId = context.BroadcasterId,
                    Personality = context.Personality,
                    BuiltinKey = BuiltinResponseSlots.BanSong.Key,
                    Slot = BuiltinResponseSlots.BanSong.CouldNotBan,
                    NeutralFallback = "Could not ban that track — try again in a moment.",
                },
                ct
            );
            return Result.Success(couldNotBan);
        }

        // The block is what matters: a failed skip (no Premium, provider down) must not hide the ban.
        await music.SkipAsync(
            context.BroadcasterId.ToString(),
            context.TriggeringUserId,
            context.TriggeringPlatform,
            ct
        );

        string banned = await composer.ComposeAsync(
            context,
            BuiltinResponseSlots.BanSong.Key,
            BuiltinResponseSlots.BanSong.Banned,
            "{track.name} banned from being requested again.",
            new Dictionary<string, string>
            {
                ["user"] = context.TriggeringUserChatName,
                ["track.name"] = blocked.Value.Title,
            },
            ct
        );

        string strike = await ComposeStrikeNoticeAsync(context, ct);
        return Result.Success(strike.Length == 0 ? banned : $"{banned} {strike}");
    }

    private static string BlockerKeyOf(BuiltinCommandContext context) =>
        SongBanStrikes.BlockerKey(context.TriggeringPlatform, context.TriggeringUserId);

    // The old bot counted only the banner's own bans and never let the count go down: a warning for
    // 6 to 10, a revoke notice from 11 on. Here the count is the live rows, so an unblock forgives a strike.
    private async Task<string> ComposeStrikeNoticeAsync(
        BuiltinCommandContext context,
        CancellationToken ct
    )
    {
        int bans = await blockedTracks.CountByBlockerAsync(
            context.BroadcasterId,
            BlockerKeyOf(context),
            ct
        );

        if (bans >= SongBanStrikes.RevokedNoticeFrom)
            return await composer.ComposeAsync(
                context,
                BuiltinResponseSlots.BanSong.Key,
                BuiltinResponseSlots.BanSong.StrikeRevoked,
                "Your permission to redeem songs have been revoked, points will not be refunded if you request more",
                new Dictionary<string, string>(),
                ct
            );

        if (bans >= SongBanStrikes.WarningFrom)
            return await composer.ComposeAsync(
                context,
                BuiltinResponseSlots.BanSong.Key,
                BuiltinResponseSlots.BanSong.StrikeWarning,
                "You have gotten {ban.count} banned songs now. Don't get your ass banned from this feature.",
                new Dictionary<string, string>
                {
                    ["ban.count"] = bans.ToString(CultureInfo.InvariantCulture),
                },
                ct
            );

        return string.Empty;
    }
}
