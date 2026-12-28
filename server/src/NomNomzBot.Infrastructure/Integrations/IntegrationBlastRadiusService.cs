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
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Commands.Services;
using NomNomzBot.Application.Common.Consequences;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Integrations.Services;
using NomNomzBot.Domain.Discord.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Infrastructure.Discord;

namespace NomNomzBot.Infrastructure.Integrations;

/// <summary>
/// Counts what stops working when a provider is disconnected. The dependency that matters is NOT a deleted
/// row — a disconnect deletes one connection and leaves everything else in place, silently dead. So this
/// counts the automation that loses its provider: every pipeline step whose ACTION belongs to that provider,
/// plus the supporter feeds that ingest through its connection.
/// </summary>
public sealed class IntegrationBlastRadiusService : IIntegrationBlastRadiusService
{
    /// <summary>
    /// The music actions that need the streamer's YouTube login: playlists, likes and follows. YouTube
    /// playback, search and the song queue run without it, so they keep working after a disconnect.
    /// </summary>
    private static readonly string[] YouTubeLoginActionTypes =
    [
        "music_add_to_playlist",
        "music_follow_artist",
        "music_remove_from_playlist",
        "music_save_track",
        "music_toggle_saved",
        "music_unfollow_artist",
        "music_unsave_track",
        "playlist_add",
    ];

    /// <summary>Playback and song-request actions: every one of them stops without Spotify.</summary>
    private static readonly string[] MusicActionTypes =
    [
        "music_add_to_playlist",
        "music_cycle_repeat",
        "music_follow_artist",
        "music_next",
        "music_pause",
        "music_play",
        "music_play_pause",
        "music_previous",
        "music_remove_from_playlist",
        "music_save_track",
        "music_seek",
        "music_set_repeat",
        "music_set_shuffle",
        "music_set_volume",
        "music_toggle_saved",
        "music_toggle_shuffle",
        "music_transfer_device",
        "music_unfollow_artist",
        "music_unsave_track",
        "music_volume_down",
        "music_volume_mute",
        "music_volume_up",
        "playlist_add",
        "song_ban",
        "song_current",
        "song_pause",
        "song_previous",
        "song_queue",
        "song_request",
        "song_resume",
        "song_skip",
        "song_volume",
        "song_wrong",
    ];

    /// <summary>
    /// The pipeline actions each provider owns, taken from the registered <c>ICommandAction.ActionType</c>
    /// values. A provider absent from this map owns no pipeline action; its blast radius is then whatever
    /// supporter ingest it carries, and a zero there is a real zero.
    /// </summary>
    private static readonly Dictionary<string, string[]> ProviderActionTypes = new(
        StringComparer.OrdinalIgnoreCase
    )
    {
        ["spotify"] = MusicActionTypes,
        ["youtube"] = YouTubeLoginActionTypes,
        ["discord"] = DiscordPostingActionTypes.All,
        ["obs"] =
        [
            "obs_add_browser_source",
            "obs_call_vendor",
            "obs_create_scene",
            "obs_filter",
            "obs_hotkey",
            "obs_input_mute",
            "obs_input_sync",
            "obs_input_volume",
            "obs_media",
            "obs_recording",
            "obs_refresh_browser",
            "obs_replay_buffer",
            "obs_request",
            "obs_request_batch",
            "obs_save_replay",
            "obs_screenshot",
            "obs_set_preview_scene",
            "obs_set_source",
            "obs_show_nested_scene",
            "obs_streaming",
            "obs_switch_scene",
            "obs_transition",
            "obs_virtual_cam",
        ],
        ["vtube_studio"] =
        [
            "vts_color_tint",
            "vts_load_model",
            "vts_move_model",
            "vts_request",
            "vts_set_expression",
            "vts_trigger_hotkey",
        ],
    };

    private readonly IApplicationDbContext _db;
    private readonly IPipelineStepReferenceScanner _stepReferences;

    public IntegrationBlastRadiusService(
        IApplicationDbContext db,
        IPipelineStepReferenceScanner stepReferences
    )
    {
        _db = db;
        _stepReferences = stepReferences;
    }

    public async Task<Result<BlastRadiusDto>> GetDisconnectBlastRadiusAsync(
        Guid broadcasterId,
        string integrationId,
        CancellationToken ct = default
    )
    {
        string provider = integrationId.Trim().ToLowerInvariant();
        if (provider.Length == 0)
            return Result<BlastRadiusDto>.Failure(
                "An integration id is required.",
                "VALIDATION_FAILED"
            );

        Result connected = await EnsureConnectedAsync(broadcasterId, provider, ct);
        if (connected.IsFailure)
            return connected.ToTyped<BlastRadiusDto>();

        List<BlastRadiusCategoryDto> categories = [];
        bool isMinimum = false;

        if (ProviderActionTypes.TryGetValue(provider, out string[]? actionTypes))
        {
            Result<PipelineStepReferenceScan> scan = await _stepReferences.CountByActionTypesAsync(
                broadcasterId,
                actionTypes,
                ct
            );
            if (scan.IsFailure)
                return Result<BlastRadiusDto>.Failure(
                    scan.ErrorMessage ?? "The reference scan failed.",
                    scan.ErrorCode ?? "SCAN_FAILED"
                );

            isMinimum = scan.Value.IsMinimum;
            if (scan.Value.MatchCount > 0)
                categories.Add(
                    new BlastRadiusCategoryDto(
                        BlastRadiusCategoryKeys.PipelineSteps,
                        scan.Value.MatchCount,
                        scan.Value.PipelineNames
                    )
                );
        }

        if (provider == AuthEnums.IntegrationProvider.Twitch)
        {
            List<string> rewards = await _db
                .Rewards.Where(r => r.BroadcasterId == broadcasterId && r.TwitchRewardId != null)
                .OrderBy(r => r.Title)
                .Select(r => r.Title)
                .ToListAsync(ct);
            if (rewards.Count > 0)
                categories.Add(
                    new BlastRadiusCategoryDto(
                        BlastRadiusCategoryKeys.Rewards,
                        rewards.Count,
                        [.. rewards.Take(3)]
                    )
                );
        }

        int supporterFeeds = await _db.SupporterConnections.CountAsync(
            connection =>
                connection.BroadcasterId == broadcasterId && connection.SourceKey == provider,
            ct
        );

        if (supporterFeeds > 0)
            categories.Add(
                new BlastRadiusCategoryDto(
                    BlastRadiusCategoryKeys.SupporterConnections,
                    supporterFeeds,
                    []
                )
            );

        return Result<BlastRadiusDto>.Success(new BlastRadiusDto(categories, isMinimum));
    }

    // Discord is connected per server, and only the channel that holds the server can disconnect it.
    private async Task<Result> EnsureConnectedAsync(
        Guid broadcasterId,
        string provider,
        CancellationToken ct
    )
    {
        if (provider != AuthEnums.IntegrationProvider.Discord)
            return await IsConnectedAsync(broadcasterId, provider, ct) switch
            {
                true => Result.Success(),
                false => NotConnected(provider),
            };

        DiscordGuildConnection? server = await DiscordShownLink.FindAsync(_db, broadcasterId, ct);
        return server switch
        {
            null => NotConnected(provider),
            _ => DiscordShownLink.EnsureLinkedHere(server, broadcasterId),
        };
    }

    private static Result NotConnected(string provider) =>
        Result.Failure($"Integration '{provider}' is not connected.", "NOT_FOUND");

    /// <summary>
    /// A provider is connected when it holds a live vault connection OR a legacy <c>Service</c> row — the two
    /// custody shapes the disconnect endpoint itself accepts.
    /// </summary>
    private async Task<bool> IsConnectedAsync(
        Guid broadcasterId,
        string provider,
        CancellationToken ct
    )
    {
        if (provider == "custom_bot")
            return await _db.ChannelBotAuthorizations.AnyAsync(
                authorization =>
                    authorization.BroadcasterId == broadcasterId && authorization.IsActive,
                ct
            );

        bool vaulted = await _db.IntegrationConnections.AnyAsync(
            connection =>
                connection.BroadcasterId == broadcasterId
                && connection.Provider.ToLower() == provider
                && connection.Status != "revoked",
            ct
        );
        if (vaulted)
            return true;

        return await _db.Services.AnyAsync(
            service => service.BroadcasterId == broadcasterId && service.Name.ToLower() == provider,
            ct
        );
    }
}
