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

using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NomNomzBot.Application.Commands.Services;
using NomNomzBot.Infrastructure.Platform.Eventing;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Platform.Eventing;

/// <summary>
/// Owner, 2026-12-03: "when someone raids me, we get my music lowered and the eagle intro played, but the overlay
/// alert waits until that whole pipeline is finished, it should play together". The event bus runs an event's
/// handlers one after another, so the configured response must not hold the bus: it runs in its own scope
/// while the next handler (the overlay alert) goes on.
/// </summary>
public sealed class DetachedEventResponseRunnerTests
{
    private static readonly Guid Channel = Guid.Parse("0192a000-0000-7000-8000-0000000abc0e");

    [Fact]
    public async Task Start_returns_while_the_response_pipeline_is_still_running_and_the_response_still_completes()
    {
        TaskCompletionSource introPlaying = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource responseStarted = new(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        IEventResponseExecutor executor = Substitute.For<IEventResponseExecutor>();
        executor
            .ExecuteAsync(
                Channel,
                "channel.raid",
                "42",
                "Raider",
                Arg.Any<Dictionary<string, string>>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(_ =>
            {
                responseStarted.TrySetResult();
                return introPlaying.Task;
            });
        ServiceCollection services = new();
        services.AddScoped(_ => executor);
        await using ServiceProvider provider = services.BuildServiceProvider();
        DetachedEventResponseRunner runner = new(
            provider.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<DetachedEventResponseRunner>.Instance,
            new DetachedWork(NullLogger<DetachedWork>.Instance)
        );

        Task started = runner.Start(Channel, "channel.raid", "42", "Raider", new());

        started.IsCompleted.Should().BeTrue("the bus must reach the overlay alert at once");
        await responseStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Task pending = runner.Pending;
        pending.IsCompleted.Should().BeFalse("the intro is still playing");

        introPlaying.SetResult();
        await pending.WaitAsync(TimeSpan.FromSeconds(5));
    }

    [Fact]
    public async Task A_failing_response_is_logged_and_never_thrown_into_the_bus()
    {
        IEventResponseExecutor executor = Substitute.For<IEventResponseExecutor>();
        executor
            .ExecuteAsync(default, default!, default, default, default!)
            .ReturnsForAnyArgs(Task.FromException(new InvalidOperationException("pipeline broke")));
        ServiceCollection services = new();
        services.AddScoped(_ => executor);
        await using ServiceProvider provider = services.BuildServiceProvider();
        DetachedEventResponseRunner runner = new(
            provider.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<DetachedEventResponseRunner>.Instance,
            new DetachedWork(NullLogger<DetachedWork>.Instance)
        );

        await runner.Start(Channel, "channel.raid", "42", "Raider", new());

        Func<Task> wait = () => runner.Pending.WaitAsync(TimeSpan.FromSeconds(5));
        await wait.Should().NotThrowAsync();
        await executor
            .ReceivedWithAnyArgs(1)
            .ExecuteAsync(default, default!, default, default, default!);
    }
}
