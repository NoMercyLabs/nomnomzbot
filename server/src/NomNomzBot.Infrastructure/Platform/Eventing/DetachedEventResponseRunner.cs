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
using Microsoft.Extensions.Logging;
using NomNomzBot.Application.Commands.Services;

namespace NomNomzBot.Infrastructure.Platform.Eventing;

/// <summary>
/// Runs an alert event's configured response (a pipeline that lowers the music and plays an intro, a chat line)
/// in its own scope, so the event bus goes straight on to the next handler, such as the overlay alert. The bus
/// runs one event's handlers one after another; a response that waited for a sound to finish held the alert
/// back until the whole pipeline was done. A failure is logged, never thrown into the bus.
/// </summary>
public sealed class DetachedEventResponseRunner(
    IServiceScopeFactory scopeFactory,
    ILogger<DetachedEventResponseRunner> logger
)
{
    /// <summary>The latest response run, so a test can wait for it to end.</summary>
    public Task Pending { get; private set; } = Task.CompletedTask;

    /// <summary>Starts the response and returns at once.</summary>
    public Task Start(
        Guid broadcasterId,
        string responseKey,
        string? userId,
        string? userDisplayName,
        Dictionary<string, string> variables
    )
    {
        Pending = Task.Run(() =>
            RunAsync(
                broadcasterId,
                responseKey,
                executor =>
                    executor.ExecuteAsync(
                        broadcasterId,
                        responseKey,
                        userId,
                        userDisplayName,
                        variables,
                        CancellationToken.None
                    )
            )
        );

        return Task.CompletedTask;
    }

    /// <summary>Starts only the runs that wait for this event and returns at once.</summary>
    public Task StartWaits(
        Guid broadcasterId,
        string responseKey,
        Dictionary<string, string> variables
    )
    {
        Pending = Task.Run(() =>
            RunAsync(
                broadcasterId,
                responseKey,
                executor =>
                    executor.WakeWaitsAsync(
                        broadcasterId,
                        responseKey,
                        variables,
                        CancellationToken.None
                    )
            )
        );

        return Task.CompletedTask;
    }

    private async Task RunAsync(
        Guid broadcasterId,
        string responseKey,
        Func<IEventResponseExecutor, Task> run
    )
    {
        try
        {
            await using AsyncServiceScope scope = scopeFactory.CreateAsyncScope();
            IEventResponseExecutor executor =
                scope.ServiceProvider.GetRequiredService<IEventResponseExecutor>();
            await run(executor);
        }
        catch (Exception ex)
        {
            logger.LogError(
                ex,
                "The {ResponseKey} response for {BroadcasterId} failed",
                responseKey,
                broadcasterId
            );
        }
    }
}
