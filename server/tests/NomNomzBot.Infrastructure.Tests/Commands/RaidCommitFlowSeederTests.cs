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
using NomNomzBot.Domain.Commands.Entities;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Infrastructure.Content.Commands;
using NomNomzBot.Infrastructure.Tests.Content;

namespace NomNomzBot.Infrastructure.Tests.Commands;

/// <summary>
/// The <c>channel.raid.out</c> reactive commit flow: stop the stream, pause the music, confirm the
/// raid in chat — fired by Twitch's own raid-out signal instead of a guessed elapsed-time offset.
/// The critical regression these tests guard: <c>EventResponseExecutor.RunPipelineAsync</c> executes
/// <c>Pipeline.GraphJsonCache</c>, not <c>PipelineSteps</c> directly — an empty cache runs zero steps
/// silently, which is exactly the bug an earlier draft of <see cref="RaidCommitFlowSeeder"/> shipped
/// with (caught before any live test, but the failure mode has no other guard).
/// </summary>
public sealed class RaidCommitFlowSeederTests
{
    private static readonly Guid Tenant = Guid.Parse("019f4b00-4444-7000-8000-000000000001");
    private const string EventType = "channel.raid.out";

    private static (RaidCommitFlowSeeder Seeder, SeedTestDbContext Db) Build()
    {
        SeedTestDbContext db = SeedTestDbContext.New();
        db.Channels.Add(
            new Channel
            {
                Id = Tenant,
                OwnerUserId = Tenant,
                Name = "raid-commit-test-channel",
                NameNormalized = "raid-commit-test-channel",
            }
        );
        db.SaveChanges();
        return (new RaidCommitFlowSeeder(db), db);
    }

    private static EventResponse UntouchedStub(Guid tenant) =>
        new()
        {
            Id = Guid.CreateVersion7(),
            BroadcasterId = tenant,
            EventType = EventType,
            ResponseType = "chat_message",
            Message = null,
            IsEnabled = false,
            FollowsPlatformDefault = true,
        };

    [Fact]
    public async Task A_new_channels_flow_stops_following_the_platform_default_so_it_runs()
    {
        (RaidCommitFlowSeeder seeder, SeedTestDbContext db) = Build();
        db.EventResponses.Add(UntouchedStub(Tenant));
        db.SaveChanges();

        await seeder.SeedNewChannelAsync(Tenant);

        EventResponse response = db.EventResponses.Single(r => r.EventType == EventType);
        response.PipelineId.Should().NotBeNull();
        response.FollowsPlatformDefault.Should().BeFalse();
    }

    private static List<PipelineStep> StepsOf(SeedTestDbContext db, Guid pipelineId) =>
        db.PipelineSteps.Where(s => s.PipelineId == pipelineId).OrderBy(s => s.Order).ToList();

    [Fact]
    public async Task An_untouched_default_stub_gets_wired_to_a_built_pipeline()
    {
        (RaidCommitFlowSeeder seeder, SeedTestDbContext db) = Build();
        db.EventResponses.Add(UntouchedStub(Tenant));
        db.SaveChanges();

        await seeder.SeedAsync(Tenant);

        EventResponse response = db.EventResponses.Single(r => r.BroadcasterId == Tenant);
        response.ResponseType.Should().Be("pipeline");
        response.IsEnabled.Should().BeTrue();
        response.PipelineId.Should().NotBeNull();

        Pipeline pipeline = db.Pipelines.Single(p => p.Id == response.PipelineId);
        pipeline.IsEnabled.Should().BeTrue();
    }

    /// <summary>
    /// The exact bug caught before any live test: <c>EventResponseExecutor</c> executes the pipeline's
    /// <see cref="Pipeline.GraphJsonCache"/>, never its <see cref="PipelineStep"/> rows directly. A
    /// seeder that inserts steps but forgets to build the cache produces a pipeline that silently runs
    /// zero actions — the raid confirmation, stream stop, and music pause would just never happen.
    /// </summary>
    [Fact]
    public async Task The_wired_pipelines_graph_cache_is_actually_populated_not_left_empty()
    {
        (RaidCommitFlowSeeder seeder, SeedTestDbContext db) = Build();
        db.EventResponses.Add(UntouchedStub(Tenant));
        db.SaveChanges();

        await seeder.SeedAsync(Tenant);

        Guid pipelineId = db
            .EventResponses.Single(r => r.BroadcasterId == Tenant)
            .PipelineId!.Value;
        string? cache = db.Pipelines.Single(p => p.Id == pipelineId).GraphJsonCache;

        cache.Should().NotBeNullOrWhiteSpace();
        cache.Should().NotBe("{}");
        cache.Should().Contain("obs_streaming");
    }

    [Fact]
    public async Task The_stream_stops_and_music_pauses_before_the_raid_is_confirmed_in_chat()
    {
        (RaidCommitFlowSeeder seeder, SeedTestDbContext db) = Build();
        db.EventResponses.Add(UntouchedStub(Tenant));
        db.SaveChanges();

        await seeder.SeedAsync(Tenant);

        Guid pipelineId = db
            .EventResponses.Single(r => r.BroadcasterId == Tenant)
            .PipelineId!.Value;
        List<PipelineStep> steps = StepsOf(db, pipelineId);

        steps.Should().HaveCount(3);
        steps[0].ActionType.Should().Be("obs_streaming");
        steps[1].ActionType.Should().Be("music_pause");
        steps[2].ActionType.Should().Be("announce");
    }

    /// <summary>
    /// The recap fires when the raid STARTS (<see cref="RaidStartFlowSeeder"/>) and covers the stream up to
    /// the !raid command. At the raid-out signal the window would run on past the command, so the commit
    /// flow carries no recap step.
    /// </summary>
    [Fact]
    public async Task The_commit_flow_carries_no_recap_step()
    {
        (RaidCommitFlowSeeder seeder, SeedTestDbContext db) = Build();
        db.EventResponses.Add(UntouchedStub(Tenant));
        db.SaveChanges();

        await seeder.SeedAsync(Tenant);

        Guid pipelineId = db
            .EventResponses.Single(r => r.BroadcasterId == Tenant)
            .PipelineId!.Value;

        StepsOf(db, pipelineId).Should().NotContain(s => s.ActionType == "show_raid_recap");
        db.Pipelines.Single(p => p.Id == pipelineId)
            .GraphJsonCache.Should()
            .NotContain("show_raid_recap");
    }

    private static Guid AddPipelineWith(
        SeedTestDbContext db,
        params (string Type, string Config, bool ContinueOnError)[] steps
    )
    {
        Guid pipelineId = Guid.CreateVersion7();
        int order = 0;
        List<PipelineStep> rows =
        [
            .. steps.Select(s => new PipelineStep
            {
                Id = Guid.CreateVersion7(),
                PipelineId = pipelineId,
                BroadcasterId = Tenant,
                ActionType = s.Type,
                ConfigJson = s.Config,
                ContinueOnError = s.ContinueOnError,
                Order = order++,
                IsEnabled = true,
            }),
        ];
        db.Pipelines.Add(
            new()
            {
                Id = pipelineId,
                BroadcasterId = Tenant,
                Name = "Raid committed",
                TriggerKind = "event",
                IsEnabled = true,
                GraphJsonCache = Infrastructure.Commands.PipelineGraphBuilder.BuildGraphJson(rows),
            }
        );
        db.PipelineSteps.AddRange(rows);
        db.EventResponses.Add(
            new()
            {
                Id = Guid.CreateVersion7(),
                BroadcasterId = Tenant,
                EventType = EventType,
                ResponseType = "pipeline",
                PipelineId = pipelineId,
                IsEnabled = true,
            }
        );
        db.SaveChanges();
        return pipelineId;
    }

    [Fact]
    public async Task A_customized_pipeline_is_left_unchanged_and_gets_no_recap_step()
    {
        (RaidCommitFlowSeeder seeder, SeedTestDbContext db) = Build();
        Guid pipelineId = AddPipelineWith(
            db,
            ("obs_streaming", """{"action":"stop"}""", true),
            ("music_pause", "{}", true),
            ("announce", """{"message":"my own raid line"}""", false)
        );
        string? cacheBefore = db.Pipelines.Single(p => p.Id == pipelineId).GraphJsonCache;

        await seeder.SeedAsync(Tenant);

        StepsOf(db, pipelineId)
            .Select(s => s.ActionType)
            .Should()
            .Equal("obs_streaming", "music_pause", "announce");
        db.Pipelines.Single(p => p.Id == pipelineId).GraphJsonCache.Should().Be(cacheBefore);
    }

    /// <summary>
    /// The old bot confirmed a raid with a chat ANNOUNCEMENT carrying the raided channel's link, not a
    /// plain line. <c>OutgoingRaidAlertHandler</c> seeds <c>{user.name}</c> with the target's login.
    /// </summary>
    [Fact]
    public async Task The_raid_confirmation_is_an_announcement_carrying_the_twitch_link()
    {
        (RaidCommitFlowSeeder seeder, SeedTestDbContext db) = Build();
        db.EventResponses.Add(UntouchedStub(Tenant));
        db.SaveChanges();

        await seeder.SeedAsync(Tenant);

        Guid pipelineId = db
            .EventResponses.Single(r => r.BroadcasterId == Tenant)
            .PipelineId!.Value;
        PipelineStep confirm = StepsOf(db, pipelineId).Last();

        confirm.ActionType.Should().Be("announce");
        confirm
            .ConfigJson.Should()
            .Contain("We have raided out to https://twitch.tv/{user.name}, See you there!");
        db.Pipelines.Single(p => p.Id == pipelineId)
            .GraphJsonCache.Should()
            .Contain("https://twitch.tv/{user.name}");
    }

    /// <summary>
    /// A channel already wired to a built pipeline keeps it as-is, so a pipeline seeded earlier with the
    /// old plain send_message line is not rewritten by this change.
    /// </summary>
    [Fact]
    public async Task A_pipeline_seeded_earlier_with_the_old_send_message_line_is_not_rewritten()
    {
        (RaidCommitFlowSeeder seeder, SeedTestDbContext db) = Build();
        Guid pipelineId = Guid.CreateVersion7();
        db.Pipelines.Add(
            new()
            {
                Id = pipelineId,
                BroadcasterId = Tenant,
                Name = "Raid committed",
                TriggerKind = "event",
                IsEnabled = true,
                GraphJsonCache = "{}",
            }
        );
        db.PipelineSteps.Add(
            new()
            {
                Id = Guid.CreateVersion7(),
                PipelineId = pipelineId,
                BroadcasterId = Tenant,
                ActionType = "send_message",
                ConfigJson = """{"message":"We've raided out to {user}! Thanks for joining!"}""",
                Order = 0,
                IsEnabled = true,
            }
        );
        db.EventResponses.Add(
            new()
            {
                Id = Guid.CreateVersion7(),
                BroadcasterId = Tenant,
                EventType = EventType,
                ResponseType = "pipeline",
                PipelineId = pipelineId,
                IsEnabled = true,
            }
        );
        db.SaveChanges();

        await seeder.SeedAsync(Tenant);

        PipelineStep only = db.PipelineSteps.Single();
        only.ActionType.Should().Be("send_message");
        only.ConfigJson.Should().Contain("Thanks for joining");
        db.Pipelines.Should().ContainSingle();
    }

    [Fact]
    public async Task Stopping_the_stream_and_pausing_the_music_each_continue_on_error_independently()
    {
        (RaidCommitFlowSeeder seeder, SeedTestDbContext db) = Build();
        db.EventResponses.Add(UntouchedStub(Tenant));
        db.SaveChanges();

        await seeder.SeedAsync(Tenant);

        Guid pipelineId = db
            .EventResponses.Single(r => r.BroadcasterId == Tenant)
            .PipelineId!.Value;
        List<PipelineStep> steps = StepsOf(db, pipelineId);

        steps.Single(s => s.ActionType == "obs_streaming").ContinueOnError.Should().BeTrue();
        steps.Single(s => s.ActionType == "music_pause").ContinueOnError.Should().BeTrue();
    }

    [Fact]
    public async Task A_response_already_wired_to_a_built_pipeline_is_never_touched_again()
    {
        (RaidCommitFlowSeeder seeder, SeedTestDbContext db) = Build();
        db.EventResponses.Add(UntouchedStub(Tenant));
        db.SaveChanges();
        await seeder.SeedAsync(Tenant);

        Guid pipelineIdAfterFirstSeed = db
            .EventResponses.Single(r => r.BroadcasterId == Tenant)
            .PipelineId!.Value;
        int stepCountAfterFirstSeed = db.PipelineSteps.Count();

        await seeder.SeedAsync(Tenant);

        db.EventResponses.Single(r => r.BroadcasterId == Tenant)
            .PipelineId.Should()
            .Be(pipelineIdAfterFirstSeed, "a re-seed must never rewire an already-built response");
        db.PipelineSteps.Count().Should().Be(stepCountAfterFirstSeed);
    }

    /// <summary>
    /// Matches the exact state found live on the owner's channel: the legacy bot had hard-coded a
    /// "We have raided out to..." chat message directly onto this event response, with no pipeline.
    /// That customization is the streamer's own and must never be overwritten by the seeder.
    /// </summary>
    [Fact]
    public async Task A_response_carrying_a_non_empty_chat_message_is_left_completely_alone()
    {
        (RaidCommitFlowSeeder seeder, SeedTestDbContext db) = Build();
        db.EventResponses.Add(
            new EventResponse
            {
                Id = Guid.CreateVersion7(),
                BroadcasterId = Tenant,
                EventType = EventType,
                ResponseType = "chat_message",
                Message = "We have raided out to {user}!",
                IsEnabled = true,
            }
        );
        db.SaveChanges();

        await seeder.SeedAsync(Tenant);

        EventResponse response = db.EventResponses.Single(r => r.BroadcasterId == Tenant);
        response.ResponseType.Should().Be("chat_message");
        response.Message.Should().Be("We have raided out to {user}!");
        response.PipelineId.Should().BeNull();
        db.Pipelines.Should().BeEmpty();
    }

    [Fact]
    public async Task A_response_for_a_different_event_type_is_never_touched()
    {
        (RaidCommitFlowSeeder seeder, SeedTestDbContext db) = Build();
        db.EventResponses.Add(
            new EventResponse
            {
                Id = Guid.CreateVersion7(),
                BroadcasterId = Tenant,
                EventType = "channel.follow",
                ResponseType = "chat_message",
                Message = null,
                IsEnabled = false,
            }
        );
        db.SaveChanges();

        await seeder.SeedAsync(Tenant);

        db.EventResponses.Single().ResponseType.Should().Be("chat_message");
        db.EventResponses.Single().PipelineId.Should().BeNull();
        db.Pipelines.Should().BeEmpty();
    }
}
