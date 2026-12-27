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
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Music.Dtos;
using NomNomzBot.Application.Music.Services;
using NomNomzBot.Domain.Platform.Events;
using NomNomzBot.Domain.Platform.Interfaces;
using ChannelConfiguration = NomNomzBot.Domain.Platform.Entities.Configuration;

namespace NomNomzBot.Infrastructure.Music;

public class MusicConfigService : IMusicConfigService
{
    internal const string ConfigKey = "music:config";

    private readonly IApplicationDbContext _db;
    private readonly IEventBus _eventBus;

    public MusicConfigService(IApplicationDbContext db, IEventBus eventBus)
    {
        _db = db;
        _eventBus = eventBus;
    }

    public async Task<Result<MusicConfigDto>> GetConfigAsync(
        string broadcasterId,
        CancellationToken cancellationToken = default
    )
    {
        MusicConfigDto config = await LoadConfigAsync(broadcasterId, cancellationToken);
        return Result.Success(config);
    }

    public async Task<bool> IsYouTubeSwitchedOffAsync(
        string broadcasterId,
        CancellationToken cancellationToken = default
    )
    {
        Guid? tenantId = Guid.TryParse(broadcasterId, out Guid g) ? g : null;
        ChannelConfiguration? entry = await _db.Configurations.FirstOrDefaultAsync(
            c => c.BroadcasterId == tenantId && c.Key == ConfigKey,
            cancellationToken
        );

        return entry?.Value is { } saved
            && JsonSerializer.Deserialize<SavedYouTubeChoice>(saved)?.AllowYouTube == false;
    }

    public MusicConfigDto GetDefaults() => ToDto(new());

    public async Task<Result<MusicConfigDto>> UpdateConfigAsync(
        string broadcasterId,
        UpdateMusicConfigDto request,
        CancellationToken cancellationToken = default
    )
    {
        Guid? tenantId = Guid.TryParse(broadcasterId, out Guid g) ? g : null;
        ChannelConfiguration? existing = await _db.Configurations.FirstOrDefaultAsync(
            c => c.BroadcasterId == tenantId && c.Key == ConfigKey,
            cancellationToken
        );

        MusicConfigData current = (existing is not null) switch
        {
            true => JsonSerializer.Deserialize<MusicConfigData>(existing.Value ?? "{}")
                ?? new MusicConfigData(),
            false => new(),
        };

        if (request.IsEnabled.HasValue)
            current.IsEnabled = request.IsEnabled.Value;
        if (request.RequestsOpen.HasValue)
            current.RequestsOpen = request.RequestsOpen.Value;
        if (request.PreferredProvider is not null)
            current.PreferredProvider = request.PreferredProvider;
        if (request.MaxQueueSize.HasValue)
            current.MaxQueueSize = request.MaxQueueSize.Value;
        if (request.MaxRequestsPerUser.HasValue)
            current.MaxRequestsPerUser = request.MaxRequestsPerUser.Value;
        if (request.MaxSongSeconds.HasValue)
            current.MaxSongSeconds = request.MaxSongSeconds.Value;
        if (request.AllowExplicit.HasValue)
            current.AllowExplicit = request.AllowExplicit.Value;
        if (request.PerStreamLimit.HasValue)
            current.PerStreamLimit =
                request.PerStreamLimit.Value == 0 ? null : request.PerStreamLimit;
        if (request.YouTubeMusicCategoryOnly.HasValue)
            current.YouTubeMusicCategoryOnly = request.YouTubeMusicCategoryOnly.Value;
        if (request.AllowYouTube.HasValue)
            current.AllowYouTube = request.AllowYouTube.Value;
        if (request.AllowSpotify.HasValue)
            current.AllowSpotify = request.AllowSpotify.Value;
        if (request.MinTrustLevel is not null)
            current.MinTrustLevel = request.MinTrustLevel;
        if (request.BangerPlaylistId is not null)
            current.BangerPlaylistId = NullIfEmpty(request.BangerPlaylistId);
        if (request.BangerPlaylistProvider is not null)
            current.BangerPlaylistProvider = NullIfEmpty(request.BangerPlaylistProvider);
        if (request.MaxRequestsPerRole is not null)
            current.MaxRequestsPerRole = new(request.MaxRequestsPerRole);
        if (request.BangerAutoCreate.HasValue)
            current.BangerAutoCreate = request.BangerAutoCreate.Value;
        if (request.BangerTarget is not null)
            current.BangerTarget = request.BangerTarget;
        if (request.EaseVolumeUp.HasValue)
            current.EaseVolumeUp = request.EaseVolumeUp.Value;
        if (request.EaseVolumeDown.HasValue)
            current.EaseVolumeDown = request.EaseVolumeDown.Value;
        if (request.RemoveAfterAwayMinutes.HasValue)
            current.RemoveAfterAwayMinutes = request.RemoveAfterAwayMinutes.Value;

        string json = JsonSerializer.Serialize(current);

        if (existing is not null)
        {
            existing.Value = json;
        }
        else
        {
            _db.Configurations.Add(
                new()
                {
                    BroadcasterId = tenantId,
                    Key = ConfigKey,
                    Value = json,
                }
            );
        }

        await _db.SaveChangesAsync(cancellationToken);

        // One config blob backs two dashboard pages (Music playback prefs + Song Request queue rules) — publish
        // both domains so whichever page is open refetches.
        Guid publishedBroadcasterId = tenantId ?? Guid.Empty;
        await _eventBus.PublishAsync(
            new ChannelConfigChangedEvent
            {
                BroadcasterId = publishedBroadcasterId,
                Domain = "music-config",
                Action = "updated",
            },
            cancellationToken
        );
        await _eventBus.PublishAsync(
            new ChannelConfigChangedEvent
            {
                BroadcasterId = publishedBroadcasterId,
                Domain = "sr-config",
                Action = "updated",
            },
            cancellationToken
        );

        return Result.Success(ToDto(current));
    }

    private async Task<MusicConfigDto> LoadConfigAsync(
        string broadcasterId,
        CancellationToken cancellationToken
    )
    {
        Guid? tenantId = Guid.TryParse(broadcasterId, out Guid g) ? g : null;
        ChannelConfiguration? entry = await _db.Configurations.FirstOrDefaultAsync(
            c => c.BroadcasterId == tenantId && c.Key == ConfigKey,
            cancellationToken
        );

        if (entry?.Value is null)
            return ToDto(new());

        MusicConfigData data =
            JsonSerializer.Deserialize<MusicConfigData>(entry.Value) ?? new MusicConfigData();
        return ToDto(data);
    }

    private static MusicConfigDto ToDto(MusicConfigData d) =>
        new(
            d.IsEnabled,
            d.PreferredProvider,
            d.MaxQueueSize,
            d.MaxRequestsPerUser,
            d.AllowYouTube,
            d.AllowSpotify,
            d.MinTrustLevel,
            d.BangerPlaylistId,
            d.BangerPlaylistProvider,
            d.BangerAutoCreate,
            d.MaxRequestsPerRole.Count == 0 ? null : d.MaxRequestsPerRole,
            d.RequestsOpen,
            d.MaxSongSeconds,
            d.AllowExplicit,
            d.PerStreamLimit,
            d.YouTubeMusicCategoryOnly,
            d.BangerTarget,
            d.EaseVolumeUp,
            d.EaseVolumeDown,
            d.RemoveAfterAwayMinutes
        );

    private static string? NullIfEmpty(string value) => value.Length == 0 ? null : value;

    private sealed record SavedYouTubeChoice(bool? AllowYouTube);

    private sealed class MusicConfigData
    {
        public bool IsEnabled { get; set; } = MusicConfigDefaults.IsEnabled;
        public bool RequestsOpen { get; set; } = MusicConfigDefaults.RequestsOpen;
        public string PreferredProvider { get; set; } = MusicConfigDefaults.PreferredProvider;
        public int MaxQueueSize { get; set; } = MusicConfigDefaults.MaxQueueSize;
        public int MaxRequestsPerUser { get; set; } = MusicConfigDefaults.MaxRequestsPerUser;
        public int MaxSongSeconds { get; set; } = MusicConfigDefaults.MaxSongSeconds;
        public bool AllowExplicit { get; set; } = MusicConfigDefaults.AllowExplicit;
        public int? PerStreamLimit { get; set; }
        public bool YouTubeMusicCategoryOnly { get; set; } =
            MusicConfigDefaults.YouTubeMusicCategoryOnly;
        public bool AllowYouTube { get; set; } = MusicConfigDefaults.AllowYouTube;
        public bool AllowSpotify { get; set; } = MusicConfigDefaults.AllowSpotify;
        public string MinTrustLevel { get; set; } = MusicConfigDefaults.MinTrustLevel;
        public string? BangerPlaylistId { get; set; }
        public string? BangerPlaylistProvider { get; set; }
        public bool BangerAutoCreate { get; set; } = MusicConfigDefaults.BangerAutoCreate;
        public string BangerTarget { get; set; } = MusicConfigDefaults.BangerTarget;
        public bool EaseVolumeUp { get; set; } = MusicConfigDefaults.EaseVolumeUp;
        public bool EaseVolumeDown { get; set; } = MusicConfigDefaults.EaseVolumeDown;
        public int RemoveAfterAwayMinutes { get; set; } =
            MusicConfigDefaults.RemoveAfterAwayMinutes;
        public Dictionary<string, int> MaxRequestsPerRole { get; set; } = new();
    }
}
