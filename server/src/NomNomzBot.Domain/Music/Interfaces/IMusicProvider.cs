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

namespace NomNomzBot.Domain.Music.Interfaces;

/// <summary>
/// Why <see cref="IMusicProvider.SearchAsync"/> / <see cref="IMusicProvider.ResolveTrackAsync"/> did not
/// (or could not be trusted to) return real hits — Domain-safe (no dependency on Application's typed
/// Result), so the Application layer can turn a real cause into an honest, actionable chat/API message
/// instead of the provider collapsing every non-hit into a bare empty/null that reads as "not found".
/// </summary>
public enum MusicProviderFailureReason
{
    /// <summary>The search/resolve genuinely ran; the returned hits (possibly none) are authoritative.</summary>
    None,

    /// <summary>No usable credential for this channel — never connected, the connection was revoked, or
    /// the token is dead/missing the required scope. The search never reached the provider.</summary>
    NotConnected,

    /// <summary>The operator has not set up the app-level credential this provider searches with (for
    /// YouTube, <c>YouTube:ApiKey</c>). Reconnecting the streamer's account cannot fix it, so it is never
    /// reported as <see cref="NotConnected"/>.</summary>
    NotConfigured,

    /// <summary>The provider was reached but errored or timed out — a transient outage, not an answer
    /// about whether the track exists.</summary>
    Unavailable,

    /// <summary>The provider refused the call with a 429, or the channel is still inside the cooldown an
    /// earlier 429 started (<see cref="TryGetCoolingUntil"/>), so the call was never sent. Distinct from
    /// <see cref="Unavailable"/>: the service is up, this channel is over its budget, and the requester
    /// can be told how long to wait.</summary>
    RateLimited,

    /// <summary>The pasted link is a real, recognized provider link — but to a playlist, album, episode,
    /// show, or artist, not a single track. Song requests only ever admit one track at a time, so this is
    /// never "not found" (the content genuinely exists) and never a provider outage — it needs its own
    /// honest wording telling the requester to paste a track link instead.</summary>
    UnsupportedContentType,

    /// <summary>The track exists, but the provider will not play it in the streamer's country. The provider
    /// still accepts it into its own queue and then skips it silently, so it must be refused up front.</summary>
    NotPlayableInRegion,

    /// <summary>The query is a link this provider does not own and no title could be read from it, so it
    /// was never searched as text (a URL string searched by name finds an unrelated song).</summary>
    UnsupportedLink,

    /// <summary>The link points at a live stream or a scheduled premiere: real content, but no fixed-length
    /// track a song queue can play. Never "not found", and never searched as text.</summary>
    LiveBroadcast,

    /// <summary>The link parsed to a real id shape, but the provider has nothing public behind it — the
    /// video was deleted or is private. One answer covers both: telling them apart costs another call.</summary>
    TrackMissing,

    /// <summary>The text is a link to this provider's own site, but no track id could be read from it. It is never searched as text: a URL searched by name finds an unrelated song.</summary>
    UnreadableLink,

    /// <summary>The track is on demand, but the provider reports no readable length (zero or malformed). It
    /// would pass the channel's length cap as "0 seconds", so it is refused rather than admitted unchecked.</summary>
    UnknownLength,

    /// <summary>The provider's daily request quota is used up (YouTube: <c>quotaExceeded</c>). Every call
    /// fails until it resets, so none is sent until then; <see cref="IMusicProvider.TryGetCoolingUntil"/>
    /// says when. Distinct from <see cref="RateLimited"/>: the wait is hours, not minutes.</summary>
    QuotaExhausted,

    /// <summary>The link is a real, playable video, but not a music video: the provider files it outside its
    /// music category (YouTube: category "Music", id 10, or a "- Topic" artist channel). A provider only tags
    /// the track (<see cref="TrackInfo.IsMusicCategory"/>); <c>MusicService</c> raises this when the channel's
    /// <c>YouTubeMusicCategoryOnly</c> setting is on, so the request is refused and never searched as text.</summary>
    NotMusic,
}

/// <summary>
/// What a music provider can do (music-sr.md §3.5). Routing and per-operation gates check these
/// flags — never provider names. A member whose required flag is absent fails with the
/// <c>CAPABILITY_UNSUPPORTED</c> result code at the consumer, and the provider member is never called.
/// </summary>
[Flags]
public enum MusicProviderCapabilities
{
    None = 0,

    /// <summary>Can resolve a query → tracks.</summary>
    Search = 1 << 0,

    /// <summary>Has a provider-side queue to push to.</summary>
    Queue = 1 << 1,

    /// <summary>Play/Pause transport control.</summary>
    PlaybackControl = 1 << 2,

    /// <summary>SetVolume on the provider's player.</summary>
    Volume = 1 << 3,

    /// <summary>Skip the current track.</summary>
    Skip = 1 << 4,

    /// <summary>Seek within the current track.</summary>
    Seek = 1 << 5,

    /// <summary>Can report the currently-playing track.</summary>
    NowPlaying = 1 << 6,

    /// <summary>May be routed viewer song requests by the SR pipeline.</summary>
    AcceptsSongRequests = 1 << 7,

    /// <summary>Previous-track on the provider's player.</summary>
    Previous = 1 << 8,

    /// <summary>Toggle shuffle on the provider's player.</summary>
    Shuffle = 1 << 9,

    /// <summary>Set repeat mode (off|track|context).</summary>
    Repeat = 1 << 10,

    /// <summary>Move active playback to another of the user's devices.</summary>
    TransferDevice = 1 << 11,

    /// <summary>Save/remove saved tracks, follow/unfollow, ratings.</summary>
    Library = 1 << 12,

    /// <summary>Create/read/update playlists + add/remove tracks.</summary>
    Playlists = 1 << 13,

    /// <summary>Follow/unfollow channels (YouTube subscriptions).</summary>
    Subscriptions = 1 << 14,

    /// <summary>Can mint a short-lived playback access token for an in-browser SDK player (Spotify Web
    /// Playback SDK) to become the active Connect device and stream real audio.</summary>
    EmbeddedPlayback = 1 << 15,
}

/// <summary>Provider repeat mode. <c>Context</c> = playlist/album (Spotify "context").</summary>
public enum MusicRepeatMode
{
    Off,
    Track,
    Context,
}

/// <summary>One of the user's playback devices on the provider (music-sr.md §3.5).</summary>
public sealed record MusicDeviceInfo(
    string Id,
    string Name,
    string Type,
    bool IsActive,
    int? VolumePercent
);

/// <summary>
/// The unified playback/queue seam for music providers (Spotify, YouTube, …) — music-sr.md §3.5.
/// <c>Guid broadcasterId</c> is the tenant key on every member. Capability-gated: consumers check
/// <see cref="Capabilities"/> before calling a gated member; providers never gate internally.
/// </summary>
public interface IMusicProvider
{
    /// <summary>Registry key ("spotify" | "youtube" | …) — selection key for provider priority.</summary>
    string Provider { get; }

    /// <summary>What this provider supports; gates routing instead of name checks.</summary>
    MusicProviderCapabilities Capabilities { get; }

    /// <summary>
    /// True when this provider can serve a channel that never connected it — YouTube search and the overlay
    /// queue ride the app-level Data API key, with no per-channel login (music-sr.md AUTH STANCE). Default
    /// false: the channel needs its own connection to this provider.
    /// </summary>
    Task<bool> WorksWithoutConnectionAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(false);

    Task PlayAsync(Guid broadcasterId, CancellationToken cancellationToken = default);

    Task PauseAsync(Guid broadcasterId, CancellationToken cancellationToken = default);

    Task SkipAsync(Guid broadcasterId, CancellationToken cancellationToken = default);

    /// <summary>Provider previous-track. Requires <see cref="MusicProviderCapabilities.Previous"/>.</summary>
    Task PreviousAsync(Guid broadcasterId, CancellationToken cancellationToken = default);

    /// <summary>Sets the provider player volume (0–100). Requires <see cref="MusicProviderCapabilities.Volume"/>.</summary>
    Task SetVolumeAsync(
        Guid broadcasterId,
        int volumePercent,
        CancellationToken cancellationToken = default
    );

    /// <summary>Seeks within the current track. Requires <see cref="MusicProviderCapabilities.Seek"/>.</summary>
    Task SeekAsync(
        Guid broadcasterId,
        int positionSeconds,
        CancellationToken cancellationToken = default
    );

    /// <summary>Toggles provider shuffle. Requires <see cref="MusicProviderCapabilities.Shuffle"/>.</summary>
    Task SetShuffleAsync(
        Guid broadcasterId,
        bool enabled,
        CancellationToken cancellationToken = default
    );

    /// <summary>Sets provider repeat mode. Requires <see cref="MusicProviderCapabilities.Repeat"/>.</summary>
    Task SetRepeatAsync(
        Guid broadcasterId,
        MusicRepeatMode mode,
        CancellationToken cancellationToken = default
    );

    /// <summary>Lists the user's playback devices. Requires <see cref="MusicProviderCapabilities.TransferDevice"/>.</summary>
    Task<IReadOnlyList<MusicDeviceInfo>> GetDevicesAsync(
        Guid broadcasterId,
        CancellationToken cancellationToken = default
    );

    /// <summary>Moves active playback to another device. Requires <see cref="MusicProviderCapabilities.TransferDevice"/>.</summary>
    Task TransferPlaybackAsync(
        Guid broadcasterId,
        string deviceId,
        bool play,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// The current playback state. <paramref name="isBackgroundPoll"/> distinguishes the background
    /// freshness poller's own calls (<c>MusicStatePollingService</c>) from every interactive read (a
    /// dashboard load, a chat command, a mutation's own re-read) — a provider that partitions its own
    /// outbound rate-limit budget (music-rate-limiting.md) between background and interactive traffic reads
    /// it to pick the right partition, so a busy poller can never starve a real user action of budget.
    /// Providers that don't partition simply ignore it.
    /// </summary>
    Task<TrackInfo?> GetCurrentTrackAsync(
        Guid broadcasterId,
        CancellationToken cancellationToken = default,
        bool isBackgroundPoll = false
    );

    /// <summary>
    /// Text search. <see cref="MusicProviderFailureReason.None"/> means the search genuinely ran — the
    /// (possibly empty) <c>Tracks</c> list is authoritative, and an empty list means it matched nothing.
    /// Any other <see cref="MusicProviderFailureReason"/> means the search never meaningfully ran at all
    /// (not connected/missing scope/dead token, or the provider erroring/rate-limited) — callers must
    /// never render that as "no results" (music-sr.md: the bot must never report a provider outage as a
    /// song that doesn't exist). Domain carries no typed Result — the Application layer turns the reason
    /// into a user-facing message.
    /// </summary>
    Task<(IReadOnlyList<TrackInfo> Tracks, MusicProviderFailureReason Failure)> SearchAsync(
        Guid broadcasterId,
        string query,
        int maxResults = 5,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// Authoritative single-track metadata lookup (provider track id/uri → <see cref="TrackInfo"/>).
    /// <see cref="MusicProviderFailureReason.None"/> means the lookup genuinely ran — a null
    /// <c>Track</c> then means not a link, or the provider reports no such track. Any other
    /// <see cref="MusicProviderFailureReason"/> means the lookup never meaningfully ran; see
    /// <see cref="SearchAsync"/>.
    /// </summary>
    Task<(TrackInfo? Track, MusicProviderFailureReason Failure)> ResolveTrackAsync(
        Guid broadcasterId,
        string uriOrId,
        CancellationToken cancellationToken = default
    );

    /// <summary>True when the web link points at this provider's own catalogue, even if the track behind
    /// it no longer exists. A link no provider owns is never searched as text.</summary>
    bool OwnsLink(string link) => false;

    /// <summary>True when a queued track URI (what <see cref="AddToQueueAsync"/> takes) belongs to this
    /// provider, so a mixed song-request queue plays each item on its own engine.</summary>
    bool OwnsTrackUri(string trackUri) => OwnsLink(trackUri);

    /// <summary>Search queries that name one exact title by one exact artist, for a provider whose search
    /// can do that. A provider without such a search has none.</summary>
    IReadOnlyList<string> ExactSearchQueries(string title, string artist) => [];

    Task<bool> AddToQueueAsync(
        Guid broadcasterId,
        string trackUri,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// The tracks sitting in the provider's OWN player queue right now — not our fair queue's view of
    /// what it has pushed, the provider's live truth. Null means "cannot tell" — an unanswerable read (no
    /// token, no device, provider error), or a provider with no real external queue at all (YouTube plays
    /// through our own browser-source player; there is nothing provider-side to read back). Null is kept
    /// distinct from an empty list because the song-request queue acts on absence: a request missing from
    /// a queue the provider actually returned was removed by the streamer, while a failed read proves
    /// nothing and must never drop a viewer's request.
    /// </summary>
    Task<IReadOnlyList<TrackInfo>?> GetQueueAsync(
        Guid broadcasterId,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// True when <see cref="GetQueueAsync(Guid, CancellationToken)"/> also lists the upcoming tracks of the
    /// playing playlist or album, not only tracks a person queued. Such a queue cannot prove a request is a
    /// duplicate. Default false: the provider queue holds only queued tracks.
    /// </summary>
    bool QueueHoldsContextTracks => false;

    /// <summary>
    /// <see cref="GetQueueAsync(Guid, CancellationToken)"/> for the background poller, which reads the next
    /// track just before the playing one ends. <paramref name="isBackgroundPoll"/> picks the rate-limit
    /// partition, as on <see cref="GetCurrentTrackAsync"/>. A provider that does not partition its budget
    /// keeps the plain read.
    /// </summary>
    Task<IReadOnlyList<TrackInfo>?> GetQueueAsync(
        Guid broadcasterId,
        CancellationToken cancellationToken,
        bool isBackgroundPoll
    ) => GetQueueAsync(broadcasterId, cancellationToken);

    /// <summary>
    /// A short-lived (provider-native lifetime, e.g. Spotify's ~1h) scoped access token an in-browser SDK
    /// player can hold directly — never the refresh token. Requires
    /// <see cref="MusicProviderCapabilities.EmbeddedPlayback"/>; null on any failure (not connected, missing
    /// scope, unsupported) — matches <see cref="GetCurrentTrackAsync"/>'s nullable pattern rather than a
    /// typed Result, since Domain carries no error-result type. The caller (Application layer) is
    /// responsible for turning a null into a user-facing reason.
    /// </summary>
    Task<string?> GetEmbeddedPlaybackTokenAsync(
        Guid broadcasterId,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// True while this channel is cooling down after this provider rate-limited it (a 429 that survived
    /// every retry), with <paramref name="until"/> set to when polling may resume. Extends, rather than
    /// replaces, the existing null/"cannot tell" contract on members like <see cref="GetCurrentTrackAsync"/>:
    /// a background poller checks this BEFORE calling in, so a channel serving out a cooldown is skipped
    /// outright instead of drawing another call that would just be rejected again, and the poller never has
    /// to guess a 429 apart from a genuine "nothing playing" null. Default false/no-op for a provider that
    /// never rate-limits (or self-throttles some other way) — only a provider that tracks its own cooldowns
    /// (Spotify) needs to override this.
    /// </summary>
    bool TryGetCoolingUntil(Guid broadcasterId, out DateTimeOffset until)
    {
        until = default;
        return false;
    }
}

public class TrackInfo
{
    public required string TrackName { get; init; }
    public required string Artist { get; init; }
    public required string Album { get; init; }
    public required string TrackUri { get; init; }
    public string? AlbumArtUrl { get; init; }
    public int DurationMs { get; init; }
    public required string Provider { get; init; }

    /// <summary>The provider's own track id (Spotify track id, YouTube video id). Empty when unknown.</summary>
    public string ProviderTrackId { get; init; } = string.Empty;

    /// <summary>The primary artist's provider id (Spotify artist id, YouTube channel id). Null when unknown —
    /// e.g. a provider that only reports the artist name. Backs follow/unfollow-artist automation actions.</summary>
    public string? ArtistId { get; init; }

    /// <summary>Provider-flagged explicit content — enforces the <c>BlockExplicit</c> gate (music-sr.md §3.5).</summary>
    public bool IsExplicit { get; init; }

    /// <summary>Provider-flagged age restriction (YouTube) — enforces the <c>BlockAgeRestricted</c> gate.</summary>
    public bool IsAgeRestricted { get; init; }

    /// <summary>Whether the track can play in the embedded player (YouTube) — enforces the <c>EmbeddableOnly</c> gate.
    /// True unless a provider says otherwise: a track with no embed constraint (Spotify, a placeholder entry)
    /// must never be refused as "not embeddable".</summary>
    public bool IsEmbeddable { get; init; } = true;

    /// <summary>Whether a YouTube upload sits in the Music category or comes from a "- Topic" artist channel.
    /// True for every other provider and when YouTube names no category. The channel's
    /// <c>YouTubeMusicCategoryOnly</c> setting decides whether a false value is refused.</summary>
    public bool IsMusicCategory { get; init; } = true;

    // Only meaningful on a GetCurrentTrackAsync result (the provider's "currently playing" read) — a
    // SearchAsync hit is not "playing" anything, so it is left at the default (false / 0) there.
    public bool IsPlaying { get; init; }
    public int ProgressMs { get; init; }

    /// <summary>The active playback device's real volume (0-100), when the provider's "currently playing"
    /// read reports one. Null when unknown (no active device, or the provider doesn't report volume) — the
    /// caller decides the fallback, never guesses a number here.</summary>
    public int? VolumePercent { get; init; }

    /// <summary>The active playback device's provider id and display name, from the "currently playing" read.
    /// Null when unknown. The playback director compares the id across reports to notice that the owner moved
    /// Spotify to another device (music-playback-determinism.md row 28).</summary>
    public string? DeviceId { get; init; }

    public string? DeviceName { get; init; }

    /// <summary>
    /// The player's shuffle state, and its repeat mode — the two remote-control toggles the dashboard renders.
    /// Only meaningful on a <c>GetCurrentTrackAsync</c> result (the provider's live playback state); a search or
    /// resolve hit leaves them at the default (off), and providers without the Shuffle/Repeat capability never
    /// set them. The provider populates these so the UI shows the REAL state instead of guessing.
    /// </summary>
    public bool ShuffleEnabled { get; init; }
    public MusicRepeatMode RepeatMode { get; init; }

    /// <summary>
    /// Live per-action permissions from the provider's own playback state (Spotify's <c>actions.disallows</c>
    /// on <c>GET /me/player</c>) — e.g. an ad, a restricted market, or a non-Premium account can block shuffle,
    /// repeat, seeking, or skipping even though the provider generally supports those capabilities. All default
    /// to permitted (<c>true</c>); a provider that doesn't report per-action state (or a search/resolve hit)
    /// leaves every flag at its permissive default rather than guessing a restriction.
    /// </summary>
    public bool CanSetShuffle { get; init; } = true;
    public bool CanSetRepeat { get; init; } = true;
    public bool CanSkipNext { get; init; } = true;
    public bool CanSkipPrevious { get; init; } = true;
    public bool CanSeek { get; init; } = true;
    public bool CanPause { get; init; } = true;
    public bool CanResume { get; init; } = true;
}
