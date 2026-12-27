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
/// The Helix "Moderators &amp; VIPs" sub-client (twitch-helix.md §3.2). Pure Helix I/O: it resolves the
/// tenant <see cref="Guid"/> to a Twitch id, pre-checks the required scope, builds a
/// <see cref="TwitchHelixRequest"/>, and maps the response through <see cref="ITwitchHelixTransport"/>.
/// It deliberately holds no database or event-bus dependency — mirroring Twitch state into local tables
/// and raising domain events is a separate responsibility owned by the consuming services, which keeps
/// every sub-client thin, uniform, and testable purely at the HTTP seam.
/// </summary>
public sealed class TwitchModeratorsApi(
    ITwitchHelixTransport transport,
    ITwitchIdentityResolver identity,
    ITwitchTokenResolver tokens
) : ITwitchModeratorsApi
{
    // Helix Get Moderators accepts at most 100 user_id filters per request.
    private const int MaxUserIdFilter = 100;

    [RequiresTwitchScope(TwitchScopes.ModerationRead)]
    public async Task<Result<TwitchPage<TwitchModerator>>> GetModeratorsAsync(
        Guid broadcasterId,
        TwitchPageRequest page,
        CancellationToken ct = default
    )
    {
        Result scope = await RequireScopeAsync(broadcasterId, TwitchScopes.ModerationRead, ct);
        if (scope.IsFailure)
            return scope.WithValue<TwitchPage<TwitchModerator>>(default!);

        Result<string> channel = await ResolveAsync(broadcasterId, ct);
        if (channel.IsFailure)
            return channel.WithValue<TwitchPage<TwitchModerator>>(default!);

        List<KeyValuePair<string, string>> query =
        [
            new("broadcaster_id", channel.Value),
            new("first", page.PageSize.ToString()),
        ];
        if (page.After is not null)
            query.Add(new("after", page.After));

        TwitchHelixRequest request = new(
            HttpMethod.Get,
            "moderation/moderators",
            TwitchHelixAuth.User,
            broadcasterId,
            Query: query
        );

        return await transport.GetPageAsync<TwitchModerator>(request, ct);
    }

    [RequiresTwitchScope(TwitchScopes.ModerationRead)]
    public async Task<Result<TwitchPage<TwitchModerator>>> GetModeratorsByUserIdAsync(
        Guid broadcasterId,
        IReadOnlyList<string> twitchUserIds,
        CancellationToken ct = default
    )
    {
        if (twitchUserIds.Count is 0 or > MaxUserIdFilter)
            return Errors
                .ValidationFailed($"Get Moderators filters on 1 to {MaxUserIdFilter} user ids.")
                .WithValue<TwitchPage<TwitchModerator>>(default!);

        Result scope = await RequireScopeAsync(broadcasterId, TwitchScopes.ModerationRead, ct);
        if (scope.IsFailure)
            return scope.WithValue<TwitchPage<TwitchModerator>>(default!);

        Result<string> channel = await ResolveAsync(broadcasterId, ct);
        if (channel.IsFailure)
            return channel.WithValue<TwitchPage<TwitchModerator>>(default!);

        List<KeyValuePair<string, string>> query = [new("broadcaster_id", channel.Value)];
        query.AddRange(twitchUserIds.Select(id => new KeyValuePair<string, string>("user_id", id)));

        TwitchHelixRequest request = new(
            HttpMethod.Get,
            "moderation/moderators",
            TwitchHelixAuth.User,
            broadcasterId,
            Query: query
        );

        return await transport.GetPageAsync<TwitchModerator>(request, ct);
    }

    [RequiresTwitchScope(TwitchScopes.ChannelManageModerators)]
    public async Task<Result> AddModeratorAsync(
        Guid broadcasterId,
        string targetTwitchUserId,
        CancellationToken ct = default
    )
    {
        Result scope = await RequireScopeAsync(
            broadcasterId,
            TwitchScopes.ChannelManageModerators,
            ct
        );
        if (scope.IsFailure)
            return scope;

        Result<string> channel = await ResolveAsync(broadcasterId, ct);
        if (channel.IsFailure)
            return channel;

        TwitchHelixRequest request = new(
            HttpMethod.Post,
            "moderation/moderators",
            TwitchHelixAuth.User,
            broadcasterId,
            Query: [new("broadcaster_id", channel.Value), new("user_id", targetTwitchUserId)],
            Priority: TwitchCallPriority.UserInteractive
        );

        return await transport.SendAsync(request, ct);
    }

    [RequiresTwitchScope(TwitchScopes.ChannelManageModerators)]
    public async Task<Result> RemoveModeratorAsync(
        Guid broadcasterId,
        string targetTwitchUserId,
        CancellationToken ct = default
    )
    {
        Result scope = await RequireScopeAsync(
            broadcasterId,
            TwitchScopes.ChannelManageModerators,
            ct
        );
        if (scope.IsFailure)
            return scope;

        Result<string> channel = await ResolveAsync(broadcasterId, ct);
        if (channel.IsFailure)
            return channel;

        TwitchHelixRequest request = new(
            HttpMethod.Delete,
            "moderation/moderators",
            TwitchHelixAuth.User,
            broadcasterId,
            Query: [new("broadcaster_id", channel.Value), new("user_id", targetTwitchUserId)],
            Priority: TwitchCallPriority.UserInteractive
        );

        return await transport.SendAsync(request, ct);
    }

    [RequiresTwitchScope(TwitchScopes.ChannelReadVips)]
    public async Task<Result<TwitchPage<TwitchVip>>> GetVipsAsync(
        Guid broadcasterId,
        TwitchPageRequest page,
        CancellationToken ct = default
    )
    {
        Result scope = await RequireScopeAsync(broadcasterId, TwitchScopes.ChannelReadVips, ct);
        if (scope.IsFailure)
            return scope.WithValue<TwitchPage<TwitchVip>>(default!);

        Result<string> channel = await ResolveAsync(broadcasterId, ct);
        if (channel.IsFailure)
            return channel.WithValue<TwitchPage<TwitchVip>>(default!);

        List<KeyValuePair<string, string>> query =
        [
            new("broadcaster_id", channel.Value),
            new("first", page.PageSize.ToString()),
        ];
        if (page.After is not null)
            query.Add(new("after", page.After));

        TwitchHelixRequest request = new(
            HttpMethod.Get,
            "channels/vips",
            TwitchHelixAuth.User,
            broadcasterId,
            Query: query
        );

        return await transport.GetPageAsync<TwitchVip>(request, ct);
    }

    [RequiresTwitchScope(TwitchScopes.ChannelReadVips)]
    public async Task<Result<TwitchPage<TwitchVip>>> GetVipsByUserIdAsync(
        Guid broadcasterId,
        IReadOnlyList<string> twitchUserIds,
        CancellationToken ct = default
    )
    {
        if (twitchUserIds.Count is 0 or > MaxUserIdFilter)
            return Errors
                .ValidationFailed($"Get VIPs filters on 1 to {MaxUserIdFilter} user ids.")
                .WithValue<TwitchPage<TwitchVip>>(default!);

        Result scope = await RequireScopeAsync(broadcasterId, TwitchScopes.ChannelReadVips, ct);
        if (scope.IsFailure)
            return scope.WithValue<TwitchPage<TwitchVip>>(default!);

        Result<string> channel = await ResolveAsync(broadcasterId, ct);
        if (channel.IsFailure)
            return channel.WithValue<TwitchPage<TwitchVip>>(default!);

        List<KeyValuePair<string, string>> query = [new("broadcaster_id", channel.Value)];
        query.AddRange(twitchUserIds.Select(id => new KeyValuePair<string, string>("user_id", id)));

        TwitchHelixRequest request = new(
            HttpMethod.Get,
            "channels/vips",
            TwitchHelixAuth.User,
            broadcasterId,
            Query: query
        );

        return await transport.GetPageAsync<TwitchVip>(request, ct);
    }

    [RequiresTwitchScope(TwitchScopes.ChannelManageVips)]
    public async Task<Result> AddVipAsync(
        Guid broadcasterId,
        string targetTwitchUserId,
        CancellationToken ct = default
    )
    {
        Result scope = await RequireScopeAsync(broadcasterId, TwitchScopes.ChannelManageVips, ct);
        if (scope.IsFailure)
            return scope;

        Result<string> channel = await ResolveAsync(broadcasterId, ct);
        if (channel.IsFailure)
            return channel;

        TwitchHelixRequest request = new(
            HttpMethod.Post,
            "channels/vips",
            TwitchHelixAuth.User,
            broadcasterId,
            Query: [new("broadcaster_id", channel.Value), new("user_id", targetTwitchUserId)],
            Priority: TwitchCallPriority.UserInteractive
        );

        return await transport.SendAsync(request, ct);
    }

    [RequiresTwitchScope(TwitchScopes.ChannelManageVips)]
    public async Task<Result> RemoveVipAsync(
        Guid broadcasterId,
        string targetTwitchUserId,
        CancellationToken ct = default
    )
    {
        Result scope = await RequireScopeAsync(broadcasterId, TwitchScopes.ChannelManageVips, ct);
        if (scope.IsFailure)
            return scope;

        Result<string> channel = await ResolveAsync(broadcasterId, ct);
        if (channel.IsFailure)
            return channel;

        TwitchHelixRequest request = new(
            HttpMethod.Delete,
            "channels/vips",
            TwitchHelixAuth.User,
            broadcasterId,
            Query: [new("broadcaster_id", channel.Value), new("user_id", targetTwitchUserId)],
            Priority: TwitchCallPriority.UserInteractive
        );

        return await transport.SendAsync(request, ct);
    }

    [RequiresTwitchScope(TwitchScopes.UserReadModeratedChannels)]
    public async Task<Result<TwitchPage<TwitchModeratedChannel>>> GetModeratedChannelsAsync(
        Guid userId,
        TwitchPageRequest page,
        CancellationToken ct = default
    )
    {
        Result scope = await RequireScopeAsync(userId, TwitchScopes.UserReadModeratedChannels, ct);
        if (scope.IsFailure)
            return scope.WithValue<TwitchPage<TwitchModeratedChannel>>(default!);

        Result<string> user = await ResolveUserAsync(userId, ct);
        if (user.IsFailure)
            return user.WithValue<TwitchPage<TwitchModeratedChannel>>(default!);

        TwitchHelixRequest request = new(
            HttpMethod.Get,
            "moderation/channels",
            TwitchHelixAuth.User,
            userId,
            Query: ModeratedChannelsQuery(user.Value, page)
        );

        return await transport.GetPageAsync<TwitchModeratedChannel>(request, ct);
    }

    public async Task<Result<TwitchPage<TwitchModeratedChannel>>> GetModeratedChannelsAsPersonAsync(
        Guid personId,
        TwitchPageRequest page,
        CancellationToken ct = default
    )
    {
        Result<string> user = await ResolveUserAsync(personId, ct);
        if (user.IsFailure)
            return user.WithValue<TwitchPage<TwitchModeratedChannel>>(default!);

        TwitchHelixRequest request = new(
            HttpMethod.Get,
            "moderation/channels",
            TwitchHelixAuth.Operator,
            Query: ModeratedChannelsQuery(user.Value, page),
            OperatorUserId: personId,
            OperatorScope: TwitchScopes.UserReadModeratedChannels
        );

        return await transport.GetPageAsync<TwitchModeratedChannel>(request, ct);
    }

    private static List<KeyValuePair<string, string>> ModeratedChannelsQuery(
        string twitchUserId,
        TwitchPageRequest page
    )
    {
        List<KeyValuePair<string, string>> query =
        [
            new("user_id", twitchUserId),
            new("first", page.PageSize.ToString()),
        ];
        if (page.After is not null)
            query.Add(new("after", page.After));
        return query;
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

    /// <summary>Resolves the user Guid to its Twitch user id, or <c>not_found</c> when unknown locally.</summary>
    private async Task<Result<string>> ResolveUserAsync(Guid userId, CancellationToken ct)
    {
        string? twitchUserId = await identity.GetTwitchUserIdAsync(userId, ct);
        return (twitchUserId is null) switch
        {
            true => Result.Failure<string>("User is not known locally.", TwitchErrorCodes.NotFound),
            false => Result.Success(twitchUserId),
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
