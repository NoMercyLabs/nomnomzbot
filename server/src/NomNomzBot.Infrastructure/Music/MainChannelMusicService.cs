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

using Microsoft.Extensions.DependencyInjection;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Music.Dtos;
using NomNomzBot.Application.Music.Services;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Music.Events;
using NomNomzBot.Infrastructure.Obs;
using NomNomzBot.Infrastructure.Platform;

namespace NomNomzBot.Infrastructure.Music;

/// <summary>
/// One queue and one player per streamer: every call from a linked Kick or YouTube channel goes to the music
/// of the main channel.
/// </summary>
public sealed class MainChannelMusicService(
    [FromKeyedServices(BroadcastPipelineGuard.Unguarded)] IMusicService inner,
    MainChannel mainChannel
) : IMusicService
{
    public Task<IReadOnlyList<MusicTrack>> SearchAsync(
        string broadcasterId,
        string query,
        int maxResults = 5,
        CancellationToken cancellationToken = default
    ) =>
        OnMain(
            broadcasterId,
            main => inner.SearchAsync(main, query, maxResults, cancellationToken),
            cancellationToken
        );

    public Task<Result> PlayAsync(
        string broadcasterId,
        CancellationToken cancellationToken = default
    ) => OnMain(broadcasterId, main => inner.PlayAsync(main, cancellationToken), cancellationToken);

    public Task<Result> PauseAsync(
        string broadcasterId,
        CancellationToken cancellationToken = default
    ) =>
        OnMain(broadcasterId, main => inner.PauseAsync(main, cancellationToken), cancellationToken);

    public Task<Result> SkipAsync(
        string broadcasterId,
        string skippedByUserId,
        string? skippedByPlatform = null,
        CancellationToken cancellationToken = default
    ) =>
        OnMain(
            broadcasterId,
            main => inner.SkipAsync(main, skippedByUserId, skippedByPlatform, cancellationToken),
            cancellationToken
        );

    public Task<Result> PreviousAsync(
        string broadcasterId,
        CancellationToken cancellationToken = default
    ) =>
        OnMain(
            broadcasterId,
            main => inner.PreviousAsync(main, cancellationToken),
            cancellationToken
        );

    public IReadOnlyList<SongRequestQueueSnapshotItem> SnapshotQueue(string broadcasterId) =>
        inner.SnapshotQueue(mainChannel.InMemory(broadcasterId));

    public Task<MusicQueue> GetQueueAsync(
        string broadcasterId,
        CancellationToken cancellationToken = default
    ) =>
        OnMain(
            broadcasterId,
            main => inner.GetQueueAsync(main, cancellationToken),
            cancellationToken
        );

    public Task<Result> AddToQueueAsync(
        string broadcasterId,
        string trackUri,
        string? requestedBy = null,
        CancellationToken cancellationToken = default,
        string? requesterUserId = null
    ) =>
        OnMain(
            broadcasterId,
            main =>
                inner.AddToQueueAsync(
                    main,
                    trackUri,
                    requestedBy,
                    cancellationToken,
                    requesterUserId
                ),
            cancellationToken
        );

    public Task<Result<MusicTrack>> RequestTrackAsync(
        string broadcasterId,
        string query,
        string? requestedBy = null,
        int? requesterRoleLevel = null,
        CancellationToken cancellationToken = default,
        string? requesterUserId = null,
        string requesterPlatform = AuthEnums.Platform.Twitch
    ) =>
        OnMain(
            broadcasterId,
            main =>
                inner.RequestTrackAsync(
                    main,
                    query,
                    requestedBy,
                    requesterRoleLevel,
                    cancellationToken,
                    requesterUserId,
                    requesterPlatform
                ),
            cancellationToken
        );

    public Task<Result<MusicTrack>> AdmitPermittedRequestAsync(
        string broadcasterId,
        string requestedBy,
        CancellationToken cancellationToken = default
    ) =>
        OnMain(
            broadcasterId,
            main => inner.AdmitPermittedRequestAsync(main, requestedBy, cancellationToken),
            cancellationToken
        );

    public Task<Result> SetVolumeAsync(
        string broadcasterId,
        int volume,
        CancellationToken cancellationToken = default
    ) =>
        OnMain(
            broadcasterId,
            main => inner.SetVolumeAsync(main, volume, cancellationToken),
            cancellationToken
        );

    public Task<NowPlaying?> GetNowPlayingAsync(
        string broadcasterId,
        CancellationToken cancellationToken = default,
        bool isBackgroundPoll = false
    ) =>
        OnMain(
            broadcasterId,
            main => inner.GetNowPlayingAsync(main, cancellationToken, isBackgroundPoll),
            cancellationToken
        );

    public Task<Result> PlayTrackOnceAsync(
        string broadcasterId,
        string trackUri,
        CancellationToken cancellationToken = default
    ) =>
        OnMain(
            broadcasterId,
            main => inner.PlayTrackOnceAsync(main, trackUri, cancellationToken),
            cancellationToken
        );

    public Task<bool?> TryGetCachedIsPlayingAsync(
        string broadcasterId,
        CancellationToken cancellationToken = default
    ) =>
        OnMain(
            broadcasterId,
            main => inner.TryGetCachedIsPlayingAsync(main, cancellationToken),
            cancellationToken
        );

    public Task<string?> GetActiveProviderKeyAsync(
        string broadcasterId,
        CancellationToken cancellationToken = default
    ) =>
        OnMain(
            broadcasterId,
            main => inner.GetActiveProviderKeyAsync(main, cancellationToken),
            cancellationToken
        );

    public Task<string?> GetActiveProviderAuthStatusAsync(
        string broadcasterId,
        CancellationToken cancellationToken = default
    ) =>
        OnMain(
            broadcasterId,
            main => inner.GetActiveProviderAuthStatusAsync(main, cancellationToken),
            cancellationToken
        );

    public Task<int> RemoveAllFromRequesterAsync(
        string broadcasterId,
        string requestedBy,
        CancellationToken cancellationToken = default,
        string? askedOnPlatform = null
    ) =>
        OnMain(
            broadcasterId,
            main =>
                inner.RemoveAllFromRequesterAsync(
                    main,
                    requestedBy,
                    cancellationToken,
                    askedOnPlatform
                ),
            cancellationToken
        );

    public Task<int> RemoveRequestsOfAsync(
        string broadcasterId,
        SongRequester requester,
        CancellationToken cancellationToken = default
    ) =>
        OnMain(
            broadcasterId,
            main => inner.RemoveRequestsOfAsync(main, requester, cancellationToken),
            cancellationToken
        );

    public Task<Guid?> FindRequesterAsync(
        string platform,
        string platformUserId,
        CancellationToken cancellationToken = default
    ) => inner.FindRequesterAsync(platform, platformUserId, cancellationToken);

    public Task<int> RemoveAllFromPersonAsync(
        Guid personId,
        CancellationToken cancellationToken = default
    ) => inner.RemoveAllFromPersonAsync(personId, cancellationToken);

    public Task<bool> RemoveFromQueueAsync(
        string broadcasterId,
        int position,
        CancellationToken cancellationToken = default
    ) =>
        OnMain(
            broadcasterId,
            main => inner.RemoveFromQueueAsync(main, position, cancellationToken),
            cancellationToken
        );

    public Task<RequestRetraction> RetractRequestAsync(
        string broadcasterId,
        int position,
        CancellationToken cancellationToken = default
    ) =>
        OnMain(
            broadcasterId,
            main => inner.RetractRequestAsync(main, position, cancellationToken),
            cancellationToken
        );

    public Task<bool> PromoteToTopAsync(
        string broadcasterId,
        int position,
        CancellationToken cancellationToken = default
    ) =>
        OnMain(
            broadcasterId,
            main => inner.PromoteToTopAsync(main, position, cancellationToken),
            cancellationToken
        );

    public Task<Result> MoveAsync(
        string broadcasterId,
        int fromPosition,
        int toPosition,
        CancellationToken cancellationToken = default
    ) =>
        OnMain(
            broadcasterId,
            main => inner.MoveAsync(main, fromPosition, toPosition, cancellationToken),
            cancellationToken
        );

    public Task<Result<BlockedTrackDto>> BanQueuedTrackAsync(
        string broadcasterId,
        int position,
        string? blockedByUserId = null,
        string? reason = null,
        CancellationToken cancellationToken = default
    ) =>
        OnMain(
            broadcasterId,
            main =>
                inner.BanQueuedTrackAsync(
                    main,
                    position,
                    blockedByUserId,
                    reason,
                    cancellationToken
                ),
            cancellationToken
        );

    public Task<Result<MusicTrack>> FindTrackByLinkAsync(
        string broadcasterId,
        string link,
        CancellationToken cancellationToken = default
    ) =>
        OnMain(
            broadcasterId,
            main => inner.FindTrackByLinkAsync(main, link, cancellationToken),
            cancellationToken
        );

    public Task<Result> SeekAsync(
        string broadcasterId,
        int positionMs,
        CancellationToken cancellationToken = default
    ) =>
        OnMain(
            broadcasterId,
            main => inner.SeekAsync(main, positionMs, cancellationToken),
            cancellationToken
        );

    public Task<Result> SetShuffleAsync(
        string broadcasterId,
        bool enabled,
        CancellationToken cancellationToken = default
    ) =>
        OnMain(
            broadcasterId,
            main => inner.SetShuffleAsync(main, enabled, cancellationToken),
            cancellationToken
        );

    public Task<Result> SetRepeatAsync(
        string broadcasterId,
        string mode,
        CancellationToken cancellationToken = default
    ) =>
        OnMain(
            broadcasterId,
            main => inner.SetRepeatAsync(main, mode, cancellationToken),
            cancellationToken
        );

    public Task<Result> TransferPlaybackAsync(
        string broadcasterId,
        string deviceId,
        bool play = false,
        CancellationToken cancellationToken = default
    ) =>
        OnMain(
            broadcasterId,
            main => inner.TransferPlaybackAsync(main, deviceId, play, cancellationToken),
            cancellationToken
        );

    public Task<IReadOnlyList<MusicDeviceDto>> GetDevicesAsync(
        string broadcasterId,
        CancellationToken cancellationToken = default
    ) =>
        OnMain(
            broadcasterId,
            main => inner.GetDevicesAsync(main, cancellationToken),
            cancellationToken
        );

    public Task<IReadOnlyList<MusicPlaylistDto>> GetPlaylistsAsync(
        string broadcasterId,
        int offset = 0,
        int limit = 20,
        CancellationToken cancellationToken = default
    ) =>
        OnMain(
            broadcasterId,
            main => inner.GetPlaylistsAsync(main, offset, limit, cancellationToken),
            cancellationToken
        );

    public Task<bool> PlayContextAsync(
        string broadcasterId,
        string contextUri,
        CancellationToken cancellationToken = default
    ) =>
        OnMain(
            broadcasterId,
            main => inner.PlayContextAsync(main, contextUri, cancellationToken),
            cancellationToken
        );

    public Task<Result<string>> GetEmbeddedPlaybackTokenAsync(
        string broadcasterId,
        CancellationToken cancellationToken = default
    ) =>
        OnMain(
            broadcasterId,
            main => inner.GetEmbeddedPlaybackTokenAsync(main, cancellationToken),
            cancellationToken
        );

    private Task<T> OnMain<T>(
        string broadcasterId,
        Func<string, Task<T>> run,
        CancellationToken cancellationToken
    ) => mainChannel.RunAsync(broadcasterId, run, cancellationToken);
}
