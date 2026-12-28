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

using System.Collections.Concurrent;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NomNomzBot.Infrastructure.Platform.Eventing;

namespace NomNomzBot.Infrastructure.Chat;

/// <summary>
/// Runs a <see cref="ChatPersonalEmotes"/> refresh behind the request that asked for it: in its own service scope, on
/// its own cancellation, one at a time per stored set. A failed refresh is logged and leaves the stored set as it was.
/// </summary>
public sealed class ChatPersonalEmoteRefresher
{
    private static readonly TimeSpan Timeout = TimeSpan.FromMinutes(1);

    private readonly IServiceScopeFactory _scopes;
    private readonly ILogger<ChatPersonalEmoteRefresher> _logger;
    private readonly DetachedWork _detached;
    private readonly ConcurrentDictionary<string, Lazy<Task>> _running = new();

    public ChatPersonalEmoteRefresher(
        IServiceScopeFactory scopes,
        DetachedWork detached,
        ILogger<ChatPersonalEmoteRefresher> logger
    )
    {
        _detached = detached;
        _scopes = scopes;
        _logger = logger;
    }

    public void Start(string key, Func<ChatPersonalEmotes, CancellationToken, Task> refresh) =>
        _ = _running.GetOrAdd(key, added => new(() => Detach(added, refresh))).Value;

    /// <summary>Completes when no refresh of this set is running.</summary>
    public Task WhenDoneAsync(string key) =>
        _running.TryGetValue(key, out Lazy<Task>? running) switch
        {
            true => running.Value,
            false => Task.CompletedTask,
        };

    // The request's ambient context must not travel into work that outlives the request.
    private Task Detach(string key, Func<ChatPersonalEmotes, CancellationToken, Task> refresh)
    {
        using AsyncFlowControl flow = ExecutionContext.SuppressFlow();
        return _detached.Run(stopping => RunAsync(key, refresh, stopping));
    }

    private async Task RunAsync(
        string key,
        Func<ChatPersonalEmotes, CancellationToken, Task> refresh,
        CancellationToken stopping
    )
    {
        try
        {
            using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(
                stopping
            );
            timeout.CancelAfter(Timeout);
            await using AsyncServiceScope scope = _scopes.CreateAsyncScope();
            await refresh(
                scope.ServiceProvider.GetRequiredService<ChatPersonalEmotes>(),
                timeout.Token
            );
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Personal emote refresh failed; the last known set stays");
        }
        finally
        {
            _running.TryRemove(key, out _);
        }
    }
}
