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

using System.ComponentModel.DataAnnotations;

namespace NomNomzBot.Application.Music.Dtos;

/// <summary>Music configuration for a channel.</summary>
public sealed record MusicConfigDto(
    bool IsEnabled,
    string PreferredProvider,
    int MaxQueueSize,
    int MaxRequestsPerUser,
    bool AllowYouTube,
    bool AllowSpotify,
    string MinTrustLevel,
    string? BangerPlaylistId = null,
    string? BangerPlaylistProvider = null,
    bool BangerAutoCreate = MusicConfigDefaults.BangerAutoCreate,
    IReadOnlyDictionary<string, int>? MaxRequestsPerRole = null,
    bool RequestsOpen = MusicConfigDefaults.RequestsOpen,
    int MaxSongSeconds = MusicConfigDefaults.MaxSongSeconds,
    bool AllowExplicit = MusicConfigDefaults.AllowExplicit,
    int? PerStreamLimit = null,
    bool YouTubeMusicCategoryOnly = MusicConfigDefaults.YouTubeMusicCategoryOnly,
    string BangerTarget = MusicConfigDefaults.BangerTarget,
    bool EaseVolumeUp = MusicConfigDefaults.EaseVolumeUp,
    bool EaseVolumeDown = MusicConfigDefaults.EaseVolumeDown,
    int RemoveAfterAwayMinutes = MusicConfigDefaults.RemoveAfterAwayMinutes
);

/// <summary>Request to update music configuration.</summary>
public sealed record UpdateMusicConfigDto
{
    public bool? IsEnabled { get; init; }

    /// <summary>Opens or closes new song requests; the music keeps playing and the queue stays.</summary>
    public bool? RequestsOpen { get; init; }

    [RegularExpression("^(auto|spotify|youtube)$")]
    public string? PreferredProvider { get; init; }

    [Range(1, 500)]
    public int? MaxQueueSize { get; init; }

    [Range(1, 50)]
    public int? MaxRequestsPerUser { get; init; }

    /// <summary>The longest song a viewer may request, in seconds. The broadcaster and moderators are not held to it.</summary>
    [Range(30, 3600)]
    public int? MaxSongSeconds { get; init; }

    /// <summary>When false, a song the provider marks explicit is refused.</summary>
    public bool? AllowExplicit { get; init; }

    /// <summary>
    /// The most songs one viewer may request in one stream, counting songs that already played. 0 turns the
    /// cap off (null leaves the current value alone); a value of 1 to 100 turns it on.
    /// </summary>
    [Range(0, 100)]
    public int? PerStreamLimit { get; init; }

    /// <summary>
    /// How many minutes a requester may be away from Twitch chat before their waiting songs leave the queue.
    /// 0 keeps the songs.
    /// </summary>
    [Range(0, 240)]
    public int? RemoveAfterAwayMinutes { get; init; }

    /// <summary>
    /// When true, a YouTube upload must sit in the Music category or come from a "- Topic" artist channel.
    /// When false, any on-demand video is admitted (fan uploads). A music.youtube.com link always counts.
    /// </summary>
    public bool? YouTubeMusicCategoryOnly { get; init; }

    /// <summary>When true, a volume rise of more than 10 points eases up in steps instead of jumping.</summary>
    public bool? EaseVolumeUp { get; init; }

    /// <summary>When true, a volume drop of more than 10 points eases down in steps instead of jumping.</summary>
    public bool? EaseVolumeDown { get; init; }

    public bool? AllowYouTube { get; init; }
    public bool? AllowSpotify { get; init; }

    /// <summary>Ignored. Who may request is set per source (<c>music:request:*</c>); kept so old clients still compile.</summary>
    [RegularExpression("^(everyone|subscribers|vip|moderators|broadcaster)$")]
    public string? MinTrustLevel { get; init; }

    /// <summary>The playlist <c>!banger</c> adds to. Empty string clears the choice.</summary>
    [MaxLength(200)]
    public string? BangerPlaylistId { get; init; }

    [RegularExpression("^(spotify|youtube)?$")]
    public string? BangerPlaylistProvider { get; init; }

    /// <summary>With no playlist chosen, <c>!banger</c> makes one on first use.</summary>
    public bool? BangerAutoCreate { get; init; }

    /// <summary>Where <c>!banger</c> saves: <c>default</c>, or a playlist per requester (<c>perYear</c> or <c>allTime</c>).</summary>
    [RegularExpression("^(default|perYear|allTime)$")]
    public string? BangerTarget { get; init; }

    /// <summary>
    /// A song request cap per role (<c>viewer|subscriber|vip|moderator|broadcaster</c>, 1 to 50). A
    /// requester gets the highest cap among the rungs they reach; a rung with no value uses
    /// <c>MaxRequestsPerUser</c>. The map is replaced whole when sent.
    /// </summary>
    [RoleRequestCaps]
    public Dictionary<string, int>? MaxRequestsPerRole { get; init; }
}
