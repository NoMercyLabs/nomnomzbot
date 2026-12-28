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

using System.Text.Json.Serialization;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Music.Dtos;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Music.Events;
using NomNomzBot.Domain.Music.Interfaces;
using NomNomzBot.Domain.Music.ValueObjects;

namespace NomNomzBot.Application.Music.Services;

/// <summary>
/// Abstraction over music playback services (Spotify, YouTube, etc.).
/// Manages search, playback control, and the request queue per channel.
/// </summary>
public interface IMusicService
{
    /// <summary>Search for tracks by query string.</summary>
    Task<IReadOnlyList<MusicTrack>> SearchAsync(
        string broadcasterId,
        string query,
        int maxResults = 5,
        CancellationToken cancellationToken = default
    );

    /// <summary>Start or resume playback. Fails <c>CAPABILITY_UNSUPPORTED</c> / <c>PREMIUM_REQUIRED</c> (music-sr.md §3.1).</summary>
    Task<Result> PlayAsync(string broadcasterId, CancellationToken cancellationToken = default);

    /// <summary>Pause playback. Fails <c>CAPABILITY_UNSUPPORTED</c> / <c>PREMIUM_REQUIRED</c>.</summary>
    Task<Result> PauseAsync(string broadcasterId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Skip to the next track in the queue and raise <c>SongSkippedEvent</c> for the track that was playing.
    /// <paramref name="skippedByUserId"/> is the person who asked: the platform user id from chat or a pipeline (resolved to the internal id before the event),
    /// the internal user id from the dashboard. <paramref name="skippedByPlatform"/> names the provider that platform id
    /// belongs to (<c>AuthEnums.Platform</c>); <c>null</c> means Twitch, and is ignored for an internal id.
    /// Fails <c>CAPABILITY_UNSUPPORTED</c> / <c>PREMIUM_REQUIRED</c>.
    /// </summary>
    Task<Result> SkipAsync(
        string broadcasterId,
        string skippedByUserId,
        string? skippedByPlatform = null,
        CancellationToken cancellationToken = default
    );

    /// <summary>Provider previous-track. Gated on <c>Previous</c>; fails <c>CAPABILITY_UNSUPPORTED</c> / <c>PREMIUM_REQUIRED</c>.</summary>
    Task<Result> PreviousAsync(string broadcasterId, CancellationToken cancellationToken = default);

    /// <summary>
    /// The top of the channel's song-request queue in the exact shape the <c>sr_queue</c> overlay widget renders,
    /// first-up first. Empty when nothing is queued. One builder for the live queue-changed event and the
    /// widget's join seed.
    /// </summary>
    IReadOnlyList<SongRequestQueueSnapshotItem> SnapshotQueue(string broadcasterId);

    /// <summary>Get the current playback queue for a channel.</summary>
    Task<MusicQueue> GetQueueAsync(
        string broadcasterId,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// Admit a track into the song-request queue — THE admission path every SR flow (command, reward
    /// pipeline, public SR page, script) goes through. Fails <c>VALIDATION_FAILED</c> on a bad channel
    /// id, <c>SERVICE_UNAVAILABLE</c> when no provider is active, and <c>TRACK_BLOCKED</c> when the
    /// resolved track is on the channel's blocklist — refused before it ever reaches the fair queue.
    /// </summary>
    Task<Result> AddToQueueAsync(
        string broadcasterId,
        string trackUri,
        string? requestedBy = null,
        CancellationToken cancellationToken = default,
        string? requesterUserId = null
    );

    /// <summary>
    /// The single !sr / song-request entry point: resolves <paramref name="query"/> — a provider track
    /// link/URI/id OR a free-text search phrase — to one track and admits it into the queue. Tries an
    /// authoritative link/id resolve first, so a pasted Spotify/YouTube link lands the exact track instead
    /// of being run through text search (where it would find nothing); falls back to the provider's search
    /// when the input isn't a resolvable link. Enforces the channel's <c>MusicConfig</c> gate first:
    /// <c>SR_DISABLED</c> when <c>IsEnabled</c> is off. Who may request is the per-source
    /// rule (<c>music:request:spotify</c>, <c>music:request:youtube</c>) checked against
    /// <paramref name="requesterRoleLevel"/>; a null level counts as Everyone. Fails <c>NOT_FOUND</c> when nothing resolves, plus every
    /// <see cref="AddToQueueAsync"/> failure mode (<c>SERVICE_UNAVAILABLE</c>, <c>TRACK_BLOCKED</c>,
    /// <c>VALIDATION_FAILED</c>). On success, returns the resolved track for the caller's confirmation message.
    /// </summary>
    Task<Result<MusicTrack>> RequestTrackAsync(
        string broadcasterId,
        string query,
        string? requestedBy = null,
        int? requesterRoleLevel = null,
        CancellationToken cancellationToken = default,
        // The requester's PLATFORM id (Twitch chatter_user_id). Distinct from requestedBy, which is a
        // display name used as the fair-queue owner key: only a stable id can carry a viewer's request
        // history, since a display name changes underneath it. Null for dashboard/script callers, which
        // have no viewer behind them and so write no history.
        string? requesterUserId = null,
        string requesterPlatform = AuthEnums.Platform.Twitch
    );

    /// <summary>
    /// Admits the request a limit (track length, queue size, per-viewer cap) refused for
    /// <paramref name="requestedBy"/> within the last 15 minutes, skipping only that limit. The blocklist and
    /// the duplicate gate still apply. Fails <c>NO_PENDING_REQUEST</c> when none is held or it expired. The
    /// caller (a moderator's or the broadcaster's <c>!permit</c>) has already been authorized.
    /// </summary>
    Task<Result<MusicTrack>> AdmitPermittedRequestAsync(
        string broadcasterId,
        string requestedBy,
        CancellationToken cancellationToken = default
    );

    /// <summary>Set the playback volume (0-100). Gated on <c>Volume</c>; fails <c>VALIDATION_FAILED</c> out of range,
    /// <c>CAPABILITY_UNSUPPORTED</c> / <c>PREMIUM_REQUIRED</c> per music-sr.md §3.1.</summary>
    Task<Result> SetVolumeAsync(
        string broadcasterId,
        int volume,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// Get the currently playing track, if any. <paramref name="isBackgroundPoll"/> — see
    /// <see cref="NomNomzBot.Domain.Music.Interfaces.IMusicProvider.GetCurrentTrackAsync"/> — is set only by
    /// <c>MusicStatePollingService</c>'s own background freshness poll; every other caller leaves it false.
    /// </summary>
    Task<NowPlaying?> GetNowPlayingAsync(
        string broadcasterId,
        CancellationToken cancellationToken = default,
        bool isBackgroundPoll = false
    );

    /// <summary>
    /// Plays <paramref name="trackUri"/> immediately, WITHOUT touching the song-request fair queue and
    /// without replacing whatever playback context (playlist/album) the provider currently has loaded:
    /// pushes the track onto the provider's own live queue (the same primitive
    /// <see cref="AddToQueueAsync"/>'s admission path pushes to the provider) then immediately
    /// <see cref="SkipAsync">skips</see> to it — the provider's context keeps playing from wherever it
    /// left off once this track (or whatever plays after it) ends, instead of being replaced outright.
    /// The generic "play one track now" pipeline primitive (go-live intro, raid start, any other
    /// automation) — reusable anywhere a pipeline needs to interrupt playback for exactly one track.
    /// Fails <c>VALIDATION_FAILED</c> on a blank track, <c>SERVICE_UNAVAILABLE</c> with no active
    /// provider, <c>CAPABILITY_UNSUPPORTED</c> / <c>PREMIUM_REQUIRED</c> per music-sr.md §3.1.
    /// </summary>
    Task<Result> PlayTrackOnceAsync(
        string broadcasterId,
        string trackUri,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// A fast, possibly-a-few-seconds-stale read of whether the channel is currently playing, backed by
    /// the same warm cache <see cref="GetNowPlayingAsync"/> keeps fresh on every real read (poller
    /// cadence for an actively streaming channel). Null when there is no fresh enough cached reading —
    /// the caller should fall back to a real <see cref="GetNowPlayingAsync"/> call. Exists for a toggle
    /// (music_play_pause) that only needs to know WHICH command to send next, not a fully authoritative
    /// snapshot, so it can skip a redundant live provider round trip on every press.
    /// </summary>
    Task<bool?> TryGetCachedIsPlayingAsync(
        string broadcasterId,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// The provider key (<c>spotify</c>, <c>youtube</c>, …) of the channel's active music provider,
    /// resolved exactly as every playback member resolves it; null when none is connected.
    /// </summary>
    Task<string?> GetActiveProviderKeyAsync(
        string broadcasterId,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// S003 — the channel's active music provider's live-observed auth state: <c>"needs_reauth"</c> (a
    /// call came back 401 — the token is dead), <c>"forbidden"</c> (a call came back 403 for a reason
    /// other than premium — the grant lacks permission), or null when the connection is healthy (or
    /// nothing has been observed yet, or no provider is connected). Feeds both the integrations status
    /// surface and the Music page, so a broken connection stops looking silently "connected".
    /// </summary>
    Task<string?> GetActiveProviderAuthStatusAsync(
        string broadcasterId,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// Removes every queued request made by <paramref name="requestedBy"/> (case-insensitive display name),
    /// one by one through the same path as <see cref="RemoveFromQueueAsync"/> so refunds, provider
    /// retraction and the queue-changed push all apply. The playing track is not part of the queue and is
    /// never touched. The songs stay together for an undo (<see cref="ISongRequestQueueEditor.RestoreNewestAsync"/>).
    /// Two people on two platforms can carry one name: with <paramref name="askedOnPlatform"/> only the
    /// requests of that name from that platform go, or every request of the name when that platform has none.
    /// Returns the number removed.
    /// </summary>
    Task<int> RemoveAllFromRequesterAsync(
        string broadcasterId,
        string requestedBy,
        CancellationToken cancellationToken = default,
        string? askedOnPlatform = null
    );

    /// <summary>
    /// Removes every waiting request of one person in this channel, the same way as
    /// <see cref="RemoveAllFromRequesterAsync"/>. Returns the number removed.
    /// </summary>
    Task<int> RemoveRequestsOfAsync(
        string broadcasterId,
        SongRequester requester,
        CancellationToken cancellationToken = default
    );

    /// <summary>The stored person behind an account of a platform; null when the bot does not know them.</summary>
    Task<Guid?> FindRequesterAsync(
        string platform,
        string platformUserId,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// Removes every waiting request of one person in every channel, with the same refund, provider retraction
    /// and queue-changed push as <see cref="RemoveFromQueueAsync"/>. Matches on our own person id, never on a
    /// name. A request that plays right now leaves the queue but plays to its end, so it is not refunded.
    /// Returns the number removed.
    /// </summary>
    Task<int> RemoveAllFromPersonAsync(
        Guid personId,
        CancellationToken cancellationToken = default
    );

    /// <summary>Remove a specific item from the queue by its zero-based position.</summary>
    Task<bool> RemoveFromQueueAsync(
        string broadcasterId,
        int position,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// Removes the request at <paramref name="position"/> and reads the provider's LIVE queue: when the
    /// provider still lists the track (it has no remove call), the track is armed to be skipped as it starts.
    /// Songs the streamer queued by hand are never touched.
    /// </summary>
    Task<RequestRetraction> RetractRequestAsync(
        string broadcasterId,
        int position,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// Moves the queued item at <paramref name="position"/> to the front of the queue — a moderator's
    /// "play this one next" dashboard action. Returns false when there is no queue for the channel or
    /// <paramref name="position"/> is out of range.
    /// </summary>
    Task<bool> PromoteToTopAsync(
        string broadcasterId,
        int position,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// Places the queued item at <paramref name="fromPosition"/> exactly at <paramref name="toPosition"/>
    /// — a moderator's drag-and-drop reorder. Fails <c>NOT_FOUND</c> when there is no item at
    /// <paramref name="fromPosition"/> and <c>VALIDATION_FAILED</c> when <paramref name="toPosition"/>
    /// is outside the queue. Same position succeeds as a no-op.
    /// </summary>
    Task<Result> MoveAsync(
        string broadcasterId,
        int fromPosition,
        int toPosition,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// Bans the queued (or historical) track at <paramref name="position"/> from future song requests —
    /// the dashboard counterpart to <c>!bansong</c> (which only bans whatever is currently playing).
    /// Reuses <see cref="IBlockedTrackService.BlockAsync"/> so the block is enforced by the same
    /// admission gate, then removes the now-blocked entry from the live queue. Fails <c>NOT_FOUND</c>
    /// when <paramref name="position"/> is out of range.
    /// </summary>
    Task<Result<BlockedTrackDto>> BanQueuedTrackAsync(
        string broadcasterId,
        int position,
        string? blockedByUserId = null,
        string? reason = null,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// The one track a pasted link (or a provider URI) points at. Nothing is searched, so a text that is no
    /// track link fails with <c>NOT_FOUND</c> instead of naming another song.
    /// </summary>
    Task<Result<MusicTrack>> FindTrackByLinkAsync(
        string broadcasterId,
        string link,
        CancellationToken cancellationToken = default
    );

    // ── Extended remote controls (provider-dependent) ──────────────────────────

    /// <summary>Seek to <paramref name="positionMs"/> in the current track. Fails <c>VALIDATION_FAILED</c> when negative,
    /// <c>CAPABILITY_UNSUPPORTED</c> / <c>PREMIUM_REQUIRED</c> otherwise (music-sr.md §3.1).</summary>
    Task<Result> SeekAsync(
        string broadcasterId,
        int positionMs,
        CancellationToken cancellationToken = default
    );

    /// <summary>Enable or disable shuffle. Fails <c>CAPABILITY_UNSUPPORTED</c> / <c>PREMIUM_REQUIRED</c>.</summary>
    Task<Result> SetShuffleAsync(
        string broadcasterId,
        bool enabled,
        CancellationToken cancellationToken = default
    );

    /// <summary>Set repeat mode: <c>off</c>, <c>track</c>, or <c>context</c>. Fails <c>VALIDATION_FAILED</c> on an
    /// unknown mode, <c>CAPABILITY_UNSUPPORTED</c> / <c>PREMIUM_REQUIRED</c> otherwise.</summary>
    Task<Result> SetRepeatAsync(
        string broadcasterId,
        string mode,
        CancellationToken cancellationToken = default
    );

    /// <summary>Transfer playback to another device. Fails <c>CAPABILITY_UNSUPPORTED</c> / <c>PREMIUM_REQUIRED</c>.</summary>
    Task<Result> TransferPlaybackAsync(
        string broadcasterId,
        string deviceId,
        bool play = false,
        CancellationToken cancellationToken = default
    );

    /// <summary>Return available playback devices. Empty when unsupported.</summary>
    Task<IReadOnlyList<MusicDeviceDto>> GetDevicesAsync(
        string broadcasterId,
        CancellationToken cancellationToken = default
    );

    /// <summary>Return the user's playlists. Empty when unsupported.</summary>
    Task<IReadOnlyList<MusicPlaylistDto>> GetPlaylistsAsync(
        string broadcasterId,
        int offset = 0,
        int limit = 20,
        CancellationToken cancellationToken = default
    );

    /// <summary>Start playback of a playlist/context URI. Returns false when unsupported.</summary>
    Task<bool> PlayContextAsync(
        string broadcasterId,
        string contextUri,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// A short-lived scoped access token an in-browser SDK player (the OBS playback widget's Spotify Web
    /// Playback SDK) can hold directly, so it can become the active Connect device and stream real audio.
    /// Fails <c>CAPABILITY_UNSUPPORTED</c> when the active provider doesn't declare
    /// <see cref="MusicProviderCapabilities.EmbeddedPlayback"/>, and <c>MISSING_SCOPE</c> when the channel's
    /// connection hasn't granted the streaming scope yet (a pre-feature Spotify connection, or provider
    /// declines).
    /// </summary>
    Task<Result<string>> GetEmbeddedPlaybackTokenAsync(
        string broadcasterId,
        CancellationToken cancellationToken = default
    );
}

public sealed record MusicDeviceDto(
    string Id,
    string Name,
    string Type,
    bool IsActive,
    int VolumePercent
);

/// <summary>
/// A playlist of the channel's active music provider. <paramref name="Provider"/> is the provider key
/// (<c>spotify</c> or <c>youtube</c>) the list came from, so a client that saves the playlist stores it
/// under the provider that really owns it instead of guessing.
/// </summary>
public sealed record MusicPlaylistDto(
    string Id,
    string Name,
    string Uri,
    int TrackCount,
    string? ImageUrl,
    string Provider
);

/// <summary>A music track from a search result.</summary>
public sealed record MusicTrack(
    string Uri,
    string Name,
    string Artist,
    string? Album,
    string? ImageUrl,
    int DurationMs,
    string Provider
);

/// <summary>Current playback state for a channel. <paramref name="TrackUri"/> is the provider URI/id
/// of the playing track — what <c>song_ban</c> blocks and <c>playlist_add</c> saves.</summary>
public sealed record NowPlaying(
    string? TrackName,
    string? Artist,
    string? Album,
    string? ImageUrl,
    int DurationMs,
    int ProgressMs,
    bool IsPlaying,
    int Volume,
    string? RequestedBy,
    string Provider,
    string? TrackUri = null,
    bool ShuffleEnabled = false,
    MusicRepeatMode RepeatMode = MusicRepeatMode.Off,
    string? ArtistId = null,
    bool CanSetShuffle = true,
    bool CanSetRepeat = true,
    bool CanSkipNext = true,
    bool CanSkipPrevious = true,
    bool CanSeek = true,
    bool CanPause = true,
    bool CanResume = true,
    string? DeviceId = null,
    string? DeviceName = null,
    // Who asked for it, for our own checks only: no page or overlay may get a person's id.
    [property: JsonIgnore] Guid? RequesterUserId = null
);

/// <summary>The full playback queue including the current track.</summary>
public sealed record MusicQueue(NowPlaying? CurrentTrack, IReadOnlyList<MusicQueueItem> Queue);

/// <summary>An item in the music playback queue. <paramref name="Cost"/> is 0 for a free request.</summary>
public sealed record MusicQueueItem(
    string TrackName,
    string Artist,
    string? ImageUrl,
    int DurationMs,
    string? RequestedBy,
    int Cost = 0,
    // The short speakable handle for this request (e.g. "K7QM") — what a viewer types to name it in
    // !wrongsong. Empty for a request queued before codes existed.
    string Code = "",
    // True for the one request already handed to the provider's own queue. Removing it cannot stop the
    // provider playing it; it is skipped when it starts instead.
    bool InFlight = false,
    // True for a YouTube request while no Music Player page is open in OBS: it waits for that page.
    bool WaitsForMusicPlayer = false,
    // The rest of the track, so a caller never has to look it up again. Empty or null when unknown.
    string TrackUri = "",
    string? Album = null,
    string Provider = "",
    // The number viewers see for this entry (1 plays next), the same one the live queue event carries.
    int Number = 0,
    // Who asked for it, for our own checks only: the queue address of the overlay sends this record as it is.
    [property: JsonIgnore] Guid? RequesterUserId = null
)
{
    /// <summary>The key of this request in the queue and in its pending history row.</summary>
    public string RequestId() => PlaybackItem.RowId(Code, TrackUri, RequestedBy);
}
