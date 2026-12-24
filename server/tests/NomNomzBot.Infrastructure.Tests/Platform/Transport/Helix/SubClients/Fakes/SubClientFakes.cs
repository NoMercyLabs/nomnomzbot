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

namespace NomNomzBot.Infrastructure.Tests.Platform.Transport.Helix.SubClients.Fakes;

/// <summary>
/// A capturing <see cref="ITwitchHelixTransport"/> for sub-client unit tests: it records the last
/// <see cref="TwitchHelixRequest"/> built (so a test asserts verb / path / auth / query / body) and returns
/// pre-seeded canned results — the seam for testing a sub-client's orchestration without any HTTP.
/// </summary>
public sealed class CapturingHelixTransport : ITwitchHelixTransport
{
    public TwitchHelixRequest? LastRequest { get; private set; }

    // Every request built, in order — lets a test assert a MULTI-call flow (e.g. the chat-send app-token
    // attempt followed by its user-token fallback), not just the last one.
    public List<TwitchHelixRequest> Requests { get; } = [];
    public int CallCount { get; private set; }

    public object? SingleResult { get; set; }
    public object? ListResult { get; set; }
    public object? PageResult { get; set; }
    public int TotalResult { get; set; }
    public string RawResult { get; set; } = "";
    public Result SendResult { get; set; } = Result.Success();

    // Per-call send results consumed in order; falls back to SendResult once empty. Drives a first-attempt
    // failure then a second-attempt success (the app-token → user-token chat-send fallback).
    public Queue<Result> SendResults { get; } = new();

    public Task<Result<T>> GetSingleAsync<T>(
        TwitchHelixRequest request,
        CancellationToken ct = default
    )
    {
        Capture(request);
        return Task.FromResult(Result.Success((T)SingleResult!));
    }

    public Task<Result<IReadOnlyList<T>>> GetListAsync<T>(
        TwitchHelixRequest request,
        CancellationToken ct = default
    )
    {
        Capture(request);
        return Task.FromResult(Result.Success((IReadOnlyList<T>)ListResult!));
    }

    public Task<Result<TwitchPage<T>>> GetPageAsync<T>(
        TwitchHelixRequest request,
        CancellationToken ct = default
    )
    {
        Capture(request);
        return Task.FromResult(Result.Success((TwitchPage<T>)PageResult!));
    }

    public Task<Result<int>> GetTotalAsync(
        TwitchHelixRequest request,
        CancellationToken ct = default
    )
    {
        Capture(request);
        return Task.FromResult(Result.Success(TotalResult));
    }

    public Task<Result<string>> GetRawAsync(
        TwitchHelixRequest request,
        CancellationToken ct = default
    )
    {
        Capture(request);
        return Task.FromResult(Result.Success(RawResult));
    }

    public Task<Result> SendAsync(TwitchHelixRequest request, CancellationToken ct = default)
    {
        Capture(request);
        return Task.FromResult(SendResults.Count > 0 ? SendResults.Dequeue() : SendResult);
    }

    public Task<Result<T>> SendWithResultAsync<T>(
        TwitchHelixRequest request,
        CancellationToken ct = default
    )
    {
        Capture(request);
        return Task.FromResult(Result.Success((T)SingleResult!));
    }

    private void Capture(TwitchHelixRequest request)
    {
        LastRequest = request;
        Requests.Add(request);
        CallCount++;
    }
}

/// <summary>A fixed <see cref="ITwitchIdentityResolver"/>: one known tenant Guid maps to one Twitch id; all else null.</summary>
public sealed class StubIdentityResolver(Guid knownTenant, string twitchId)
    : ITwitchIdentityResolver
{
    public Task<string?> GetTwitchChannelIdAsync(
        Guid broadcasterId,
        CancellationToken ct = default
    ) => Task.FromResult(broadcasterId == knownTenant ? twitchId : null);

    public Task<Guid?> GetBroadcasterIdAsync(
        string twitchChannelId,
        CancellationToken ct = default
    ) => Task.FromResult<Guid?>(twitchChannelId == twitchId ? knownTenant : null);

    public Task<Guid?> GetBroadcasterIdByNameAsync(
        string channelName,
        CancellationToken ct = default
    ) => Task.FromResult<Guid?>(null);

    public Task<string?> GetTwitchUserIdAsync(Guid userId, CancellationToken ct = default) =>
        Task.FromResult(userId == knownTenant ? twitchId : null);
}

/// <summary>A fixed <see cref="ITwitchBotIdentity"/>: the platform bot's Twitch id, or null when none is registered.</summary>
public sealed class StubBotIdentity(string? botTwitchId) : ITwitchBotIdentity
{
    public Task<string?> GetBotTwitchUserIdAsync(CancellationToken ct = default) =>
        Task.FromResult(botTwitchId);
}

/// <summary>
/// An <see cref="ITwitchTokenResolver"/> that only answers scope pre-checks (the sole method sub-clients call);
/// token resolution itself is exercised in the transport tests, so those members fail loudly if a sub-client
/// ever reaches for them.
/// </summary>
public sealed class StubScopeTokenResolver(params string[] grantedScopes) : ITwitchTokenResolver
{
    private readonly HashSet<string> _scopes = new(grantedScopes, StringComparer.OrdinalIgnoreCase);

    /// <summary>The bot grant's scopes when it differs from the broadcaster's; null means the same set.</summary>
    public string[]? BotScopes { get; init; }

    public Task<bool> SharedBotSpeaksAsync(Guid channelId, CancellationToken ct = default) =>
        Task.FromResult(true);

    public Task<bool> HasScopeAsync(
        Guid broadcasterId,
        string scope,
        CancellationToken ct = default
    ) => Task.FromResult(_scopes.Contains(scope));

    public Task<bool> HasUserScopeAsync(
        Guid userId,
        string scope,
        CancellationToken ct = default
    ) => Task.FromResult(_scopes.Contains(scope));

    public Task<bool> HasBotScopeAsync(
        Guid channelId,
        string scope,
        CancellationToken ct = default
    ) =>
        Task.FromResult(
            BotScopes switch
            {
                null => _scopes.Contains(scope),
                _ => BotScopes.Contains(scope, StringComparer.OrdinalIgnoreCase),
            }
        );

    public Task<Result<TwitchAccessContext>> GetBotTokenAsync(CancellationToken ct = default) =>
        throw new NotSupportedException();

    public Task<Result<TwitchAccessContext>> GetAppTokenAsync(CancellationToken ct = default) =>
        throw new NotSupportedException();

    public Task<Result<TwitchAccessContext>> GetBroadcasterTokenAsync(
        Guid broadcasterId,
        bool allowBotFallback = true,
        CancellationToken ct = default
    ) => throw new NotSupportedException();

    public Task<Result<TwitchAccessContext>> GetChannelBotTokenAsync(
        Guid broadcasterId,
        CancellationToken ct = default
    ) => throw new NotSupportedException();

    public Task<Result<TwitchAccessContext>> GetUserTokenAsync(
        Guid userId,
        string scope,
        CancellationToken ct = default
    ) => throw new NotSupportedException();

    public Task<Result<TwitchAccessContext>> RefreshAsync(
        TwitchAccessContext context,
        CancellationToken ct = default
    ) => throw new NotSupportedException();
}
