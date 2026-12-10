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
using NomNomzBot.Application.Abstractions.Auth;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Domain.Commands.Entities;
using NomNomzBot.Domain.CustomCode.Entities;
using NomNomzBot.Domain.Webhooks.Entities;
using NomNomzBot.Infrastructure.CustomCode;
using NomNomzBot.Infrastructure.DevPlatform;
using NomNomzBot.Infrastructure.Tests.Consequences;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.CustomCode;

/// <summary>
/// The editor types a script for the triggers that really run it: the resolver follows script -> run_code step ->
/// pipeline -> the command, the event response and the pipeline trigger rows that start that pipeline. Another
/// channel's pipeline never counts, and a script no pipeline runs has no triggers.
/// </summary>
public sealed class CodeScriptTriggerResolverTests
{
    private static readonly Guid Channel = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid OtherChannel = Guid.Parse("22222222-2222-2222-2222-222222222222");

    private static CodeScriptTriggerResolver Build(BlastRadiusTestDbContext db)
    {
        ICurrentTenantService tenant = Substitute.For<ICurrentTenantService>();
        tenant.BroadcasterId.Returns(Channel);
        return new CodeScriptTriggerResolver(db, tenant);
    }

    private static Pipeline NewPipeline(Guid broadcaster, string name) =>
        new()
        {
            Id = Guid.CreateVersion7(),
            BroadcasterId = broadcaster,
            Name = name,
        };

    private static PipelineStep RunCode(Guid broadcaster, Guid pipelineId, Guid scriptId) =>
        new()
        {
            Id = Guid.CreateVersion7(),
            BroadcasterId = broadcaster,
            PipelineId = pipelineId,
            ActionType = "run_code",
            ConfigJson = "{}",
            CodeScriptId = scriptId,
            Order = 0,
        };

    private static CodeScript NewScript(Guid broadcaster, string name) =>
        new() { BroadcasterId = broadcaster, Name = name };

    private static Command NewCommand(Guid broadcaster, Guid pipelineId, string name) =>
        new()
        {
            Id = Guid.CreateVersion7(),
            BroadcasterId = broadcaster,
            Name = name,
            NameNormalized = name,
            PipelineId = pipelineId,
        };

    private static EventResponse NewEventResponse(
        Guid broadcaster,
        Guid pipelineId,
        string eventType
    ) =>
        new()
        {
            Id = Guid.CreateVersion7(),
            BroadcasterId = broadcaster,
            EventType = eventType,
            ResponseType = "pipeline",
            PipelineId = pipelineId,
        };

    private static PipelineTrigger NewTrigger(
        Guid pipelineId,
        string kind,
        string configJson,
        int order
    ) =>
        new()
        {
            Id = Guid.CreateVersion7(),
            BroadcasterId = Channel,
            PipelineId = pipelineId,
            Kind = kind,
            ConfigJson = configJson,
            Order = order,
        };

    private static async Task SeedChannelsAsync(BlastRadiusTestDbContext db)
    {
        foreach (
            (Guid id, string name) in new[] { (Channel, "streamer"), (OtherChannel, "someone") }
        )
        {
            db.Channels.Add(
                new()
                {
                    Id = id,
                    OwnerUserId = Guid.CreateVersion7(),
                    TwitchChannelId = id.ToString(),
                    Name = name,
                    NameNormalized = name,
                    OverlayToken = name + "-token",
                }
            );
        }
        await db.SaveChangesAsync();
    }

    [Fact]
    public async Task A_script_run_by_a_command_and_a_follow_response_has_both_trigger_keys()
    {
        using BlastRadiusSqliteTestDatabase database = BlastRadiusSqliteTestDatabase.Open();
        CodeScript script = NewScript(Channel, "greet");
        await using (BlastRadiusTestDbContext seed = database.NewContext())
        {
            await SeedChannelsAsync(seed);
            Pipeline viaCommand = NewPipeline(Channel, "hello");
            Pipeline viaFollow = NewPipeline(Channel, "thanks");
            seed.Pipelines.AddRange(viaCommand, viaFollow);
            seed.CodeScripts.Add(script);
            seed.PipelineSteps.AddRange(
                RunCode(Channel, viaCommand.Id, script.Id),
                RunCode(Channel, viaFollow.Id, script.Id)
            );
            seed.Commands.Add(NewCommand(Channel, viaCommand.Id, "hello"));
            seed.EventResponses.Add(NewEventResponse(Channel, viaFollow.Id, "channel.follow"));
            await seed.SaveChangesAsync();
        }

        await using BlastRadiusTestDbContext db = database.NewContext();
        Result<IReadOnlyList<string>> result = await Build(db)
            .GetTriggerKeysAsync(script.Id, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Equal("channel.follow", "command");
    }

    [Fact]
    public async Task A_script_run_by_a_timer_and_a_reward_has_both_trigger_keys()
    {
        using BlastRadiusSqliteTestDatabase database = BlastRadiusSqliteTestDatabase.Open();
        CodeScript script = NewScript(Channel, "hydrate");
        await using (BlastRadiusTestDbContext seed = database.NewContext())
        {
            await SeedChannelsAsync(seed);
            Pipeline viaTimer = NewPipeline(Channel, "every-hour");
            Pipeline viaReward = NewPipeline(Channel, "on-redeem");
            Pipeline viaDisabled = NewPipeline(Channel, "switched-off");
            seed.Pipelines.AddRange(viaTimer, viaReward, viaDisabled);
            seed.CodeScripts.Add(script);
            seed.PipelineSteps.AddRange(
                RunCode(Channel, viaTimer.Id, script.Id),
                RunCode(Channel, viaReward.Id, script.Id),
                RunCode(Channel, viaDisabled.Id, script.Id)
            );
            seed.Timers.Add(
                new()
                {
                    Id = Guid.CreateVersion7(),
                    BroadcasterId = Channel,
                    Name = "hydrate",
                    PipelineId = viaTimer.Id,
                }
            );
            seed.Rewards.AddRange(
                new()
                {
                    Id = Guid.CreateVersion7(),
                    BroadcasterId = Channel,
                    Title = "Hydrate",
                    PipelineId = viaReward.Id,
                },
                new()
                {
                    Id = Guid.CreateVersion7(),
                    BroadcasterId = Channel,
                    Title = "Old reward",
                    PipelineId = viaDisabled.Id,
                    IsEnabled = false,
                }
            );
            await seed.SaveChangesAsync();
        }

        await using BlastRadiusTestDbContext db = database.NewContext();
        Result<IReadOnlyList<string>> result = await Build(db)
            .GetTriggerKeysAsync(script.Id, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Equal("channel.channel_points_custom_reward_redemption.add", "timer");
    }

    [Fact]
    public async Task A_script_run_by_an_enabled_webhook_endpoint_has_the_webhook_key()
    {
        using BlastRadiusSqliteTestDatabase database = BlastRadiusSqliteTestDatabase.Open();
        CodeScript script = NewScript(Channel, "on-order");
        CodeScript unused = NewScript(Channel, "on-old-order");
        await using (BlastRadiusTestDbContext seed = database.NewContext())
        {
            await SeedChannelsAsync(seed);
            Pipeline viaWebhook = NewPipeline(Channel, "order-placed");
            Pipeline viaDisabled = NewPipeline(Channel, "old-shop");
            seed.Pipelines.AddRange(viaWebhook, viaDisabled);
            seed.CodeScripts.AddRange(script, unused);
            seed.PipelineSteps.AddRange(
                RunCode(Channel, viaWebhook.Id, script.Id),
                RunCode(Channel, viaDisabled.Id, unused.Id)
            );
            seed.InboundWebhookEndpoints.AddRange(
                NewWebhook(viaWebhook.Id, isEnabled: true),
                NewWebhook(viaDisabled.Id, isEnabled: false)
            );
            await seed.SaveChangesAsync();
        }

        await using BlastRadiusTestDbContext db = database.NewContext();
        CodeScriptTriggerResolver resolver = Build(db);

        (await resolver.GetTriggerKeysAsync(script.Id, CancellationToken.None))
            .Value.Should()
            .Equal("webhook");
        (await resolver.GetTriggerKeysAsync(unused.Id, CancellationToken.None))
            .Value.Should()
            .BeEmpty();
    }

    private static InboundWebhookEndpoint NewWebhook(Guid pipelineId, bool isEnabled) =>
        new()
        {
            BroadcasterId = Channel,
            Name = "Shop",
            Token = Guid.CreateVersion7().ToString("N"),
            VerificationSecretEnvelope = "sealed",
            EncryptionKeyId = Guid.CreateVersion7(),
            TargetPipelineId = pipelineId,
            IsEnabled = isEnabled,
        };

    private static ChatTrigger NewChatTrigger(Guid pipelineId, bool isEnabled) =>
        new()
        {
            Id = Guid.CreateVersion7(),
            BroadcasterId = Channel,
            Pattern = "hello",
            PipelineId = pipelineId,
            IsEnabled = isEnabled,
        };

    [Fact]
    public async Task A_script_run_by_an_enabled_chat_trigger_has_the_chat_variable_key()
    {
        using BlastRadiusSqliteTestDatabase database = BlastRadiusSqliteTestDatabase.Open();
        CodeScript script = NewScript(Channel, "on-hello");
        await using (BlastRadiusTestDbContext seed = database.NewContext())
        {
            await SeedChannelsAsync(seed);
            Pipeline pipeline = NewPipeline(Channel, "hello-trigger");
            seed.Pipelines.Add(pipeline);
            seed.CodeScripts.Add(script);
            seed.PipelineSteps.Add(RunCode(Channel, pipeline.Id, script.Id));
            seed.ChatTriggers.Add(NewChatTrigger(pipeline.Id, isEnabled: true));
            await seed.SaveChangesAsync();
        }

        await using BlastRadiusTestDbContext db = database.NewContext();
        Result<IReadOnlyList<string>> result = await Build(db)
            .GetTriggerKeysAsync(script.Id, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Equal(ChatCommandVariableKeys.Trigger);
    }

    [Fact]
    public async Task A_script_run_only_by_a_disabled_chat_trigger_has_no_trigger_keys()
    {
        using BlastRadiusSqliteTestDatabase database = BlastRadiusSqliteTestDatabase.Open();
        CodeScript script = NewScript(Channel, "on-old-hello");
        await using (BlastRadiusTestDbContext seed = database.NewContext())
        {
            await SeedChannelsAsync(seed);
            Pipeline pipeline = NewPipeline(Channel, "old-hello-trigger");
            seed.Pipelines.Add(pipeline);
            seed.CodeScripts.Add(script);
            seed.PipelineSteps.Add(RunCode(Channel, pipeline.Id, script.Id));
            seed.ChatTriggers.Add(NewChatTrigger(pipeline.Id, isEnabled: false));
            await seed.SaveChangesAsync();
        }

        await using BlastRadiusTestDbContext db = database.NewContext();
        Result<IReadOnlyList<string>> result = await Build(db)
            .GetTriggerKeysAsync(script.Id, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().BeEmpty();
    }

    [Fact]
    public async Task A_pipeline_trigger_row_contributes_its_kind_key()
    {
        using BlastRadiusSqliteTestDatabase database = BlastRadiusSqliteTestDatabase.Open();
        CodeScript script = NewScript(Channel, "raid");
        await using (BlastRadiusTestDbContext seed = database.NewContext())
        {
            await SeedChannelsAsync(seed);
            Pipeline pipeline = NewPipeline(Channel, "raids");
            seed.Pipelines.Add(pipeline);
            seed.CodeScripts.Add(script);
            seed.PipelineSteps.Add(RunCode(Channel, pipeline.Id, script.Id));
            seed.PipelineTriggers.AddRange(
                NewTrigger(pipeline.Id, "event", """{"EventType":"channel.raid"}""", 0),
                NewTrigger(pipeline.Id, "command", """{"Name":"raid"}""", 1),
                NewTrigger(pipeline.Id, "timer", """{"TimerId":"x"}""", 2)
            );
            await seed.SaveChangesAsync();
        }

        await using BlastRadiusTestDbContext db = database.NewContext();
        Result<IReadOnlyList<string>> result = await Build(db)
            .GetTriggerKeysAsync(script.Id, CancellationToken.None);

        result.Value.Should().Equal("channel.raid", "command");
    }

    [Fact]
    public async Task Another_channels_pipeline_using_the_same_script_id_is_not_included()
    {
        using BlastRadiusSqliteTestDatabase database = BlastRadiusSqliteTestDatabase.Open();
        CodeScript script = NewScript(Channel, "greet");
        await using (BlastRadiusTestDbContext seed = database.NewContext())
        {
            await SeedChannelsAsync(seed);
            Pipeline mine = NewPipeline(Channel, "mine");
            Pipeline foreign = NewPipeline(OtherChannel, "theirs");
            seed.Pipelines.AddRange(mine, foreign);
            seed.CodeScripts.Add(script);
            seed.PipelineSteps.AddRange(
                RunCode(Channel, mine.Id, script.Id),
                RunCode(OtherChannel, foreign.Id, script.Id)
            );
            seed.EventResponses.Add(NewEventResponse(Channel, mine.Id, "channel.follow"));
            seed.EventResponses.Add(NewEventResponse(OtherChannel, foreign.Id, "channel.raid"));
            await seed.SaveChangesAsync();
        }

        await using BlastRadiusTestDbContext db = database.NewContext();
        Result<IReadOnlyList<string>> result = await Build(db)
            .GetTriggerKeysAsync(script.Id, CancellationToken.None);

        result.Value.Should().Equal("channel.follow");
    }

    private static PipelineStep RunPipeline(
        Guid broadcaster,
        Guid callerPipelineId,
        Guid targetPipelineId,
        string? mode
    ) =>
        new()
        {
            Id = Guid.CreateVersion7(),
            BroadcasterId = broadcaster,
            PipelineId = callerPipelineId,
            ActionType = "run_pipeline",
            ConfigJson = (mode is null) switch
            {
                true => $$"""{"pipeline":"{{targetPipelineId}}"}""",
                false => $$"""{"pipeline":"{{targetPipelineId}}","mode":"{{mode}}"}""",
            },
            Order = 0,
        };

    private static NomNomzBot.Domain.Commands.Entities.Timer NewTimer(Guid pipelineId) =>
        new()
        {
            Id = Guid.CreateVersion7(),
            BroadcasterId = Channel,
            Name = "tick",
            PipelineId = pipelineId,
        };

    [Theory]
    [InlineData(null, new[] { "command", "timer" })]
    [InlineData("inline", new[] { "command", "timer" })]
    [InlineData("detached", new[] { "timer" })]
    [InlineData("DETACHED", new[] { "timer" })]
    public async Task A_script_in_a_sub_pipeline_also_gets_the_keys_of_an_inline_caller(
        string? mode,
        string[] expected
    )
    {
        using BlastRadiusSqliteTestDatabase database = BlastRadiusSqliteTestDatabase.Open();
        CodeScript script = NewScript(Channel, "sub");
        await using (BlastRadiusTestDbContext seed = database.NewContext())
        {
            await SeedChannelsAsync(seed);
            Pipeline sub = NewPipeline(Channel, "sub");
            Pipeline caller = NewPipeline(Channel, "caller");
            seed.Pipelines.AddRange(sub, caller);
            seed.CodeScripts.Add(script);
            seed.PipelineSteps.AddRange(
                RunCode(Channel, sub.Id, script.Id),
                RunPipeline(Channel, caller.Id, sub.Id, mode)
            );
            seed.Timers.Add(NewTimer(sub.Id));
            seed.Commands.Add(NewCommand(Channel, caller.Id, "go"));
            await seed.SaveChangesAsync();
        }

        await using BlastRadiusTestDbContext db = database.NewContext();
        Result<IReadOnlyList<string>> result = await Build(db)
            .GetTriggerKeysAsync(script.Id, CancellationToken.None);

        result.Value.Should().Equal(expected);
    }

    [Fact]
    public async Task Callers_are_followed_transitively_and_a_call_cycle_ends()
    {
        using BlastRadiusSqliteTestDatabase database = BlastRadiusSqliteTestDatabase.Open();
        CodeScript script = NewScript(Channel, "deep");
        await using (BlastRadiusTestDbContext seed = database.NewContext())
        {
            await SeedChannelsAsync(seed);
            Pipeline a = NewPipeline(Channel, "a");
            Pipeline b = NewPipeline(Channel, "b");
            Pipeline c = NewPipeline(Channel, "c");
            seed.Pipelines.AddRange(a, b, c);
            seed.CodeScripts.Add(script);
            seed.PipelineSteps.AddRange(
                RunCode(Channel, a.Id, script.Id),
                RunPipeline(Channel, b.Id, a.Id, "inline"),
                RunPipeline(Channel, a.Id, b.Id, "inline"),
                RunPipeline(Channel, c.Id, b.Id, null)
            );
            seed.Timers.Add(NewTimer(a.Id));
            seed.EventResponses.Add(NewEventResponse(Channel, c.Id, "channel.follow"));
            await seed.SaveChangesAsync();
        }

        await using BlastRadiusTestDbContext db = database.NewContext();
        Result<IReadOnlyList<string>> result = await Build(db)
            .GetTriggerKeysAsync(script.Id, CancellationToken.None);

        result.Value.Should().Equal("channel.follow", "timer");
    }

    [Fact]
    public async Task Another_channels_inline_caller_adds_no_keys()
    {
        using BlastRadiusSqliteTestDatabase database = BlastRadiusSqliteTestDatabase.Open();
        CodeScript script = NewScript(Channel, "sub");
        await using (BlastRadiusTestDbContext seed = database.NewContext())
        {
            await SeedChannelsAsync(seed);
            Pipeline sub = NewPipeline(Channel, "sub");
            Pipeline foreign = NewPipeline(OtherChannel, "theirs");
            seed.Pipelines.AddRange(sub, foreign);
            seed.CodeScripts.Add(script);
            seed.PipelineSteps.AddRange(
                RunCode(Channel, sub.Id, script.Id),
                RunPipeline(OtherChannel, foreign.Id, sub.Id, "inline")
            );
            seed.Timers.Add(NewTimer(sub.Id));
            seed.EventResponses.Add(NewEventResponse(OtherChannel, foreign.Id, "channel.raid"));
            await seed.SaveChangesAsync();
        }

        await using BlastRadiusTestDbContext db = database.NewContext();
        Result<IReadOnlyList<string>> result = await Build(db)
            .GetTriggerKeysAsync(script.Id, CancellationToken.None);

        result.Value.Should().Equal("timer");
    }

    [Fact]
    public async Task A_script_no_pipeline_runs_has_no_trigger_keys()
    {
        using BlastRadiusSqliteTestDatabase database = BlastRadiusSqliteTestDatabase.Open();
        CodeScript script = NewScript(Channel, "lonely");
        await using (BlastRadiusTestDbContext seed = database.NewContext())
        {
            await SeedChannelsAsync(seed);
            seed.CodeScripts.Add(script);
            await seed.SaveChangesAsync();
        }

        await using BlastRadiusTestDbContext db = database.NewContext();
        Result<IReadOnlyList<string>> result = await Build(db)
            .GetTriggerKeysAsync(script.Id, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().BeEmpty();
    }

    [Fact]
    public async Task An_unknown_script_and_another_tenants_script_are_not_found()
    {
        using BlastRadiusSqliteTestDatabase database = BlastRadiusSqliteTestDatabase.Open();
        CodeScript foreign = NewScript(OtherChannel, "theirs");
        await using (BlastRadiusTestDbContext seed = database.NewContext())
        {
            await SeedChannelsAsync(seed);
            seed.CodeScripts.Add(foreign);
            await seed.SaveChangesAsync();
        }

        await using BlastRadiusTestDbContext db = database.NewContext();
        CodeScriptTriggerResolver sut = Build(db);

        Result<IReadOnlyList<string>> unknown = await sut.GetTriggerKeysAsync(
            Guid.CreateVersion7(),
            CancellationToken.None
        );
        Result<IReadOnlyList<string>> other = await sut.GetTriggerKeysAsync(
            foreign.Id,
            CancellationToken.None
        );

        unknown.ErrorCode.Should().Be("NOT_FOUND");
        other.ErrorCode.Should().Be("NOT_FOUND");
    }
}
