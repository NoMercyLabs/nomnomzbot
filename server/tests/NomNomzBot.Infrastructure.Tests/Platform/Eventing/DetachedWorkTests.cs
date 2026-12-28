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
using Microsoft.Extensions.Logging.Abstractions;
using NomNomzBot.Infrastructure.Platform.Eventing;

namespace NomNomzBot.Infrastructure.Tests.Platform.Eventing;

public sealed class DetachedWorkTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_stop_or_a_dispose_ends_only_after_running_work_ended(bool dispose)
    {
        DetachedWork detached = new(NullLogger<DetachedWork>.Instance);
        TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        bool finished = false;
        _ = detached.Run(async first =>
        {
            await release.Task;
            // Work that starts more work: the end waits for that too.
            _ = detached.Run(async stopping =>
            {
                await Task.Delay(50, stopping);
                finished = true;
            });
        });

        Task end = dispose switch
        {
            true => detached.DisposeAsync().AsTask(),
            false => detached.StopAsync(CancellationToken.None),
        };

        end.IsCompleted.Should().BeFalse("the work has not ended yet");
        release.SetResult();
        await end.WaitAsync(TimeSpan.FromSeconds(5));
        finished.Should().BeTrue();
    }

    [Fact]
    public async Task A_synchronous_dispose_cancels_running_work()
    {
        DetachedWork detached = new(NullLogger<DetachedWork>.Instance);
        Task work = detached.Run(stopping => Task.Delay(Timeout.InfiniteTimeSpan, stopping));

        detached.Dispose();

        await work.WaitAsync(TimeSpan.FromSeconds(5));
        work.IsCompletedSuccessfully.Should().BeTrue();
    }

    [Fact]
    public async Task Work_that_runs_now_has_started_on_return_and_a_stop_waits_for_it()
    {
        DetachedWork detached = new(NullLogger<DetachedWork>.Instance);
        TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        bool started = false;

        _ = detached.RunNow(async _ =>
        {
            started = true;
            await release.Task;
        });

        started.Should().BeTrue("it runs on the calling thread up to its first wait");
        Task stop = detached.StopAsync(CancellationToken.None);
        stop.IsCompleted.Should().BeFalse("the work has not ended yet");
        release.SetResult();
        await stop.WaitAsync(TimeSpan.FromSeconds(5));
    }

    [Fact]
    public async Task Failing_work_does_not_fail_the_one_who_waits_for_it()
    {
        DetachedWork detached = new(NullLogger<DetachedWork>.Instance);

        Task work = detached.Run(_ => throw new InvalidOperationException("broken"));

        await work.WaitAsync(TimeSpan.FromSeconds(5));
        work.IsCompletedSuccessfully.Should().BeTrue();
    }
}
