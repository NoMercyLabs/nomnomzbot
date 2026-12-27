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
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Time.Testing;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Gdpr;
using NomNomzBot.Domain.Commands.Entities;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Infrastructure.Identity;
using NomNomzBot.Infrastructure.Platform.Pipeline;

namespace NomNomzBot.Infrastructure.Tests.Identity;

/// <summary>The runs that end while the erasure of their person is still open.</summary>
public sealed partial class ErasurePipelineRunTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_run_neither_parks_nor_writes_its_person_while_their_erasure_is_open(
        bool isRunAgain
    )
    {
        using SharedPlatformIdFixture people = await SharedPlatformIdFixture.CreateAsync();
        await SeedStepsAsync(people, SharedPlatformIdFixture.Channel, Pause);
        PipelineOutcome? outcome = null;
        PipelineExecution? row = null;
        ErasureService erasure = people.Erasure(
            TimeProvider.System,
            new DuringErasure(async () =>
            {
                outcome = (await EngineOver(people).ExecuteAsync(TwitchRequest())).Outcome;
                row = await HistoryRowAsync(people);
            })
        );

        Result<ErasureRequestDto> erased = isRunAgain switch
        {
            true => await erasure.RetryErasureAsync(
                await SeedRequestAsync(people, ErasureRequestStatus.Failed, TimeSpan.FromDays(1))
            ),
            false => await erasure.RequestErasureAsync(
                new(people.TwitchPerson, null, "self_service", "deployment")
            ),
        };

        erased.IsSuccess.Should().BeTrue(erased.ErrorMessage);
        outcome.Should().Be(PipelineOutcome.Cancelled);
        (row?.Status, row?.TriggeredByUserId, row?.StepLogsJson)
            .Should()
            .Be(("cancelled", null, null));
        (await WaitingRowsAsync(people)).Should().BeEmpty();
    }

    [Theory]
    [InlineData(9, PipelineOutcome.Cancelled)]
    [InlineData(10, PipelineOutcome.Suspended)]
    public async Task An_erasure_that_hangs_stops_runs_from_waiting_for_ten_minutes_at_most(
        int minutes,
        PipelineOutcome expected
    )
    {
        using SharedPlatformIdFixture people = await SharedPlatformIdFixture.CreateAsync();
        await SeedStepsAsync(people, SharedPlatformIdFixture.Channel, Pause);
        await SeedRequestAsync(people, ErasureRequestStatus.Running, TimeSpan.FromMinutes(minutes));

        PipelineExecutionResult result = await EngineOver(people).ExecuteAsync(TwitchRequest());

        result.Outcome.Should().Be(expected);
    }

    [Fact]
    public async Task A_resume_that_ends_while_the_erasure_is_open_writes_nothing_back()
    {
        using SharedPlatformIdFixture people = await SharedPlatformIdFixture.CreateAsync();
        await SeedStepsAsync(people, SharedPlatformIdFixture.Channel, Pause, NameSomebody);
        PipelineEngine engine = EngineOver(people);
        PipelineExecutionResult parked = await engine.ExecuteAsync(TwitchRequest());
        PipelineOutcome? resumed = null;

        await EraseAsync(
            people,
            TimeProvider.System,
            new DuringErasure(async () =>
                resumed = (await engine.ResumeAsync(parked.SuspendedRunStateId!.Value)).Outcome
            )
        );

        resumed.Should().Be(PipelineOutcome.Cancelled);
        PipelineRunState row = (await WaitingRowsAsync(people)).Single();
        (row.Status, row.TriggeredByDisplayName, row.VariablesJson)
            .Should()
            .Be(("cancelled", PersonTableEraser.ErasedDisplayName, "{}"));
    }

    [Fact]
    public async Task An_erasure_is_dated_after_its_last_write_so_a_run_that_began_during_it_sees_it()
    {
        using SharedPlatformIdFixture people = await SharedPlatformIdFixture.CreateAsync();
        await SeedStepsAsync(people, SharedPlatformIdFixture.Channel, Pause);
        await EngineOver(people).ExecuteAsync(TwitchRequest());
        FakeTimeProvider clock = new(TimeProvider.System.GetUtcNow())
        {
            AutoAdvanceAmount = TimeSpan.FromSeconds(1),
        };

        await EraseAsync(people, clock);

        DateTime? completedAt = (
            await people.Db.ErasureRequests.AsNoTracking().SingleAsync()
        ).CompletedAt;
        DateTimeOffset? written = (await WaitingRowsAsync(people)).Single().CompletedAt;
        completedAt.Should().BeAfter(written!.Value.UtcDateTime);
    }

    /// <summary>A request that got this status <paramref name="age"/> ago.</summary>
    private static async Task<Guid> SeedRequestAsync(
        SharedPlatformIdFixture people,
        string status,
        TimeSpan age
    )
    {
        DateTime since = DateTime.UtcNow - age;
        ErasureRequest request = new()
        {
            SubjectUserId = people.TwitchPerson,
            SubjectIdHash = "hash",
            RequestType = "erasure",
            RequestedBy = "self_service",
            Scope = "deployment",
            Status = status,
            RequestedAt = since,
        };
        people.Db.ErasureRequests.Add(request);
        await people.Db.SaveChangesAsync();
        await people.Db.ErasureRequests.ExecuteUpdateAsync(update =>
            update.SetProperty(row => row.UpdatedAt, since)
        );
        return request.Id;
    }

    /// <summary>Runs the test's work while the request is open and nothing is erased yet.</summary>
    private sealed class DuringErasure(Func<Task> work) : IPersonLiveWork
    {
        public string Table => "PipelineExecutions";

        public Task<int> CountAsync(Guid personId, CancellationToken cancellationToken) =>
            Task.FromResult(0);

        public async Task<int> StopAsync(Guid personId, CancellationToken cancellationToken)
        {
            await work();
            return 0;
        }
    }
}
