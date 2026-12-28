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
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.CustomCode;
using NomNomzBot.Infrastructure.Platform.Auth;
using NomNomzBot.Infrastructure.Platform.Persistence;

namespace NomNomzBot.Infrastructure.Tests.Platform.Pipeline;

/// <summary>
/// A test run started with the linked YouTube channel open. The pipelines are the main channel's, so the run
/// finds them there, and never those of another streamer.
/// </summary>
public sealed class LinkedChannelTestRunTests : IDisposable
{
    private readonly LinkedChannelsDatabase _database = new();

    public void Dispose() => _database.Dispose();

    [Fact]
    public async Task A_test_run_with_the_linked_channel_open_runs_the_pipeline_of_the_main_channel()
    {
        Guid pipeline = await SavePipelineAsync(LinkedChannelsDatabase.Twitch);

        Result<TestRunResultDto> run = await RunWithYouTubeOpenAsync(pipeline);

        run.IsSuccess.Should().BeTrue(run.ErrorMessage);
        run.Value.Success.Should().BeTrue();
        run.Value.ChatOutput.Should().Equal("from the main channel");
    }

    [Fact]
    public async Task A_test_run_does_not_find_the_pipeline_of_another_streamer()
    {
        Guid pipeline = await SavePipelineAsync(LinkedChannelsDatabase.UnlinkedYouTube);

        Result<TestRunResultDto> run = await RunWithYouTubeOpenAsync(pipeline);

        run.ErrorCode.Should().Be("NOT_FOUND");
    }

    [Fact]
    public async Task A_test_run_does_not_find_a_deleted_pipeline_of_the_main_channel()
    {
        Guid pipeline = await SavePipelineAsync(LinkedChannelsDatabase.Twitch, DateTime.UtcNow);

        Result<TestRunResultDto> run = await RunWithYouTubeOpenAsync(pipeline);

        run.ErrorCode.Should().Be("NOT_FOUND");
    }

    private async Task<Result<TestRunResultDto>> RunWithYouTubeOpenAsync(Guid pipeline)
    {
        CurrentTenantService tenant = new();
        tenant.SetTenant(LinkedChannelsDatabase.YouTube);
        await using AppDbContext db = _database.NewRequestContext(tenant);
        return await PipelineTestRunServiceTests
            .Build(db, tenant)
            .Sut.RunAsync(pipeline, new(new Dictionary<string, string>()));
    }

    private async Task<Guid> SavePipelineAsync(Guid channel, DateTime? deletedAt = null)
    {
        Guid id = Guid.CreateVersion7();
        await using AppDbContext db = _database.NewContext();
        db.Pipelines.Add(
            new()
            {
                Id = id,
                BroadcasterId = channel,
                Name = "greeting",
                IsEnabled = true,
                DeletedAt = deletedAt,
                GraphJsonCache = """
                {"steps":[{"action":{"type":"send_message","message":"from the main channel"}}]}
                """,
            }
        );
        await db.SaveChangesAsync();
        return id;
    }
}
