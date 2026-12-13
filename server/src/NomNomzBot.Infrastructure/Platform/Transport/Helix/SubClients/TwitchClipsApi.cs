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
using NomNomzBot.Application.Abstractions.Transport;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Twitch;

namespace NomNomzBot.Infrastructure.Platform.Transport.Helix.SubClients;

/// <summary>
/// The Helix "Clips" sub-client (twitch-helix.md §3). Pure Helix I/O: it resolves the tenant
/// <see cref="Guid"/> to a Twitch channel id, pre-checks the required scope, builds a
/// <see cref="TwitchHelixRequest"/>, and maps the response through <see cref="ITwitchHelixTransport"/>.
/// Both clip-create endpoints carry their inputs as query parameters (not a JSON body), matching the Twitch
/// wire shape. It deliberately holds no database or event-bus dependency — mirroring Twitch state into local
/// tables and raising domain events is a separate responsibility owned by the consuming services, which keeps
/// every sub-client thin, uniform, and testable purely at the HTTP seam.
/// </summary>
public sealed class TwitchClipsApi(
    ITwitchHelixTransport transport,
    ITwitchIdentityResolver identity,
    ITwitchTokenResolver tokens
) : ITwitchClipsApi
{
    [RequiresTwitchScope(TwitchScopes.ClipsEdit)]
    public async Task<Result<TwitchClipStub>> CreateClipAsync(
        Guid broadcasterId,
        bool? hasDelay,
        CancellationToken ct = default
    )
    {
        Result scope = await RequireScopeAsync(broadcasterId, TwitchScopes.ClipsEdit, ct);
        if (scope.IsFailure)
            return scope.WithValue<TwitchClipStub>(default!);

        Result<string> channel = await ResolveAsync(broadcasterId, ct);
        if (channel.IsFailure)
            return channel.WithValue<TwitchClipStub>(default!);

        List<KeyValuePair<string, string>> query = [new("broadcaster_id", channel.Value)];
        if (hasDelay is not null)
            query.Add(new("has_delay", hasDelay.Value ? "true" : "false"));

        TwitchHelixRequest request = new(
            HttpMethod.Post,
            "clips",
            TwitchHelixAuth.User,
            broadcasterId,
            Query: query,
            Priority: TwitchCallPriority.UserInteractive
        );

        return await transport.SendWithResultAsync<TwitchClipStub>(request, ct);
    }

    [RequiresTwitchScope(TwitchScopes.EditorManageClips)]
    public async Task<Result<TwitchClipStub>> CreateClipFromVodAsync(
        Guid broadcasterId,
        CreateClipFromVodRequest request,
        CancellationToken ct = default
    )
    {
        Result scope = await RequireScopeAsync(broadcasterId, TwitchScopes.EditorManageClips, ct);
        if (scope.IsFailure)
            return scope.WithValue<TwitchClipStub>(default!);

        Result<string> channel = await ResolveAsync(broadcasterId, ct);
        if (channel.IsFailure)
            return channel.WithValue<TwitchClipStub>(default!);

        List<KeyValuePair<string, string>> query =
        [
            new("broadcaster_id", channel.Value),
            new("editor_id", request.EditorId),
            new("vod_id", request.VodId),
            new("vod_offset", request.VodOffset.ToString()),
            new("title", request.Title),
        ];
        if (request.Duration is not null)
            query.Add(new("duration", request.Duration.Value.ToString()));

        TwitchHelixRequest helixRequest = new(
            HttpMethod.Post,
            "videos/clips",
            TwitchHelixAuth.User,
            broadcasterId,
            Query: query,
            Priority: TwitchCallPriority.UserInteractive
        );

        return await transport.SendWithResultAsync<TwitchClipStub>(helixRequest, ct);
    }

    public async Task<Result<TwitchPage<TwitchClip>>> GetClipsByBroadcasterAsync(
        Guid broadcasterId,
        TwitchPageRequest page,
        DateTimeOffset? startedAt = null,
        CancellationToken ct = default
    )
    {
        Result<string> channel = await ResolveAsync(broadcasterId, ct);
        if (channel.IsFailure)
            return channel.WithValue<TwitchPage<TwitchClip>>(default!);

        List<KeyValuePair<string, string>> query =
        [
            new("broadcaster_id", channel.Value),
            new("first", page.PageSize.ToString()),
        ];
        if (page.After is not null)
            query.Add(new("after", page.After));
        if (startedAt is DateTimeOffset since)
            query.Add(
                new(
                    "started_at",
                    since.UtcDateTime.ToString(
                        "yyyy-MM-dd'T'HH:mm:ss'Z'",
                        CultureInfo.InvariantCulture
                    )
                )
            );

        TwitchHelixRequest request = new(
            HttpMethod.Get,
            "clips",
            TwitchHelixAuth.App,
            broadcasterId,
            Query: query
        );

        return await transport.GetPageAsync<TwitchClip>(request, ct);
    }

    public async Task<Result<TwitchPage<TwitchClip>>> GetClipsByTwitchBroadcasterAsync(
        string twitchBroadcasterId,
        TwitchPageRequest page,
        CancellationToken ct = default
    )
    {
        List<KeyValuePair<string, string>> query =
        [
            new("broadcaster_id", twitchBroadcasterId),
            new("first", page.PageSize.ToString()),
        ];
        if (page.After is not null)
            query.Add(new("after", page.After));

        TwitchHelixRequest request = new(
            HttpMethod.Get,
            "clips",
            TwitchHelixAuth.App,
            Query: query
        );

        return await transport.GetPageAsync<TwitchClip>(request, ct);
    }

    public async Task<Result<IReadOnlyList<TwitchClip>>> GetClipsByIdsAsync(
        IReadOnlyList<string> clipIds,
        CancellationToken ct = default
    )
    {
        List<KeyValuePair<string, string>> query = [];
        foreach (string clipId in clipIds)
            query.Add(new("id", clipId));

        TwitchHelixRequest request = new(
            HttpMethod.Get,
            "clips",
            TwitchHelixAuth.App,
            Query: query
        );

        return await transport.GetListAsync<TwitchClip>(request, ct);
    }

    public async Task<Result<IReadOnlyList<TwitchClipDownload>>> GetClipDownloadUrlsAsync(
        Guid broadcasterId,
        string editorId,
        IReadOnlyList<string> clipIds,
        CancellationToken ct = default
    )
    {
        // Twitch accepts either the editor scope or the broadcaster's own channel:manage:clips here.
        Result scope = await RequireAnyScopeAsync(
            broadcasterId,
            [TwitchScopes.EditorManageClips, TwitchScopes.ChannelManageClips],
            ct
        );
        if (scope.IsFailure)
            return scope.WithValue<IReadOnlyList<TwitchClipDownload>>(default!);

        Result<string> channel = await ResolveAsync(broadcasterId, ct);
        if (channel.IsFailure)
            return channel.WithValue<IReadOnlyList<TwitchClipDownload>>(default!);

        List<KeyValuePair<string, string>> query =
        [
            new("broadcaster_id", channel.Value),
            new("editor_id", editorId),
        ];
        foreach (string clipId in clipIds)
            query.Add(new("clip_id", clipId));

        TwitchHelixRequest request = new(
            HttpMethod.Get,
            "clips/downloads",
            TwitchHelixAuth.User,
            broadcasterId,
            Query: query
        );

        return await transport.GetListAsync<TwitchClipDownload>(request, ct);
    }

    /// <summary>Resolves the tenant Guid to its Twitch channel id, or <c>not_found</c> when unknown locally.</summary>
    private async Task<Result<string>> ResolveAsync(Guid broadcasterId, CancellationToken ct)
    {
        string? channelId = await identity.GetTwitchChannelIdAsync(broadcasterId, ct);
        return (channelId is null) switch
        {
            true => Result.Failure<string>(
                "Channel is not known locally.",
                TwitchErrorCodes.NotFound
            ),
            false => Result.Success(channelId),
        };
    }

    /// <summary>Pre-checks a required user-token scope, short-circuiting with <c>missing_scope</c> when absent.</summary>
    private async Task<Result> RequireScopeAsync(
        Guid broadcasterId,
        string scope,
        CancellationToken ct
    )
    {
        bool granted = await tokens.HasScopeAsync(broadcasterId, scope, ct);
        return granted switch
        {
            true => Result.Success(),
            false => Result.Failure(
                $"Missing required scope '{scope}'.",
                TwitchErrorCodes.MissingScope
            ),
        };
    }

    /// <summary>Pre-checks that at least one of the acceptable user-token scopes is granted, short-circuiting with <c>missing_scope</c> when none is.</summary>
    private async Task<Result> RequireAnyScopeAsync(
        Guid broadcasterId,
        IReadOnlyList<string> scopes,
        CancellationToken ct
    )
    {
        foreach (string scope in scopes)
        {
            if (await tokens.HasScopeAsync(broadcasterId, scope, ct))
                return Result.Success();
        }

        return Result.Failure(
            $"Missing required scope '{string.Join("' or '", scopes)}'.",
            TwitchErrorCodes.MissingScope
        );
    }
}
