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

using NomNomzBot.Application.Abstractions.Transport;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Twitch;

namespace NomNomzBot.Infrastructure.Platform.Transport.Helix.SubClients;

/// <summary>
/// The Helix "Channels" sub-client (twitch-helix.md §3.2). Pure Helix I/O: it resolves the tenant
/// <see cref="Guid"/> to a Twitch channel id, pre-checks the required scope, builds a
/// <see cref="TwitchHelixRequest"/>, and maps the response through <see cref="ITwitchHelixTransport"/>.
/// It deliberately holds no database or event-bus dependency — mirroring Twitch state into local tables
/// and raising domain events is a separate responsibility owned by the consuming services, which keeps
/// every sub-client thin, uniform, and testable purely at the HTTP seam.
/// </summary>
public sealed class TwitchChannelsApi(
    ITwitchHelixTransport transport,
    ITwitchIdentityResolver identity,
    ITwitchTokenResolver tokens
) : ITwitchChannelsApi
{
    private const int MaxBroadcasterIdsPerCall = 100;

    public async Task<Result<TwitchChannelInformation>> GetChannelInformationAsync(
        Guid broadcasterId,
        CancellationToken ct = default
    )
    {
        Result<string> channel = await ResolveAsync(broadcasterId, ct);
        if (channel.IsFailure)
            return channel.WithValue<TwitchChannelInformation>(default!);

        // GET /helix/channels is public info — no scope required, but does need a valid token.
        // Prefer the app token (no per-user auth needed); fall back to the user token so the
        // call succeeds in dev environments where ClientSecret is not configured.
        TwitchHelixRequest appRequest = new(
            HttpMethod.Get,
            "channels",
            TwitchHelixAuth.App,
            broadcasterId,
            Query: [new("broadcaster_id", channel.Value)]
        );

        Result<TwitchChannelInformation> appResult =
            await transport.GetSingleAsync<TwitchChannelInformation>(appRequest, ct);
        if (appResult.IsSuccess)
            return appResult;

        TwitchHelixRequest userRequest = new(
            HttpMethod.Get,
            "channels",
            TwitchHelixAuth.User,
            broadcasterId,
            Query: [new("broadcaster_id", channel.Value)]
        );

        return await transport.GetSingleAsync<TwitchChannelInformation>(userRequest, ct);
    }

    public async Task<
        Result<IReadOnlyList<TwitchChannelInformation>>
    > GetChannelInformationByTwitchIdsAsync(
        IReadOnlyList<string> twitchBroadcasterIds,
        CancellationToken ct = default
    )
    {
        List<TwitchChannelInformation> channels = [];
        foreach (string[] batch in twitchBroadcasterIds.Chunk(MaxBroadcasterIdsPerCall))
        {
            TwitchHelixRequest request = new(
                HttpMethod.Get,
                "channels",
                TwitchHelixAuth.App,
                Query:
                [
                    .. batch.Select(id => new KeyValuePair<string, string>("broadcaster_id", id)),
                ]
            );

            Result<IReadOnlyList<TwitchChannelInformation>> page =
                await transport.GetListAsync<TwitchChannelInformation>(request, ct);
            if (page.IsFailure)
                return page;
            channels.AddRange(page.Value);
        }

        return Result.Success<IReadOnlyList<TwitchChannelInformation>>(channels);
    }

    [RequiresTwitchScope(TwitchScopes.ChannelManageBroadcast)]
    public async Task<Result> ModifyChannelInformationAsync(
        Guid broadcasterId,
        ModifyChannelInformationRequest request,
        CancellationToken ct = default
    )
    {
        Result scope = await RequireScopeAsync(
            broadcasterId,
            TwitchScopes.ChannelManageBroadcast,
            ct
        );
        if (scope.IsFailure)
            return scope;

        Result<string> channel = await ResolveAsync(broadcasterId, ct);
        if (channel.IsFailure)
            return channel;

        TwitchHelixRequest helixRequest = new(
            HttpMethod.Patch,
            "channels",
            TwitchHelixAuth.User,
            broadcasterId,
            Query: [new("broadcaster_id", channel.Value)],
            Body: request,
            Priority: TwitchCallPriority.UserInteractive
        );

        return await transport.SendAsync(helixRequest, ct);
    }

    [RequiresTwitchScope(TwitchScopes.ChannelReadEditors)]
    public async Task<Result<IReadOnlyList<TwitchChannelEditor>>> GetChannelEditorsAsync(
        Guid broadcasterId,
        CancellationToken ct = default
    )
    {
        Result scope = await RequireScopeAsync(broadcasterId, TwitchScopes.ChannelReadEditors, ct);
        if (scope.IsFailure)
            return scope.WithValue<IReadOnlyList<TwitchChannelEditor>>(default!);

        Result<string> channel = await ResolveAsync(broadcasterId, ct);
        if (channel.IsFailure)
            return channel.WithValue<IReadOnlyList<TwitchChannelEditor>>(default!);

        TwitchHelixRequest request = new(
            HttpMethod.Get,
            "channels/editors",
            TwitchHelixAuth.User,
            broadcasterId,
            Query: [new("broadcaster_id", channel.Value)]
        );

        return await transport.GetListAsync<TwitchChannelEditor>(request, ct);
    }

    [RequiresTwitchScope(TwitchScopes.UserReadFollows)]
    public async Task<Result<TwitchPage<TwitchFollowedChannel>>> GetFollowedChannelsAsync(
        Guid broadcasterId,
        string? filterTwitchBroadcasterId,
        TwitchPageRequest page,
        CancellationToken ct = default
    )
    {
        Result scope = await RequireScopeAsync(broadcasterId, TwitchScopes.UserReadFollows, ct);
        if (scope.IsFailure)
            return scope.WithValue<TwitchPage<TwitchFollowedChannel>>(default!);

        Result<string> user = await ResolveAsync(broadcasterId, ct);
        if (user.IsFailure)
            return user.WithValue<TwitchPage<TwitchFollowedChannel>>(default!);

        List<KeyValuePair<string, string>> query =
        [
            new("user_id", user.Value),
            new("first", page.PageSize.ToString()),
        ];
        if (filterTwitchBroadcasterId is not null)
            query.Add(new("broadcaster_id", filterTwitchBroadcasterId));
        if (page.After is not null)
            query.Add(new("after", page.After));

        TwitchHelixRequest request = new(
            HttpMethod.Get,
            "channels/followed",
            TwitchHelixAuth.User,
            broadcasterId,
            Query: query
        );

        return await transport.GetPageAsync<TwitchFollowedChannel>(request, ct);
    }

    [RequiresTwitchScope(TwitchScopes.ModeratorReadFollowers)]
    public async Task<Result<TwitchPage<TwitchChannelFollower>>> GetChannelFollowersAsync(
        Guid broadcasterId,
        TwitchPageRequest page,
        CancellationToken ct = default
    )
    {
        Result scope = await RequireScopeAsync(
            broadcasterId,
            TwitchScopes.ModeratorReadFollowers,
            ct
        );
        if (scope.IsFailure)
            return scope.WithValue<TwitchPage<TwitchChannelFollower>>(default!);

        Result<string> channel = await ResolveAsync(broadcasterId, ct);
        if (channel.IsFailure)
            return channel.WithValue<TwitchPage<TwitchChannelFollower>>(default!);

        List<KeyValuePair<string, string>> query =
        [
            new("broadcaster_id", channel.Value),
            new("first", page.PageSize.ToString()),
        ];
        if (page.After is not null)
            query.Add(new("after", page.After));

        TwitchHelixRequest request = new(
            HttpMethod.Get,
            "channels/followers",
            TwitchHelixAuth.User,
            broadcasterId,
            Query: query
        );

        return await transport.GetPageAsync<TwitchChannelFollower>(request, ct);
    }

    [RequiresTwitchScope(TwitchScopes.ModeratorReadFollowers)]
    public async Task<Result<TwitchChannelFollower?>> GetChannelFollowerAsync(
        Guid broadcasterId,
        string userTwitchId,
        CancellationToken ct = default
    )
    {
        Result scope = await RequireScopeAsync(
            broadcasterId,
            TwitchScopes.ModeratorReadFollowers,
            ct
        );
        if (scope.IsFailure)
            return scope.WithValue<TwitchChannelFollower?>(null);

        Result<string> channel = await ResolveAsync(broadcasterId, ct);
        if (channel.IsFailure)
            return channel.WithValue<TwitchChannelFollower?>(null);

        // user_id narrows the follower list to the one user — Helix returns that single row (with its
        // followed_at) when they follow, or an empty page when they do not.
        List<KeyValuePair<string, string>> query =
        [
            new("broadcaster_id", channel.Value),
            new("user_id", userTwitchId),
        ];

        TwitchHelixRequest request = new(
            HttpMethod.Get,
            "channels/followers",
            TwitchHelixAuth.User,
            broadcasterId,
            Query: query
        );

        Result<TwitchPage<TwitchChannelFollower>> page =
            await transport.GetPageAsync<TwitchChannelFollower>(request, ct);
        if (page.IsFailure)
            return page.WithValue<TwitchChannelFollower?>(null);
        return Result.Success(page.Value.Items.FirstOrDefault());
    }

    [RequiresTwitchScope(TwitchScopes.ModeratorReadFollowers)]
    public async Task<Result<int>> GetChannelFollowerCountAsync(
        Guid broadcasterId,
        CancellationToken ct = default
    )
    {
        Result scope = await RequireScopeAsync(
            broadcasterId,
            TwitchScopes.ModeratorReadFollowers,
            ct
        );
        if (scope.IsFailure)
            return scope.WithValue(0);

        Result<string> channel = await ResolveAsync(broadcasterId, ct);
        if (channel.IsFailure)
            return channel.WithValue(0);

        TwitchHelixRequest request = new(
            HttpMethod.Get,
            "channels/followers",
            TwitchHelixAuth.User,
            broadcasterId,
            Query: [new("broadcaster_id", channel.Value), new("first", "1")]
        );

        return await transport.GetTotalAsync(request, ct);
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
}
