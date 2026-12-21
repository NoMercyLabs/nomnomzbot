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
using Microsoft.Extensions.Time.Testing;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Notifications.Dtos;
using NomNomzBot.Domain.Commands.Entities;
using NomNomzBot.Infrastructure.Notifications;

namespace NomNomzBot.Infrastructure.Tests.Notifications;

/// <summary>
/// PE-01 changed what five kinds of saved pipeline parts do (a role check, a chance check, Not, a wait in a
/// plain pipeline, a switch or repeat on {name}). The owner of a channel that holds one is told once, through
/// the owner inbox, which pipelines now behave as they say. A dismissal is permanent.
/// </summary>
public sealed class PipelineChecksFixedSourceTests
{
    private static readonly Guid ChannelId = Guid.Parse("0192b000-0000-7000-8000-0000000000e1");
    private static readonly Guid OtherChannelId = Guid.Parse(
        "0192b000-0000-7000-8000-0000000000e2"
    );
    private static readonly DateTime Now = new(2026, 12, 21, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task EveryFaultKind_IsListedOnce_AndCleanOrForeignPipelinesAreNot()
    {
        await using ActionRequiredInboxServiceTestDbContext db =
            ActionRequiredInboxServiceTestDbContext.New();
        Pipeline role = Saved(ChannelId, "Mods only", Step("send_message"));
        role.Steps.First().Conditions.Add(Check(ChannelId, "user_role", negate: false));
        Pipeline chance = Saved(ChannelId, "Coin flip", Step("send_message"));
        chance.Steps.First().Conditions.Add(Check(ChannelId, "random", negate: false));
        Pipeline not = Saved(ChannelId, "Not a sub", Step("send_message"));
        not.Steps.First().Conditions.Add(Check(ChannelId, "comparison", negate: true));
        Pipeline wait = Saved(ChannelId, "Wait then thank", Step("wait_for_event"));
        Pipeline choice = Saved(
            ChannelId,
            "Pick by game",
            Block("switch", "{\"value\":\"{game}\"}")
        );
        Pipeline doubleBraces = Saved(
            ChannelId,
            "Pick right",
            Block("switch", "{\"value\":\"{{game}}\"}")
        );
        Pipeline clean = Saved(ChannelId, "Hello", Step("send_message"));
        clean.Steps.First().Conditions.Add(Check(ChannelId, "comparison", negate: false));
        Pipeline foreign = Saved(OtherChannelId, "Theirs", Step("wait_for_event"));
        Pipeline deleted = Saved(ChannelId, "Gone", Step("wait_for_event"));
        deleted.DeletedAt = Now;
        db.Pipelines.AddRange(
            role,
            chance,
            not,
            wait,
            choice,
            doubleBraces,
            clean,
            foreign,
            deleted
        );
        await db.SaveChangesAsync();
        ActionRequiredInboxService inbox = ActionRequiredInboxHarness.Create(
            db,
            new FakeTimeProvider(Now)
        );

        Result<List<ActionRequiredItemDto>> result = await inbox.GetItemsAsync(ChannelId);

        result.IsSuccess.Should().BeTrue();
        ActionRequiredItemDto item = result.Value.Should().ContainSingle().Subject;
        item.Id.Should().Be($"pipeline-checks-fixed:{ChannelId}");
        item.Kind.Should().Be("pipeline_checks_fixed");
        item.Severity.Should().Be("info");
        item.TitleKey.Should().Be("attention_pipeline_checks_fixed_title");
        item.MessageKey.Should().Be("attention_pipeline_checks_fixed_message");
        item.DeepLinkRoute.Should().Be("pipelines");
        item.DetectedAt.Should().Be(Now);
        item.Count.Should().Be(5);
        item.Parameters.Should()
            .Contain(
                "pipelineNames",
                "Coin flip, Mods only, Not a sub, Pick by game, Wait then thank"
            );
    }

    [Fact]
    public async Task AWaitInsideABlockPipeline_WasNeverBroken_AndIsNotListed()
    {
        await using ActionRequiredInboxServiceTestDbContext db =
            ActionRequiredInboxServiceTestDbContext.New();
        db.Pipelines.Add(Saved(ChannelId, "Tree wait", Block("if", "{}"), Step("wait_for_event")));
        await db.SaveChangesAsync();
        ActionRequiredInboxService inbox = ActionRequiredInboxHarness.Create(db);

        Result<List<ActionRequiredItemDto>> result = await inbox.GetItemsAsync(ChannelId);

        result.Value.Should().BeEmpty();
    }

    [Fact]
    public async Task ADismissedNotice_StaysGone()
    {
        await using ActionRequiredInboxServiceTestDbContext db =
            ActionRequiredInboxServiceTestDbContext.New();
        db.Pipelines.Add(Saved(ChannelId, "Wait then thank", Step("wait_for_event")));
        await db.SaveChangesAsync();
        ActionRequiredInboxService inbox = ActionRequiredInboxHarness.Create(db);

        Result<int> dismissed = await inbox.DismissAsync(
            ChannelId,
            ChannelId,
            [$"pipeline-checks-fixed:{ChannelId}"]
        );
        Result<List<ActionRequiredItemDto>> result = await inbox.GetItemsAsync(ChannelId);

        dismissed.Value.Should().Be(1);
        result.Value.Should().BeEmpty();
    }

    private static Pipeline Saved(Guid channelId, string name, params PipelineStep[] steps)
    {
        Pipeline pipeline = new()
        {
            Id = Guid.NewGuid(),
            BroadcasterId = channelId,
            Name = name,
        };
        int order = 0;
        foreach (PipelineStep step in steps)
        {
            step.PipelineId = pipeline.Id;
            step.BroadcasterId = channelId;
            step.Order = order++;
            pipeline.Steps.Add(step);
        }
        return pipeline;
    }

    private static PipelineStep Step(string actionType) =>
        new() { Id = Guid.NewGuid(), ActionType = actionType };

    private static PipelineStep Block(string kind, string configJson) =>
        new()
        {
            Id = Guid.NewGuid(),
            ActionType = kind,
            BlockKind = kind,
            BlockConfigJson = configJson,
        };

    private static PipelineStepCondition Check(Guid channelId, string type, bool negate) =>
        new()
        {
            Id = Guid.NewGuid(),
            BroadcasterId = channelId,
            ConditionType = type,
            Negate = negate,
        };
}
