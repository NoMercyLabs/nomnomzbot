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

using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Music;
using NomNomzBot.Application.Contracts.YouTube;
using NomNomzBot.Domain.Music.Exceptions;
using NomNomzBot.Domain.Music.Interfaces;
using NomNomzBot.Domain.Music.ValueObjects;
using NomNomzBot.Infrastructure.Identity;
using NomNomzBot.Infrastructure.Music.Playback;
using NomNomzBot.Infrastructure.Music.SponsorBlock;
using NomNomzBot.Infrastructure.Music.YouTubeKeyless;
using NomNomzBot.Infrastructure.Platform.Transport;

namespace NomNomzBot.Infrastructure.Music;

/// <summary>
/// YouTube music provider. Two distinct auth planes (music-sr.md §3.10 AUTH STANCE):
/// <list type="bullet">
/// <item><b>Search + resolve</b> ride the app-level YouTube Data API v3 key (<c>YouTube:ApiKey</c>) —
/// no per-user OAuth, so a channel queues YouTube with zero YouTube connect.</item>
/// <item><b>Per-user manage</b> (<see cref="IMusicProviderManageApi"/> — videos.rate / playlists.* /
/// playlistItems.* / subscriptions.*) rides the broadcaster's own <c>youtube.manage</c> OAuth token from
/// the vault (Service Name="youtube"); an unconnected/unscoped channel fails <c>MISSING_SCOPE</c>. The
/// OAuth bearer, NOT the app key, authorizes these calls (the app key is search-only).</item>
/// </list>
/// Playback rides the browser-source IFrame player by design (music-sr.md §3.5.2): the SR fair queue is
/// the source of truth and the overlay drives playback, so the transport capabilities
/// (Volume/Previous/Shuffle/Repeat/TransferDevice) are absent — the YouTube Data API has no
/// playback-transport control — and consumers gate those members off with <c>CAPABILITY_UNSUPPORTED</c>.
/// Pause, resume, seek and skip are sent to the owning overlay player as widget events.
/// Now-playing likewise comes from the IFrame relay over the hub, not the Data API.
///
/// Live-reference notes (YouTube Data API v3, verified 2026-07-05):
/// - search.list: GET https://www.googleapis.com/youtube/v3/search?part=snippet&amp;type=video&amp;
///   videoEmbeddable=true&amp;maxResults={0-50}&amp;q=…&amp;key=… → items[].id.videoId, items[].snippet.
///   {title,channelTitle,liveBroadcastContent,thumbnails}. search.list alone lacks duration/embeddable/
///   age, so every hit is re-read through videos.list.
/// - videos.list: GET https://www.googleapis.com/youtube/v3/videos?part=snippet,contentDetails,status&amp;
///   id={csv}&amp;key=… → snippet.liveBroadcastContent ("none"|"live"|"upcoming"),
///   contentDetails.duration (ISO-8601), contentDetails.contentRating.ytRating (== "ytAgeRestricted"),
///   status.embeddable (bool).
/// - Manage (OAuth bearer, scope youtube / youtube.force-ssl): videos.rate (POST /videos/rate?id=&amp;
///   rating=like|dislike|none → 204); videos.getRating (GET /videos/getRating?id={csv} → items[].
///   {videoId,rating}); saved list = videos.list?myRating=like (OAuth); playlists insert/update(PUT)/
///   delete(?id=)/list(?mine=true) (part=snippet,status); playlistItems insert (snippet.resourceId
///   kind=youtube#video) / list(?playlistId=&amp;videoId=) → id → delete(?id={playlistItemId});
///   subscriptions insert (snippet.resourceId kind=youtube#channel) / list(?mine=true[&amp;forChannelId=])
///   → id → delete(?id={subscriptionId}).
/// </summary>
public sealed class YouTubeMusicProvider
    : IMusicProvider,
        IMusicProviderManageApi,
        IMusicProviderPlayNow,
        IMusicProviderPlayerGate
{
    private const string ProviderName = "youtube";
    private const string YouTubeApiBase = "https://www.googleapis.com/youtube/v3";
    private const int MaxSearchResults = 50; // search.list maxResults hard cap (range 0–50).
    private const int RatingIdsPerRequest = 50; // videos.getRating id cap per live reference.

    // playlistItems pages of 50 read by one "is this track in the playlist" check: 1,000 entries, the
    // ceiling a chat command may spend from the daily quota on one answer.
    internal const int MaxContainsPages = 20;

    private readonly HttpClient _http;
    private readonly IYouTubeApiKeyResolver _apiKeys;
    private readonly IYouTubeAccessTokenProvider _accessTokens;
    private readonly ILogger<YouTubeMusicProvider> _logger;
    private readonly IYouTubePlayerStateStore _playerState;
    private readonly IYouTubePlayerDispatcher _players;
    private readonly IPlaybackInputSink _playback;
    private readonly IYouTubeQuotaCooldown _quota;
    private readonly IYouTubeVideoCache _videos;
    private readonly IYouTubeKeylessResolver _keyless;
    private readonly IYouTubeWebSearch _webSearch;
    private readonly ISponsorBlockClient _sponsorBlock;
    private readonly IProviderTokenRejections _rejections;
    private readonly IOwnerVolumeStore? _ownerVolume;

    /// <summary>The level the overlay player page starts at before any volume command reaches it.</summary>
    private const int PlayerStartVolume = 100;

    public YouTubeMusicProvider(
        IHttpClientFactory httpClientFactory,
        IYouTubeApiKeyResolver apiKeys,
        IYouTubeAccessTokenProvider accessTokens,
        IYouTubePlayerStateStore playerState,
        IYouTubePlayerDispatcher players,
        IPlaybackInputSink playback,
        IYouTubeQuotaCooldown quota,
        IYouTubeVideoCache videos,
        IYouTubeKeylessResolver keyless,
        IYouTubeWebSearch webSearch,
        ISponsorBlockClient sponsorBlock,
        ILogger<YouTubeMusicProvider> logger,
        IProviderTokenRejections rejections,
        IOwnerVolumeStore? ownerVolume = null
    )
    {
        _ownerVolume = ownerVolume;
        _rejections = rejections;
        _sponsorBlock = sponsorBlock;
        _keyless = keyless;
        _webSearch = webSearch;
        _quota = quota;
        _videos = videos;
        _playerState = playerState;
        _players = players;
        _playback = playback;
        _http = httpClientFactory.CreateClient("youtube");
        _apiKeys = apiKeys;
        _accessTokens = accessTokens;
        _logger = logger;
    }

    public string Provider => ProviderName;

    /// <summary>
    /// The §3.5/§3.10 YouTube set (music-sr.md line 325): search-fed queue + the per-user manage surface.
    /// <c>Library</c> = videos.rate (like/dislike) + the liked-videos read; <c>Playlists</c> = playlists.*
    /// + playlistItems.*; <c>Subscriptions</c> = subscriptions.* (channel follows). <c>PlaybackControl</c>
    /// + <c>Skip</c> + <c>Seek</c> ride the embedded player; the Data API has no other transport control.
    /// </summary>
    public MusicProviderCapabilities Capabilities =>
        MusicProviderCapabilities.Search
        | MusicProviderCapabilities.Queue
        | MusicProviderCapabilities.NowPlaying
        | MusicProviderCapabilities.AcceptsSongRequests
        | MusicProviderCapabilities.Library
        | MusicProviderCapabilities.Playlists
        | MusicProviderCapabilities.Subscriptions
        | MusicProviderCapabilities.PlaybackControl
        | MusicProviderCapabilities.Skip
        | MusicProviderCapabilities.Seek
        | MusicProviderCapabilities.Volume;

    /// <summary>The daily Data API quota is the deployment's, not the channel's: every channel waits for the same reset.</summary>
    public bool TryGetCoolingUntil(Guid broadcasterId, out DateTimeOffset until) =>
        _quota.TryGetCoolingUntil(out until);

    /// <summary>The app-level Data API key (saved first, then configuration), read per request; null when unset.</summary>
    private Task<string?> ApiKeyAsync(CancellationToken cancellationToken) =>
        _apiKeys.GetAsync(cancellationToken);

    /// <summary>Search and resolve run on YouTube's public pages with no key and no login, so every channel
    /// can use YouTube (design/research.md, section youtube-without-oauth-or-key).</summary>
    public Task<bool> WorksWithoutConnectionAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(true);

    public async Task PlayAsync(Guid broadcasterId, CancellationToken cancellationToken = default)
    {
        IReadOnlyList<Guid> owner = await OwnerAsync(broadcasterId, cancellationToken);
        await _players.ResumeAsync(broadcasterId, owner, cancellationToken);
    }

    public async Task PauseAsync(Guid broadcasterId, CancellationToken cancellationToken = default)
    {
        IReadOnlyList<Guid> owner = await OwnerAsync(broadcasterId, cancellationToken);
        await _players.PauseAsync(broadcasterId, owner, cancellationToken);
    }

    public async Task SkipAsync(Guid broadcasterId, CancellationToken cancellationToken = default)
    {
        // With no player open a skip would read as done while nothing happened. No player means nothing to skip.
        await OwnerAsync(broadcasterId, cancellationToken);

        // The director owns the skip: it starts the queue head, or stops and goes idle when none waits.
        await _playback.SendAsync(broadcasterId, new OwnerSkip(), cancellationToken);
    }

    public async Task<bool> HasPlayerAsync(
        Guid broadcasterId,
        CancellationToken cancellationToken = default
    ) => (await _players.FindPlayersAsync(broadcasterId, cancellationToken)).Count > 0;

    public async Task<bool> PlayNowAsync(
        Guid broadcasterId,
        string trackUri,
        CancellationToken cancellationToken = default
    )
    {
        string? videoId = ExtractVideoId(trackUri);
        if (videoId is null)
            return false;

        IReadOnlyList<Guid> players = await _players.FindPlayersAsync(
            broadcasterId,
            cancellationToken
        );
        if (players.Count == 0)
            return false;

        YouTubeQueuedTrack queued = await DescribeAsync(broadcasterId, videoId, cancellationToken);
        await _players.PlayAsync(
            broadcasterId,
            players,
            videoId,
            cancellationToken,
            queued.Section
        );
        _playerState.MarkPushed(broadcasterId, queued);
        return true;
    }

    private async Task<IReadOnlyList<Guid>> OwnerAsync(
        Guid broadcasterId,
        CancellationToken cancellationToken
    )
    {
        IReadOnlyList<Guid> owner = await _players.FindPlayersAsync(
            broadcasterId,
            cancellationToken
        );
        return owner.Count > 0 ? owner : throw new NoActiveDeviceException(ProviderName);
    }

    public Task PreviousAsync(Guid broadcasterId, CancellationToken cancellationToken = default)
    {
        // No transport control on the YouTube Data API — capability permanently absent; consumers
        // never reach this member through the capability gate.
        _logger.LogDebug("YouTubeMusicProvider.PreviousAsync has no API-side transport");
        return Task.CompletedTask;
    }

    public async Task SetVolumeAsync(
        Guid broadcasterId,
        int volumePercent,
        CancellationToken cancellationToken = default
    )
    {
        IReadOnlyList<Guid> owner = await OwnerAsync(broadcasterId, cancellationToken);
        await _players.VolumeAsync(broadcasterId, owner, volumePercent, cancellationToken);
    }

    public async Task SeekAsync(
        Guid broadcasterId,
        int positionSeconds,
        CancellationToken cancellationToken = default
    )
    {
        IReadOnlyList<Guid> owner = await OwnerAsync(broadcasterId, cancellationToken);
        await _players.SeekAsync(broadcasterId, owner, positionSeconds * 1000L, cancellationToken);
    }

    public Task SetShuffleAsync(
        Guid broadcasterId,
        bool enabled,
        CancellationToken cancellationToken = default
    )
    {
        _logger.LogDebug("YouTubeMusicProvider.SetShuffleAsync has no API-side transport");
        return Task.CompletedTask;
    }

    public Task SetRepeatAsync(
        Guid broadcasterId,
        MusicRepeatMode mode,
        CancellationToken cancellationToken = default
    )
    {
        _logger.LogDebug("YouTubeMusicProvider.SetRepeatAsync has no API-side transport");
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<MusicDeviceInfo>> GetDevicesAsync(
        Guid broadcasterId,
        CancellationToken cancellationToken = default
    )
    {
        _logger.LogDebug("YouTubeMusicProvider.GetDevicesAsync has no API-side transport");
        return Task.FromResult<IReadOnlyList<MusicDeviceInfo>>([]);
    }

    public Task TransferPlaybackAsync(
        Guid broadcasterId,
        string deviceId,
        bool play,
        CancellationToken cancellationToken = default
    )
    {
        _logger.LogDebug("YouTubeMusicProvider.TransferPlaybackAsync has no API-side transport");
        return Task.CompletedTask;
    }

    public async Task<TrackInfo?> GetCurrentTrackAsync(
        Guid broadcasterId,
        CancellationToken cancellationToken = default,
        bool isBackgroundPoll = false
    )
    {
        // The player reports no volume. The level the streamer last chose is the one it plays at; a channel that
        // never chose one plays at the page's own start level. Without it an ease and a volume step have no
        // starting point.
        int? chosen = null;
        if (_ownerVolume is not null)
            chosen = await _ownerVolume.LoadAsync(broadcasterId, cancellationToken);
        int volume = chosen ?? PlayerStartVolume;

        // The overlay player has no previous, shuffle or repeat (see Capabilities), so the now-playing state says
        // so and the dashboard hides those controls instead of showing buttons that do nothing.
        // §3.5.2: the Data API has no "currently playing" concept. The channel's overlay IFrame player reports
        // it over the OverlayHub; a report counts only while it is fresh (a closed page goes silent).
        YouTubePlayerReport? report = _playerState.GetFresh(broadcasterId);

        // A video pushed to the player is the current one from the push on; the report still names the old
        // video until the player answers, and its progress belongs to that old video.
        YouTubeQueuedTrack? pending = _playerState.PendingPushed(broadcasterId);
        if (pending is not null)
        {
            bool reportIsForPending = string.Equals(
                report?.VideoId,
                pending.VideoId,
                StringComparison.Ordinal
            );
            return new()
            {
                TrackName = pending.Title,
                Artist = pending.Artist,
                Album = string.Empty,
                DurationMs = pending.PlayedDurationMs,
                AlbumArtUrl = pending.ThumbnailUrl,
                TrackUri = WatchUrl(pending.VideoId),
                Provider = ProviderName,
                ProviderTrackId = pending.VideoId,
                IsPlaying = true,
                ProgressMs = reportIsForPending ? pending.ProgressOf(report!.PositionMs) : 0,
                VolumePercent = volume,
                CanSkipPrevious = false,
                CanSetShuffle = false,
                CanSetRepeat = false,
            };
        }

        if (report?.State is not (YouTubePlayerState.Playing or YouTubePlayerState.Paused))
            return null;

        // A video the player runs that this provider did not push (the page was reopened, or the streamer
        // picked it there) still has a title, channel, length and art when it was resolved before: read them
        // from the video cache, and fall back to the video's own thumbnail so the card is never blank.
        YouTubeQueuedTrack? known = _playerState.PushedTrack(broadcasterId, report.VideoId);
        TrackInfo? cached = known is null ? _videos.Get(report.VideoId) : null;
        return new()
        {
            TrackName = known?.Title ?? cached?.TrackName ?? string.Empty,
            Artist = known?.Artist ?? cached?.Artist ?? string.Empty,
            Album = string.Empty,
            DurationMs = known?.PlayedDurationMs ?? cached?.DurationMs ?? 0,
            AlbumArtUrl =
                known?.ThumbnailUrl
                ?? cached?.AlbumArtUrl
                ?? $"https://i.ytimg.com/vi/{report.VideoId}/hqdefault.jpg",
            TrackUri = WatchUrl(report.VideoId),
            Provider = ProviderName,
            ProviderTrackId = report.VideoId,
            IsPlaying = report.State == YouTubePlayerState.Playing,
            ProgressMs =
                known?.ProgressOf(report.PositionMs)
                ?? (int)Math.Clamp(report.PositionMs, 0, int.MaxValue),
            VolumePercent = volume,
            CanSkipPrevious = false,
            CanSetShuffle = false,
            CanSetRepeat = false,
        };
    }

    public async Task<(
        IReadOnlyList<TrackInfo> Tracks,
        MusicProviderFailureReason Failure
    )> SearchAsync(
        Guid broadcasterId,
        string query,
        int maxResults = 5,
        CancellationToken cancellationToken = default
    )
    {
        if (string.IsNullOrWhiteSpace(query))
            return ([], MusicProviderFailureReason.None);

        int limit = Math.Clamp(maxResults, 1, MaxSearchResults);
        IReadOnlyList<YouTubeWebSearchHit>? hits = await _webSearch.SearchAsync(
            query,
            cancellationToken
        );
        if (hits is null)
            return ([], MusicProviderFailureReason.Unavailable);

        // The web search carries no embed or age flags, so each hit is resolved keyless (oEmbed + player
        // data) at the same time; relevance order is kept. A hit keyless cannot read falls back to the
        // 1-unit videos.list lookup when a key exists (never to search.list).
        (TrackInfo? Track, MusicProviderFailureReason Failure)[] resolved = await Task.WhenAll(
            hits.Take(limit)
                .Select(hit => ResolveTrackAsync(broadcasterId, hit.VideoId, cancellationToken))
        );

        List<TrackInfo> results = [];
        foreach ((TrackInfo? track, MusicProviderFailureReason failure) in resolved)
        {
            // SR gates (section 3.5/3.5.2): a candidate the viewer could pick must actually be playable in
            // the browser-source player: embeddable, not age-restricted, on demand, with a length.
            if (
                track is null
                || failure != MusicProviderFailureReason.None
                || !track.IsEmbeddable
                || track.IsAgeRestricted
                || track.DurationMs <= 0
            )
                continue;

            _videos.Put(track); // the picked hit's hand-over to the player reads it from here.
            results.Add(track);
        }

        return (results, MusicProviderFailureReason.None);
    }

    // A bare word is never claimed: "mockingbird" has the length of a video id (Stoney, 2026-11-28).
    public bool OwnsLink(string link) =>
        YouTubeUrl(ChatLinkText.Normalize(link)) is not null && ExtractVideoId(link) is not null;

    public async Task<(TrackInfo? Track, MusicProviderFailureReason Failure)> ResolveTrackAsync(
        Guid broadcasterId,
        string uriOrId,
        CancellationToken cancellationToken = default
    )
    {
        // Parse the id BEFORE any config/HTTP so garbage input fails closed without a call.
        string? videoId = ExtractVideoId(uriOrId);
        if (videoId is null)
            return (null, WhyNoVideoId(uriOrId)); // plain text resolves to nothing, so it is searched.
        // Only videos that passed the gates below are cached; their embed/age flags travel with them.
        TrackInfo? cached = _videos.Get(videoId);
        if (cached is not null)
            return (cached, MusicProviderFailureReason.None);

        // Keyless first: it costs no Data API quota. Only "could not read it" falls through to the key.
        (TrackInfo? keylessTrack, MusicProviderFailureReason keylessFailure) =
            await _keyless.ResolveAsync(videoId, cancellationToken);
        if (
            keylessFailure
            is not (
                MusicProviderFailureReason.Unavailable
                or MusicProviderFailureReason.UnknownLength
            )
        )
        {
            if (keylessTrack is not null && keylessFailure == MusicProviderFailureReason.None)
                _videos.Put(keylessTrack);
            if (
                keylessFailure == MusicProviderFailureReason.TrackMissing
                && IsVideoId(uriOrId.Trim())
            )
                return (null, MusicProviderFailureReason.None); // a bare word may be a song title: search it.
            return (keylessTrack, keylessFailure);
        }

        string? apiKey = await ApiKeyAsync(cancellationToken);
        if (apiKey is null)
            return (null, keylessFailure);
        if (_quota.TryGetCoolingUntil(out _))
            return (null, MusicProviderFailureReason.QuotaExhausted);

        string videosUrl =
            $"{YouTubeApiBase}/videos?part=snippet,contentDetails,status"
            + $"&id={videoId}"
            + $"&key={Uri.EscapeDataString(apiKey)}";

        (YouTubeVideoListResponse? response, MusicProviderFailureReason failure) =
            await GetJsonAsync<YouTubeVideoListResponse>(
                videosUrl,
                "videos.list",
                cancellationToken
            );
        if (failure != MusicProviderFailureReason.None)
            return (null, failure);

        // videos.list answers private and deleted videos alike with no item. A pasted link meant that
        // video, so it gets its own answer; a bare 11-character word may be a song title, so it falls
        // through to search instead.
        YouTubeVideo? video = response?.Items?.FirstOrDefault(item => item.Id == videoId);
        if (video is null)
            return (
                null,
                IsVideoId(uriOrId.Trim()) switch
                {
                    true => MusicProviderFailureReason.None,
                    false => MusicProviderFailureReason.TrackMissing,
                }
            );

        // A live or upcoming broadcast is not a resolvable on-demand track.
        if (!IsOnDemand(video.Snippet))
            return (null, MusicProviderFailureReason.LiveBroadcast);

        if (IsPlayableNowhere(video))
            return (null, MusicProviderFailureReason.NotPlayableInRegion);

        // An on-demand video with no readable length would pass the length cap as "0 seconds".
        if (ParseDurationMs(video.ContentDetails?.Duration) <= 0)
            return (null, MusicProviderFailureReason.UnknownLength);

        // Unlike search, resolve keeps a found on-demand video and returns it WITH its gate flags
        // (embeddable/age/explicit) so the SR pipeline can reject with the precise reason (§3.5.2
        // failure taxonomy: not_embeddable / age_restricted), rather than a bare "not found".
        TrackInfo track = MapToTrackInfo(video);
        _videos.Put(track);
        return (track, MusicProviderFailureReason.None);
    }

    public async Task<bool> AddToQueueAsync(
        Guid broadcasterId,
        string trackUri,
        CancellationToken cancellationToken = default
    )
    {
        // §3.5.2: YouTube plays through the channel's browser-source IFrame player, not a provider-side
        // queue. The hand-over goes to that open page: an idle player is told to play now, a busy one gets
        // the video in its one-slot "next" buffer until it reports the current video ended. No open player
        // Audio page means nothing can play yet, so the request stays in the next slot until it attaches.
        string? videoId = ExtractVideoId(trackUri);
        if (videoId is null)
            return false;

        YouTubeQueuedTrack queued = await DescribeAsync(broadcasterId, videoId, cancellationToken);
        IReadOnlyList<Guid> players = await _players.FindPlayersAsync(
            broadcasterId,
            cancellationToken
        );
        if (players.Count == 0)
        {
            _playerState.SetNext(broadcasterId, queued);
            return true;
        }

        if (_playerState.IsBusy(broadcasterId))
        {
            _playerState.SetNext(broadcasterId, queued);
            return true;
        }

        await _players.PlayAsync(
            broadcasterId,
            players,
            videoId,
            cancellationToken,
            queued.Section
        );
        _playerState.MarkPushed(broadcasterId, queued);
        return true;
    }

    /// <summary>The title and channel for the video; empty strings when it cannot be resolved (best effort).</summary>
    private async Task<YouTubeQueuedTrack> DescribeAsync(
        Guid broadcasterId,
        string videoId,
        CancellationToken cancellationToken
    )
    {
        (TrackInfo? track, _) = await ResolveTrackAsync(broadcasterId, videoId, cancellationToken);
        int durationMs = track?.DurationMs ?? 0;
        // A failed or slow SponsorBlock answers null: the whole video plays as it always did.
        YouTubeMusicSection? section = await _sponsorBlock.ReadMusicSectionAsync(
            videoId,
            durationMs,
            cancellationToken
        );
        return new(
            videoId,
            track?.TrackName ?? string.Empty,
            track?.Artist ?? string.Empty,
            durationMs,
            track?.AlbumArtUrl,
            section?.StartMs ?? 0,
            section?.EndMs ?? 0
        );
    }

    public Task<IReadOnlyList<TrackInfo>?> GetQueueAsync(
        Guid broadcasterId,
        CancellationToken cancellationToken = default
    )
    {
        // The only provider-side queue is the player's one-slot "next" buffer (see AddToQueueAsync).
        YouTubeQueuedTrack? next = _playerState.PeekNext(broadcasterId);
        IReadOnlyList<TrackInfo> queue = (next is null) switch
        {
            true => [],
            false =>
            [
                new()
                {
                    TrackName = next.Title,
                    Artist = next.Artist,
                    Album = string.Empty,
                    DurationMs = next.DurationMs,
                    AlbumArtUrl = next.ThumbnailUrl,
                    TrackUri = WatchUrl(next.VideoId),
                    Provider = ProviderName,
                    ProviderTrackId = next.VideoId,
                },
            ],
        };
        return Task.FromResult<IReadOnlyList<TrackInfo>?>(queue);
    }

    public Task<string?> GetEmbeddedPlaybackTokenAsync(
        Guid broadcasterId,
        CancellationToken cancellationToken = default
    )
    {
        // No EmbeddedPlayback capability declared — YouTube already plays through our own browser-source
        // IFrame player, so there is no separate SDK-device token to mint.
        return Task.FromResult<string?>(null);
    }

    // ─── IMusicProviderManageApi (§3.10 — per-user manage over the youtube.manage OAuth token) ─

    public async Task<Result<IReadOnlyList<MusicPlaylistDto>>> ListPlaylistsAsync(
        Guid broadcasterId,
        string provider,
        CancellationToken cancellationToken = default
    )
    {
        string? token = await GetManageTokenAsync(broadcasterId, cancellationToken);
        if (token is null)
            return NotConnected<IReadOnlyList<MusicPlaylistDto>>();

        string url =
            $"{YouTubeApiBase}/playlists?part=snippet,status,contentDetails&mine=true&maxResults=50";
        (HttpStatusCode? status, YouTubePlaylistListResponse? page) =
            await GetManageJsonAsync<YouTubePlaylistListResponse>(url, token, cancellationToken);

        if (status is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            return MissingScope<IReadOnlyList<MusicPlaylistDto>>();
        if (page?.Items is null)
            return Unavailable<IReadOnlyList<MusicPlaylistDto>>();

        IReadOnlyList<MusicPlaylistDto> playlists = page
            .Items.Select(MapPlaylistDto)
            .ToList()
            .AsReadOnly();
        return Result.Success(playlists);
    }

    public async Task<Result<MusicPlaylistDto>> CreatePlaylistAsync(
        Guid broadcasterId,
        string provider,
        CreateMusicPlaylistDto request,
        CancellationToken cancellationToken = default
    )
    {
        string? token = await GetManageTokenAsync(broadcasterId, cancellationToken);
        if (token is null)
            return NotConnected<MusicPlaylistDto>();

        object body = new
        {
            snippet = new
            {
                title = request.Name,
                description = request.Description ?? string.Empty,
            },
            status = new { privacyStatus = request.IsPublic ? "public" : "private" },
        };
        HttpResponseMessage? response = await SendManageAsync(
            HttpMethod.Post,
            $"{YouTubeApiBase}/playlists?part=snippet,status",
            token,
            body,
            cancellationToken
        );

        Result outcome = ManageOutcome(response, "The playlist");
        if (outcome.IsFailure)
            return outcome.WithValue<MusicPlaylistDto>(default!);

        YouTubePlaylist? created = await response!.Content.ReadFromJsonAsync<YouTubePlaylist>(
            ProviderJson.Web,
            cancellationToken: cancellationToken
        );
        if (created is null)
            return Unavailable<MusicPlaylistDto>();

        return Result.Success(MapPlaylistDto(created));
    }

    public async Task<Result<MusicPlaylistDto>> UpdatePlaylistAsync(
        Guid broadcasterId,
        string provider,
        string playlistId,
        UpdateMusicPlaylistDto request,
        CancellationToken cancellationToken = default
    )
    {
        if (request.Name is null && request.Description is null && request.IsPublic is null)
            return Result.Failure<MusicPlaylistDto>("Nothing to update.", "VALIDATION_FAILED");

        string? token = await GetManageTokenAsync(broadcasterId, cancellationToken);
        if (token is null)
            return NotConnected<MusicPlaylistDto>();

        // playlists.update (PUT) REPLACES the snippet — title is required — so read the current
        // playlist, merge the provided fields, then PUT the whole thing back carrying its id.
        string readUrl =
            $"{YouTubeApiBase}/playlists?part=snippet,status&id={Uri.EscapeDataString(playlistId)}";
        (HttpStatusCode? readStatus, YouTubePlaylistListResponse? read) =
            await GetManageJsonAsync<YouTubePlaylistListResponse>(
                readUrl,
                token,
                cancellationToken
            );
        if (readStatus is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            return MissingScope<MusicPlaylistDto>();

        YouTubePlaylist? existing = read?.Items?.FirstOrDefault();
        if (existing is null)
            return Result.Failure<MusicPlaylistDto>(
                "The playlist was not found on YouTube.",
                "NOT_FOUND"
            );

        string title = request.Name ?? existing.Snippet?.Title ?? string.Empty;
        string description = request.Description ?? existing.Snippet?.Description ?? string.Empty;
        string privacyStatus = request.IsPublic switch
        {
            { } isPublic => (isPublic ? "public" : "private"),
            _ => existing.Status?.PrivacyStatus ?? "private",
        };

        object body = new
        {
            id = playlistId,
            snippet = new { title, description },
            status = new { privacyStatus },
        };
        HttpResponseMessage? response = await SendManageAsync(
            HttpMethod.Put,
            $"{YouTubeApiBase}/playlists?part=snippet,status",
            token,
            body,
            cancellationToken
        );

        Result outcome = ManageOutcome(response, "The playlist");
        if (outcome.IsFailure)
            return outcome.WithValue<MusicPlaylistDto>(default!);

        YouTubePlaylist? updated = await response!.Content.ReadFromJsonAsync<YouTubePlaylist>(
            ProviderJson.Web,
            cancellationToken: cancellationToken
        );
        if (updated is null)
            return Unavailable<MusicPlaylistDto>();

        return Result.Success(MapPlaylistDto(updated));
    }

    public async Task<Result> DeletePlaylistAsync(
        Guid broadcasterId,
        string provider,
        string playlistId,
        CancellationToken cancellationToken = default
    )
    {
        string? token = await GetManageTokenAsync(broadcasterId, cancellationToken);
        if (token is null)
            return NotConnected();

        string url = $"{YouTubeApiBase}/playlists?id={Uri.EscapeDataString(playlistId)}";
        HttpResponseMessage? response = await SendManageAsync(
            HttpMethod.Delete,
            url,
            token,
            null,
            cancellationToken
        );
        return ManageOutcome(response, "The playlist");
    }

    public async Task<Result> AddPlaylistTracksAsync(
        Guid broadcasterId,
        string provider,
        string playlistId,
        IReadOnlyList<string> trackUris,
        CancellationToken cancellationToken = default
    )
    {
        if (trackUris.Count == 0)
            return Result.Failure("No items given.", "VALIDATION_FAILED");

        string? token = await GetManageTokenAsync(broadcasterId, cancellationToken);
        if (token is null)
            return NotConnected();

        foreach (string uri in trackUris)
        {
            string? videoId = ExtractVideoId(uri);
            if (videoId is null)
                return Result.Failure("Invalid YouTube video id.", "VALIDATION_FAILED");

            object body = new
            {
                snippet = new { playlistId, resourceId = new { kind = "youtube#video", videoId } },
            };
            HttpResponseMessage? response = await SendManageAsync(
                HttpMethod.Post,
                $"{YouTubeApiBase}/playlistItems?part=snippet",
                token,
                body,
                cancellationToken
            );

            Result outcome = ManageOutcome(response, "The playlist");
            if (outcome.IsFailure)
                return outcome;
        }

        return Result.Success();
    }

    public async Task<Result<bool>> IsTrackInPlaylistAsync(
        Guid broadcasterId,
        string provider,
        string playlistId,
        string trackUri,
        CancellationToken cancellationToken = default
    )
    {
        string? videoId = ExtractVideoId(trackUri);
        if (videoId is null)
            return Result.Failure<bool>("Invalid YouTube video id.", "VALIDATION_FAILED");

        string? token = await GetManageTokenAsync(broadcasterId, cancellationToken);
        if (token is null)
            return NotConnected<bool>();

        string baseUrl =
            $"{YouTubeApiBase}/playlistItems?part=contentDetails&maxResults=50"
            + $"&playlistId={Uri.EscapeDataString(playlistId)}";
        string? pageToken = null;
        int pagesRead = 0;
        do
        {
            if (pagesRead++ >= MaxContainsPages)
                return Result.Success(false); // not found inside the budget: treated as not present.
            string url = (pageToken is null) switch
            {
                true => baseUrl,
                false => $"{baseUrl}&pageToken={Uri.EscapeDataString(pageToken)}",
            };
            (HttpStatusCode? status, YouTubePlaylistItemListResponse? page) =
                await GetManageJsonAsync<YouTubePlaylistItemListResponse>(
                    url,
                    token,
                    cancellationToken
                );
            if (status is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
                return MissingScope<bool>();
            if (status == HttpStatusCode.NotFound)
                return Result.Failure<bool>("The playlist was not found on YouTube.", "NOT_FOUND");
            if (page?.Items is null)
                return Result.Failure<bool>(
                    "YouTube is temporarily unavailable.",
                    "SERVICE_UNAVAILABLE"
                );

            if (
                page.Items.Any(entry =>
                    string.Equals(entry.ContentDetails?.VideoId, videoId, StringComparison.Ordinal)
                )
            )
                return Result.Success(true);

            pageToken = string.IsNullOrEmpty(page.NextPageToken) ? null : page.NextPageToken;
        } while (pageToken is not null);

        return Result.Success(false);
    }

    public async Task<Result> RemovePlaylistTracksAsync(
        Guid broadcasterId,
        string provider,
        string playlistId,
        IReadOnlyList<string> trackUris,
        CancellationToken cancellationToken = default
    )
    {
        if (trackUris.Count == 0)
            return Result.Failure("No items given.", "VALIDATION_FAILED");

        string? token = await GetManageTokenAsync(broadcasterId, cancellationToken);
        if (token is null)
            return NotConnected();

        foreach (string uri in trackUris)
        {
            string? videoId = ExtractVideoId(uri);
            if (videoId is null)
                return Result.Failure("Invalid YouTube video id.", "VALIDATION_FAILED");

            // playlistItems.delete needs the playlistItem id (NOT the video id) — resolve it first.
            string listUrl =
                $"{YouTubeApiBase}/playlistItems?part=id&playlistId={Uri.EscapeDataString(playlistId)}"
                + $"&videoId={Uri.EscapeDataString(videoId)}&maxResults=50";
            (HttpStatusCode? listStatus, YouTubePlaylistItemListResponse? list) =
                await GetManageJsonAsync<YouTubePlaylistItemListResponse>(
                    listUrl,
                    token,
                    cancellationToken
                );
            if (listStatus is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
                return MissingScope();

            string? itemId = list?.Items?.FirstOrDefault()?.Id;
            if (itemId is null)
                return Result.Failure("The track was not found on the playlist.", "NOT_FOUND");

            HttpResponseMessage? response = await SendManageAsync(
                HttpMethod.Delete,
                $"{YouTubeApiBase}/playlistItems?id={Uri.EscapeDataString(itemId)}",
                token,
                null,
                cancellationToken
            );

            Result outcome = ManageOutcome(response, "The playlist");
            if (outcome.IsFailure)
                return outcome;
        }

        return Result.Success();
    }

    public async Task<Result> SaveTracksAsync(
        Guid broadcasterId,
        string provider,
        IReadOnlyList<string> trackUris,
        CancellationToken cancellationToken = default
    ) => await RateEachAsync(broadcasterId, trackUris, "like", cancellationToken);

    public async Task<Result> RemoveSavedTracksAsync(
        Guid broadcasterId,
        string provider,
        IReadOnlyList<string> trackUris,
        CancellationToken cancellationToken = default
    ) => await RateEachAsync(broadcasterId, trackUris, "none", cancellationToken);

    public async Task<Result> RateTrackAsync(
        Guid broadcasterId,
        string provider,
        string trackUri,
        MusicRating rating,
        CancellationToken cancellationToken = default
    )
    {
        string? videoId = ExtractVideoId(trackUri);
        if (videoId is null)
            return Result.Failure("Invalid YouTube video id.", "VALIDATION_FAILED");

        string ratingValue = rating switch
        {
            MusicRating.Like => "like",
            MusicRating.Dislike => "dislike",
            _ => "none",
        };

        string? token = await GetManageTokenAsync(broadcasterId, cancellationToken);
        if (token is null)
            return NotConnected();

        return await RateVideoAsync(token, videoId, ratingValue, cancellationToken);
    }

    public async Task<Result> FollowAsync(
        Guid broadcasterId,
        string provider,
        MusicFollowTarget target,
        string targetId,
        CancellationToken cancellationToken = default
    )
    {
        // YouTube's only follow analogue is a channel subscription; artist/playlist targets (gated on
        // Library at the front, which YouTube declares) fail closed here.
        if (target != MusicFollowTarget.Channel)
            return Result.Failure(
                "YouTube follows are channel subscriptions only.",
                "CAPABILITY_UNSUPPORTED"
            );

        string? token = await GetManageTokenAsync(broadcasterId, cancellationToken);
        if (token is null)
            return NotConnected();

        object body = new
        {
            snippet = new { resourceId = new { kind = "youtube#channel", channelId = targetId } },
        };
        HttpResponseMessage? response = await SendManageAsync(
            HttpMethod.Post,
            $"{YouTubeApiBase}/subscriptions?part=snippet",
            token,
            body,
            cancellationToken
        );
        return ManageOutcome(response, "The channel");
    }

    public async Task<Result> UnfollowAsync(
        Guid broadcasterId,
        string provider,
        MusicFollowTarget target,
        string targetId,
        CancellationToken cancellationToken = default
    )
    {
        if (target != MusicFollowTarget.Channel)
            return Result.Failure(
                "YouTube follows are channel subscriptions only.",
                "CAPABILITY_UNSUPPORTED"
            );

        string? token = await GetManageTokenAsync(broadcasterId, cancellationToken);
        if (token is null)
            return NotConnected();

        // subscriptions.delete needs the subscription id — find the caller's subscription to the channel.
        string listUrl =
            $"{YouTubeApiBase}/subscriptions?part=id&mine=true&forChannelId={Uri.EscapeDataString(targetId)}&maxResults=1";
        (HttpStatusCode? listStatus, YouTubeSubscriptionListResponse? list) =
            await GetManageJsonAsync<YouTubeSubscriptionListResponse>(
                listUrl,
                token,
                cancellationToken
            );
        if (listStatus is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            return MissingScope();

        string? subscriptionId = list?.Items?.FirstOrDefault()?.Id;
        if (subscriptionId is null)
            return Result.Failure("No subscription to that channel was found.", "NOT_FOUND");

        HttpResponseMessage? response = await SendManageAsync(
            HttpMethod.Delete,
            $"{YouTubeApiBase}/subscriptions?id={Uri.EscapeDataString(subscriptionId)}",
            token,
            null,
            cancellationToken
        );
        return ManageOutcome(response, "The channel");
    }

    // ─── IMusicProviderManageApi reads (§3.10 — added 2026-07-05) ────────────

    public async Task<Result<IReadOnlyList<TrackInfo>>> GetSavedTracksAsync(
        Guid broadcasterId,
        string provider,
        int limit = 50,
        int offset = 0,
        CancellationToken cancellationToken = default
    )
    {
        string? token = await GetManageTokenAsync(broadcasterId, cancellationToken);
        if (token is null)
            return NotConnected<IReadOnlyList<TrackInfo>>();

        // The liked-videos list is videos.list?myRating=like (OAuth, NOT the app key). YouTube paginates
        // by pageToken, not offset — offset is a no-op for this first-page read.
        int cappedLimit = Math.Clamp(limit, 1, MaxSearchResults);
        string url =
            $"{YouTubeApiBase}/videos?part=snippet,contentDetails,status&myRating=like&maxResults={cappedLimit}";
        (HttpStatusCode? status, YouTubeVideoListResponse? response) =
            await GetManageJsonAsync<YouTubeVideoListResponse>(url, token, cancellationToken);

        if (status is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            return MissingScope<IReadOnlyList<TrackInfo>>();
        if (response?.Items is null)
            return Unavailable<IReadOnlyList<TrackInfo>>();

        IReadOnlyList<TrackInfo> tracks = response
            .Items.Select(MapToTrackInfo)
            .ToList()
            .AsReadOnly();
        return Result.Success(tracks);
    }

    public async Task<Result<IReadOnlyList<bool>>> AreTracksSavedAsync(
        Guid broadcasterId,
        string provider,
        IReadOnlyList<string> trackUris,
        CancellationToken cancellationToken = default
    )
    {
        if (trackUris.Count == 0)
            return Result.Success<IReadOnlyList<bool>>([]);

        string? token = await GetManageTokenAsync(broadcasterId, cancellationToken);
        if (token is null)
            return NotConnected<IReadOnlyList<bool>>();

        // Map each requested uri to its video id (null → never saved), batch getRating in ≤50-id calls,
        // then read back positionally: saved ≙ rating "like".
        List<string?> videoIds = [.. trackUris.Select(ExtractVideoId)];
        List<string> distinctIds =
        [
            .. videoIds
                .Where(id => id is not null)
                .Select(id => id!)
                .Distinct(StringComparer.Ordinal),
        ];

        Dictionary<string, string> ratingById = new(StringComparer.Ordinal);
        for (int offset = 0; offset < distinctIds.Count; offset += RatingIdsPerRequest)
        {
            List<string> chunk = [.. distinctIds.Skip(offset).Take(RatingIdsPerRequest)];
            string url =
                $"{YouTubeApiBase}/videos/getRating?id={Uri.EscapeDataString(string.Join(",", chunk))}";
            (HttpStatusCode? status, YouTubeRatingListResponse? response) =
                await GetManageJsonAsync<YouTubeRatingListResponse>(url, token, cancellationToken);

            if (status is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
                return MissingScope<IReadOnlyList<bool>>();
            if (response?.Items is null)
                return Unavailable<IReadOnlyList<bool>>();

            foreach (YouTubeRating item in response.Items)
            {
                if (item.VideoId is not null && item.Rating is not null)
                    ratingById[item.VideoId] = item.Rating;
            }
        }

        IReadOnlyList<bool> saved = videoIds
            .Select(id =>
                id is not null
                && ratingById.TryGetValue(id, out string? rating)
                && string.Equals(rating, "like", StringComparison.OrdinalIgnoreCase)
            )
            .ToList()
            .AsReadOnly();
        return Result.Success(saved);
    }

    public async Task<Result<IReadOnlyList<MusicFollowDto>>> GetFollowedAsync(
        Guid broadcasterId,
        string provider,
        MusicFollowTarget target,
        int limit = 50,
        CancellationToken cancellationToken = default
    )
    {
        // Artist/playlist follow lists have no YouTube analogue (channels only); they gate on Library
        // at the front (which YouTube declares) and fail closed here.
        if (target != MusicFollowTarget.Channel)
            return Result.Failure<IReadOnlyList<MusicFollowDto>>(
                "YouTube follows are channel subscriptions only.",
                "CAPABILITY_UNSUPPORTED"
            );

        string? token = await GetManageTokenAsync(broadcasterId, cancellationToken);
        if (token is null)
            return NotConnected<IReadOnlyList<MusicFollowDto>>();

        int cappedLimit = Math.Clamp(limit, 1, MaxSearchResults);
        string url =
            $"{YouTubeApiBase}/subscriptions?part=snippet&mine=true&maxResults={cappedLimit}";
        (HttpStatusCode? status, YouTubeSubscriptionListResponse? response) =
            await GetManageJsonAsync<YouTubeSubscriptionListResponse>(
                url,
                token,
                cancellationToken
            );

        if (status is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            return MissingScope<IReadOnlyList<MusicFollowDto>>();
        if (response?.Items is null)
            return Unavailable<IReadOnlyList<MusicFollowDto>>();

        IReadOnlyList<MusicFollowDto> channels = response
            .Items.Where(item => item.Snippet?.ResourceId?.ChannelId is not null)
            .Select(item => new MusicFollowDto(
                item.Snippet!.ResourceId!.ChannelId!,
                item.Snippet.Title ?? string.Empty,
                BestThumbnailUrl(item.Snippet.Thumbnails)
            ))
            .ToList()
            .AsReadOnly();
        return Result.Success(channels);
    }

    // ─── Manage token (youtube.manage OAuth from the vault) ──────────────────

    /// <summary>The shared custody path (<see cref="IYouTubeAccessTokenProvider"/>) — vault lookup +
    /// transparent refresh live there, shared with the live-chat poller.</summary>
    private Task<string?> GetManageTokenAsync(
        Guid broadcasterId,
        CancellationToken cancellationToken
    ) => _accessTokens.GetAccessTokenAsync(broadcasterId, cancellationToken);

    // ─── Manage HTTP + failure mapping ───────────────────────────────────────

    private async Task<Result> RateVideoAsync(
        string token,
        string videoId,
        string rating,
        CancellationToken cancellationToken
    )
    {
        string url =
            $"{YouTubeApiBase}/videos/rate?id={Uri.EscapeDataString(videoId)}&rating={rating}";
        HttpResponseMessage? response = await SendManageAsync(
            HttpMethod.Post,
            url,
            token,
            null,
            cancellationToken
        );
        return ManageOutcome(response, "The video");
    }

    private async Task<Result> RateEachAsync(
        Guid broadcasterId,
        IReadOnlyList<string> trackUris,
        string rating,
        CancellationToken cancellationToken
    )
    {
        if (trackUris.Count == 0)
            return Result.Failure("No items given.", "VALIDATION_FAILED");

        string? token = await GetManageTokenAsync(broadcasterId, cancellationToken);
        if (token is null)
            return NotConnected();

        foreach (string uri in trackUris)
        {
            string? videoId = ExtractVideoId(uri);
            if (videoId is null)
                return Result.Failure("Invalid YouTube video id.", "VALIDATION_FAILED");

            Result outcome = await RateVideoAsync(token, videoId, rating, cancellationToken);
            if (outcome.IsFailure)
                return outcome;
        }

        return Result.Success();
    }

    private async Task<HttpResponseMessage?> SendManageAsync(
        HttpMethod method,
        string url,
        string token,
        object? body,
        CancellationToken cancellationToken
    )
    {
        HttpRequestMessage request = new(method, url);
        request.Headers.Authorization = new("Bearer", token);
        if (body is not null)
            request.Content = JsonContent.Create(body);

        try
        {
            HttpResponseMessage response = await _http.SendAsync(request, cancellationToken);
            await _rejections.ReportAsync(request, response, cancellationToken);
            return response;
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogError(ex, "YouTube manage request failed: {Method} {Url}", method, url);
            return null;
        }
    }

    private async Task<(HttpStatusCode? Status, T? Body)> GetManageJsonAsync<T>(
        string url,
        string token,
        CancellationToken cancellationToken
    )
        where T : class
    {
        HttpRequestMessage request = new(HttpMethod.Get, url);
        request.Headers.Authorization = new("Bearer", token);

        try
        {
            HttpResponseMessage response = await _http.SendAsync(request, cancellationToken);
            await _rejections.ReportAsync(request, response, cancellationToken);
            if (!response.IsSuccessStatusCode)
                return (response.StatusCode, null);

            T? body = await response.Content.ReadFromJsonAsync<T>(
                ProviderJson.Web,
                cancellationToken: cancellationToken
            );
            return (response.StatusCode, body);
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogError(ex, "YouTube manage read failed: GET {Url}", url);
            return (null, null);
        }
    }

    private static Result<T> NotConnected<T>() =>
        Result.Failure<T>("YouTube is not connected for this channel.", "MISSING_SCOPE");

    private static Result NotConnected() =>
        Result.Failure("YouTube is not connected for this channel.", "MISSING_SCOPE");

    private static Result<T> MissingScope<T>() =>
        Result.Failure<T>("The YouTube connection is missing the required scope.", "MISSING_SCOPE");

    private static Result MissingScope() =>
        Result.Failure("The YouTube connection is missing the required scope.", "MISSING_SCOPE");

    private static Result<T> Unavailable<T>() =>
        Result.Failure<T>("YouTube is temporarily unavailable.", "SERVICE_UNAVAILABLE");

    private static Result ManageOutcome(HttpResponseMessage? response, string notFoundSubject)
    {
        if (response is null)
            return Result.Failure("YouTube is temporarily unavailable.", "SERVICE_UNAVAILABLE");

        if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            return Result.Failure(
                "The YouTube connection is missing the required scope.",
                "MISSING_SCOPE"
            );

        if (response.StatusCode == HttpStatusCode.NotFound)
            return Result.Failure($"{notFoundSubject} was not found on YouTube.", "NOT_FOUND");

        if (!response.IsSuccessStatusCode)
            return Result.Failure("YouTube is temporarily unavailable.", "SERVICE_UNAVAILABLE");

        return Result.Success();
    }

    private static MusicPlaylistDto MapPlaylistDto(YouTubePlaylist playlist) =>
        new(
            playlist.Id ?? string.Empty,
            playlist.Snippet?.Title ?? string.Empty,
            string.IsNullOrEmpty(playlist.Snippet?.Description) switch
            {
                true => null,
                false => playlist.Snippet!.Description,
            },
            string.Equals(
                playlist.Status?.PrivacyStatus,
                "public",
                StringComparison.OrdinalIgnoreCase
            ),
            playlist.ContentDetails?.ItemCount ?? 0,
            BestThumbnailUrl(playlist.Snippet?.Thumbnails),
            ProviderName
        );

    // ─── HTTP ────────────────────────────────────────────────────────────────

    private async Task<(
        Dictionary<string, YouTubeVideo> ById,
        MusicProviderFailureReason Failure
    )> FetchVideosByIdAsync(
        IReadOnlyList<string> orderedIds,
        string apiKey,
        CancellationToken cancellationToken
    )
    {
        string videosUrl =
            $"{YouTubeApiBase}/videos?part=snippet,contentDetails,status"
            + $"&id={string.Join(",", orderedIds)}"
            + $"&key={Uri.EscapeDataString(apiKey)}";

        (YouTubeVideoListResponse? response, MusicProviderFailureReason failure) =
            await GetJsonAsync<YouTubeVideoListResponse>(
                videosUrl,
                "videos.list",
                cancellationToken
            );

        Dictionary<string, YouTubeVideo> byId = new(StringComparer.Ordinal);
        foreach (YouTubeVideo video in response?.Items ?? [])
        {
            if (video.Id is not null)
                byId[video.Id] = video;
        }

        return (byId, failure);
    }

    /// <summary>GETs and deserializes a Data API response; any transport/HTTP failure degrades to
    /// <see cref="MusicProviderFailureReason.Unavailable"/> — the app-key search/resolve surface has no
    /// per-user auth, so a live HTTP failure here is always a provider outage/quota issue, never a "missing
    /// scope" the viewer could fix. The URL carries the app key, so only the operation name is logged —
    /// never the URL.</summary>
    private async Task<(T? Value, MusicProviderFailureReason Failure)> GetJsonAsync<T>(
        string url,
        string operation,
        CancellationToken cancellationToken
    )
        where T : class
    {
        try
        {
            HttpResponseMessage response = await _http.GetAsync(url, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                if (await IsQuotaExhaustedAsync(response, cancellationToken))
                {
                    _quota.CoolUntilQuotaReset();
                    _logger.LogWarning(
                        "YouTube Data API {Operation} refused: the daily quota is used up",
                        operation
                    );
                    return (null, MusicProviderFailureReason.QuotaExhausted);
                }

                _logger.LogWarning(
                    "YouTube Data API {Operation} failed: {Status}",
                    operation,
                    response.StatusCode
                );
                return (null, MusicProviderFailureReason.Unavailable);
            }

            T? body = await response.Content.ReadFromJsonAsync<T>(
                ProviderJson.Web,
                cancellationToken: cancellationToken
            );
            return (body, MusicProviderFailureReason.None);
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogError(ex, "YouTube Data API {Operation} threw", operation);
            return (null, MusicProviderFailureReason.Unavailable);
        }
    }

    /// <summary>A 403 whose error reason is <c>quotaExceeded</c> or <c>dailyLimitExceeded</c>; any other 403
    /// (a disabled API, a restricted key) stays an outage.</summary>
    private static async Task<bool> IsQuotaExhaustedAsync(
        HttpResponseMessage response,
        CancellationToken cancellationToken
    )
    {
        if (response.StatusCode != HttpStatusCode.Forbidden)
            return false;

        YouTubeErrorResponse? body = await response.Content.ReadFromJsonAsync<YouTubeErrorResponse>(
            ProviderJson.Web,
            cancellationToken: cancellationToken
        );
        return body?.Error?.Errors?.Any(error =>
                error.Reason is "quotaExceeded" or "dailyLimitExceeded"
            ) == true;
    }

    // ─── Mapping / gates ──────────────────────────────────────────────────────

    private static TrackInfo MapToTrackInfo(YouTubeVideo video)
    {
        string videoId = video.Id ?? string.Empty;
        return new()
        {
            TrackName = video.Snippet?.Title ?? string.Empty,
            Artist = video.Snippet?.ChannelTitle ?? string.Empty,
            Album = string.Empty, // YouTube has no album concept.
            TrackUri = WatchUrl(videoId),
            AlbumArtUrl = BestThumbnailUrl(video.Snippet?.Thumbnails),
            DurationMs = ParseDurationMs(video.ContentDetails?.Duration),
            Provider = ProviderName,
            ProviderTrackId = videoId,
            IsExplicit = false, // The Data API exposes no explicit-lyrics flag; age is the YouTube gate.
            IsAgeRestricted = IsAgeRestricted(video),
            IsEmbeddable = IsEmbeddable(video),
            IsMusicCategory = YouTubeMusicCategory.IsMusic(
                video.Snippet?.CategoryId,
                video.Snippet?.ChannelTitle
            ),
        };
    }

    private static bool IsEmbeddable(YouTubeVideo video) => video.Status?.Embeddable ?? false;

    private static bool IsAgeRestricted(YouTubeVideo video) =>
        string.Equals(
            video.ContentDetails?.ContentRating?.YtRating,
            "ytAgeRestricted",
            StringComparison.OrdinalIgnoreCase
        );

    /// <summary>
    /// <c>contentDetails.regionRestriction.allowed</c> present but empty: the video plays in no country at
    /// all. A partial block (a non-empty <c>allowed</c>, or a <c>blocked</c> list) can only be judged against
    /// the streamer's country, which no channel setting records yet — so it is not refused here.
    /// </summary>
    private static bool IsPlayableNowhere(YouTubeVideo video) =>
        video.ContentDetails?.RegionRestriction?.Allowed is { Count: 0 };

    /// <summary>A normal video-on-demand item — <c>liveBroadcastContent</c> is "none" (or absent);
    /// "live"/"upcoming" are broadcasts, not requestable tracks.</summary>
    private static bool IsOnDemand(YouTubeSnippet? snippet) =>
        snippet?.LiveBroadcastContent is null
        || string.Equals(snippet.LiveBroadcastContent, "none", StringComparison.OrdinalIgnoreCase);

    internal static string WatchUrl(string videoId) => $"https://www.youtube.com/watch?v={videoId}";

    private static string? BestThumbnailUrl(YouTubeThumbnails? thumbnails) =>
        thumbnails?.High?.Url ?? thumbnails?.Medium?.Url ?? thumbnails?.Default?.Url;

    /// <summary>ISO-8601 duration (e.g. <c>PT4M13S</c>) → milliseconds; empty/unparseable ⇒ 0.</summary>
    private static int ParseDurationMs(string? iso8601Duration)
    {
        if (string.IsNullOrWhiteSpace(iso8601Duration))
            return 0;

        try
        {
            TimeSpan duration = System.Xml.XmlConvert.ToTimeSpan(iso8601Duration);
            return (int)duration.TotalMilliseconds;
        }
        catch (FormatException)
        {
            return 0;
        }
    }

    private static string? ExtractVideoId(string uriOrId) => YouTubeVideoId.Extract(uriOrId);

    private static readonly string[] NonVideoPathPrefixes =
    [
        "playlist",
        "channel",
        "c",
        "user",
        "@",
    ];

    /// <summary>
    /// Why a YouTube link carries no readable video id: a playlist or channel page is real content of the
    /// wrong kind; anything else on a YouTube host is a link we could not read. A link to another site (or
    /// plain text) is not this provider's to judge, so it stays <see cref="MusicProviderFailureReason.None"/>.
    /// </summary>
    private static MusicProviderFailureReason WhyNoVideoId(string uriOrId)
    {
        Uri? url = YouTubeUrl(ChatLinkText.Normalize(uriOrId));
        if (url is null)
            return MusicProviderFailureReason.None;

        string firstSegment = url.AbsolutePath.Trim('/').Split('/')[0];
        bool isNonVideoPage =
            !IsShortHost(url)
            && NonVideoPathPrefixes.Any(prefix =>
                (prefix == "@") switch
                {
                    true => firstSegment.StartsWith('@'),
                    false => string.Equals(
                        firstSegment,
                        prefix,
                        StringComparison.OrdinalIgnoreCase
                    ),
                }
            );
        return isNonVideoPage switch
        {
            true => MusicProviderFailureReason.UnsupportedContentType,
            false => MusicProviderFailureReason.UnreadableLink,
        };
    }

    private static Uri? YouTubeUrl(string value) => YouTubeVideoId.YouTubeUrl(value);

    private static bool IsShortHost(Uri url) => YouTubeVideoId.IsShortHost(url);

    private static bool IsVideoId(string value) => YouTubeVideoId.IsVideoId(value);

    // ─── YouTube Data API response models ─────────────────────────────────────

    private sealed class YouTubeErrorResponse
    {
        [JsonPropertyName("error")]
        public YouTubeErrorBody? Error { get; set; }
    }

    private sealed class YouTubeErrorBody
    {
        [JsonPropertyName("errors")]
        public List<YouTubeErrorItem>? Errors { get; set; }
    }

    private sealed class YouTubeErrorItem
    {
        [JsonPropertyName("reason")]
        public string? Reason { get; set; }
    }

    private sealed class YouTubeVideoListResponse
    {
        [JsonPropertyName("items")]
        public List<YouTubeVideo>? Items { get; set; }
    }

    private sealed class YouTubeVideo
    {
        [JsonPropertyName("id")]
        public string? Id { get; set; }

        [JsonPropertyName("snippet")]
        public YouTubeSnippet? Snippet { get; set; }

        [JsonPropertyName("contentDetails")]
        public YouTubeContentDetails? ContentDetails { get; set; }

        [JsonPropertyName("status")]
        public YouTubeStatus? Status { get; set; }
    }

    private sealed class YouTubeSnippet
    {
        [JsonPropertyName("title")]
        public string? Title { get; set; }

        [JsonPropertyName("channelTitle")]
        public string? ChannelTitle { get; set; }

        [JsonPropertyName("liveBroadcastContent")]
        public string? LiveBroadcastContent { get; set; }

        [JsonPropertyName("categoryId")]
        public string? CategoryId { get; set; }

        [JsonPropertyName("thumbnails")]
        public YouTubeThumbnails? Thumbnails { get; set; }
    }

    private sealed class YouTubeThumbnails
    {
        [JsonPropertyName("default")]
        public YouTubeThumbnail? Default { get; set; }

        [JsonPropertyName("medium")]
        public YouTubeThumbnail? Medium { get; set; }

        [JsonPropertyName("high")]
        public YouTubeThumbnail? High { get; set; }
    }

    private sealed class YouTubeThumbnail
    {
        [JsonPropertyName("url")]
        public string? Url { get; set; }
    }

    private sealed class YouTubeContentDetails
    {
        [JsonPropertyName("duration")]
        public string? Duration { get; set; }

        [JsonPropertyName("contentRating")]
        public YouTubeContentRating? ContentRating { get; set; }

        [JsonPropertyName("regionRestriction")]
        public YouTubeRegionRestriction? RegionRestriction { get; set; }
    }

    /// <summary>ISO 3166-1 alpha-2 country lists; YouTube sends <c>allowed</c> or <c>blocked</c>.
    /// <c>Blocked</c> is read but not yet judged: that needs the streamer's country.</summary>
    private sealed class YouTubeRegionRestriction
    {
        [JsonPropertyName("allowed")]
        public List<string>? Allowed { get; set; }

        [JsonPropertyName("blocked")]
        public List<string>? Blocked { get; set; }
    }

    private sealed class YouTubeContentRating
    {
        [JsonPropertyName("ytRating")]
        public string? YtRating { get; set; }
    }

    private sealed class YouTubeStatus
    {
        [JsonPropertyName("embeddable")]
        public bool Embeddable { get; set; }
    }

    // ─── Manage response models ───────────────────────────────────────────────

    private sealed class YouTubePlaylistListResponse
    {
        [JsonPropertyName("items")]
        public List<YouTubePlaylist>? Items { get; set; }
    }

    private sealed class YouTubePlaylist
    {
        [JsonPropertyName("id")]
        public string? Id { get; set; }

        [JsonPropertyName("snippet")]
        public YouTubePlaylistSnippet? Snippet { get; set; }

        [JsonPropertyName("status")]
        public YouTubePlaylistStatus? Status { get; set; }

        [JsonPropertyName("contentDetails")]
        public YouTubePlaylistContentDetails? ContentDetails { get; set; }
    }

    private sealed class YouTubePlaylistSnippet
    {
        [JsonPropertyName("title")]
        public string? Title { get; set; }

        [JsonPropertyName("description")]
        public string? Description { get; set; }

        [JsonPropertyName("thumbnails")]
        public YouTubeThumbnails? Thumbnails { get; set; }
    }

    private sealed class YouTubePlaylistStatus
    {
        [JsonPropertyName("privacyStatus")]
        public string? PrivacyStatus { get; set; }
    }

    private sealed class YouTubePlaylistContentDetails
    {
        [JsonPropertyName("itemCount")]
        public int ItemCount { get; set; }
    }

    private sealed class YouTubePlaylistItemListResponse
    {
        [JsonPropertyName("items")]
        public List<YouTubePlaylistItem>? Items { get; set; }

        [JsonPropertyName("nextPageToken")]
        public string? NextPageToken { get; set; }
    }

    private sealed class YouTubePlaylistItem
    {
        [JsonPropertyName("id")]
        public string? Id { get; set; }

        [JsonPropertyName("contentDetails")]
        public YouTubePlaylistItemContentDetails? ContentDetails { get; set; }
    }

    private sealed class YouTubePlaylistItemContentDetails
    {
        [JsonPropertyName("videoId")]
        public string? VideoId { get; set; }
    }

    private sealed class YouTubeSubscriptionListResponse
    {
        [JsonPropertyName("items")]
        public List<YouTubeSubscription>? Items { get; set; }
    }

    private sealed class YouTubeSubscription
    {
        [JsonPropertyName("id")]
        public string? Id { get; set; }

        [JsonPropertyName("snippet")]
        public YouTubeSubscriptionSnippet? Snippet { get; set; }
    }

    private sealed class YouTubeSubscriptionSnippet
    {
        [JsonPropertyName("title")]
        public string? Title { get; set; }

        [JsonPropertyName("thumbnails")]
        public YouTubeThumbnails? Thumbnails { get; set; }

        [JsonPropertyName("resourceId")]
        public YouTubeResourceId? ResourceId { get; set; }
    }

    private sealed class YouTubeResourceId
    {
        [JsonPropertyName("channelId")]
        public string? ChannelId { get; set; }
    }

    private sealed class YouTubeRatingListResponse
    {
        [JsonPropertyName("items")]
        public List<YouTubeRating>? Items { get; set; }
    }

    private sealed class YouTubeRating
    {
        [JsonPropertyName("videoId")]
        public string? VideoId { get; set; }

        [JsonPropertyName("rating")]
        public string? Rating { get; set; }
    }
}
