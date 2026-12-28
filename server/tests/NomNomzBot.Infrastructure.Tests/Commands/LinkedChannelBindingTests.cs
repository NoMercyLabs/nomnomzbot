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
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Webhooks;
using NomNomzBot.Application.Rewards.Services;
using NomNomzBot.Domain.Commands.Enums;
using NomNomzBot.Domain.Commands.ValueObjects;
using NomNomzBot.Domain.Rewards.Entities;
using NomNomzBot.Domain.Webhooks.Entities;
using NomNomzBot.Domain.Webhooks.Enums;
using NomNomzBot.Infrastructure.Tests.Obs;

namespace NomNomzBot.Infrastructure.Tests.Commands;

/// <summary>
/// Rewards and inbound webhooks stay on the channel they were made on, while the pipelines and commands they
/// start are the streamer's, on the main channel. A page with the Kick channel open binds those two together,
/// and never reaches the pipelines of another streamer.
/// </summary>
public sealed class LinkedChannelBindingTests : IDisposable
{
    private readonly BroadcastGuardRig _rig = new();

    public void Dispose() => _rig.Dispose();

    public static TheoryData<string> Holders => ["reward", "inbound webhook"];

    private static WayIn OnKick(string holder) =>
        holder switch
        {
            "reward" => new(typeof(Reward), CreateRewardAsync) { Repoint = UpdateRewardAsync },
            _ => new(typeof(InboundWebhookEndpoint), CreateWebhookAsync)
            {
                Repoint = UpdateWebhookAsync,
            },
        };

    [Theory]
    [MemberData(nameof(Holders))]
    public async Task A_pipeline_of_the_main_channel_can_be_bound(string holder)
    {
        Guid pipeline = _rig.AddPipeline("Say hello", BroadcastGuardRig.Hello);

        await ShouldBindAsync(holder, BroadcastGuardRig.Pipeline(pipeline));
    }

    [Theory]
    [MemberData(nameof(Holders))]
    public async Task A_pipeline_of_the_linked_channel_itself_can_be_bound(string holder)
    {
        Guid pipeline = _rig.AddPipelineOn(
            BroadcastGuardRig.Kick,
            "Say hello",
            BroadcastGuardRig.Hello
        );

        await ShouldBindAsync(holder, BroadcastGuardRig.Pipeline(pipeline));
    }

    [Theory]
    [MemberData(nameof(Holders))]
    public async Task A_command_of_the_main_channel_can_be_bound(string holder)
    {
        Guid pipeline = _rig.AddPipeline("Say hello", BroadcastGuardRig.Hello);

        await ShouldBindAsync(holder, CommandTarget(_rig.AddCommand("hello", pipeline)));
    }

    [Theory]
    [MemberData(nameof(Holders))]
    public async Task A_saved_binding_can_move_to_a_pipeline_of_the_main_channel(string holder)
    {
        WayIn way = OnKick(holder);
        Guid own = _rig.AddPipelineOn(BroadcastGuardRig.Kick, "Old", BroadcastGuardRig.Hello);
        Guid main = _rig.AddPipeline("New", BroadcastGuardRig.Hello);
        await SaveAsync(way, BroadcastGuardRig.Pipeline(own));

        Result moved = await _rig.RunAsync(
            BroadcastGuardRig.WithKickOpen(services =>
                way.Repoint!(
                    services,
                    _rig.Column(way.Row, way.IdColumn),
                    BroadcastGuardRig.Pipeline(main)
                )
            )
        );

        moved.IsSuccess.Should().BeTrue(moved.ErrorMessage);
        _rig.Rows(way.Row).Single().Should().ContainEquivalentOf(main.ToString());
    }

    [Theory]
    [MemberData(nameof(Holders))]
    public async Task A_pipeline_of_another_streamer_is_refused(string holder)
    {
        Guid pipeline = _rig.AddPipelineOn(
            BroadcastGuardRig.Stranger,
            "Say hello",
            BroadcastGuardRig.Hello
        );

        await ShouldRefuseAsync(
            holder,
            BroadcastGuardRig.Pipeline(pipeline),
            "PIPELINE_NOT_IN_CHANNEL"
        );
    }

    [Theory]
    [MemberData(nameof(Holders))]
    public async Task A_command_of_another_streamer_is_refused(string holder)
    {
        Guid pipeline = _rig.AddPipeline("Say hello", BroadcastGuardRig.Hello);
        Guid command = _rig.AddCommandOn(BroadcastGuardRig.Stranger, "hello", pipeline);

        await ShouldRefuseAsync(holder, CommandTarget(command), "VALIDATION_FAILED");
    }

    [Theory]
    [MemberData(nameof(Holders))]
    public async Task A_deleted_pipeline_of_the_main_channel_is_refused(string holder)
    {
        Guid pipeline = _rig.AddPipeline("Say hello", BroadcastGuardRig.Hello);
        _rig.DeletePipeline(pipeline);

        await ShouldRefuseAsync(
            holder,
            BroadcastGuardRig.Pipeline(pipeline),
            "PIPELINE_NOT_IN_CHANNEL"
        );
    }

    [Theory]
    [MemberData(nameof(Holders))]
    public async Task A_helper_without_the_right_cannot_bind_a_go_live_pipeline_of_the_main_channel(
        string holder
    )
    {
        Guid pipeline = _rig.AddPipeline("End stream", BroadcastGuardRig.EndStream);

        await ShouldRefuseHelperAsync(holder, BroadcastGuardRig.Pipeline(pipeline));
    }

    [Theory]
    [MemberData(nameof(Holders))]
    public async Task A_helper_without_the_right_cannot_reach_it_through_a_command(string holder)
    {
        Guid pipeline = _rig.AddPipeline("End stream", BroadcastGuardRig.EndStream);

        await ShouldRefuseHelperAsync(holder, CommandTarget(_rig.AddCommand("end", pipeline)));
    }

    [Theory]
    [MemberData(nameof(Holders))]
    public async Task A_helper_with_the_right_can_bind_a_go_live_pipeline(string holder)
    {
        WayIn way = OnKick(holder);
        Guid pipeline = _rig.AddPipeline("End stream", BroadcastGuardRig.EndStream);
        _rig.MayBroadcast = true;

        Result saved = await _rig.RunAsHelperAsync(
            BroadcastGuardRig.WithKickOpen(services =>
                way.Create(services, BroadcastGuardRig.Pipeline(pipeline))
            )
        );

        saved.IsSuccess.Should().BeTrue(saved.ErrorMessage);
        _rig.Rows(way.Row).Single().Should().ContainEquivalentOf(pipeline.ToString());
    }

    private Task<Result> SaveAsync(WayIn way, BindingTarget target) =>
        _rig.RunAsync(BroadcastGuardRig.WithKickOpen(services => way.Create(services, target)));

    private async Task ShouldBindAsync(string holder, BindingTarget target)
    {
        WayIn way = OnKick(holder);

        Result saved = await SaveAsync(way, target);

        saved.IsSuccess.Should().BeTrue(saved.ErrorMessage);
        string row = _rig.Rows(way.Row).Single();
        row.Should().ContainEquivalentOf(target.Id!);
        row.Should().ContainEquivalentOf($"BroadcasterId={BroadcastGuardRig.Kick}");
    }

    private async Task ShouldRefuseAsync(string holder, BindingTarget target, string errorCode)
    {
        WayIn way = OnKick(holder);

        Result saved = await SaveAsync(way, target);

        saved.ErrorCode.Should().Be(errorCode);
        _rig.Rows(way.Row).Should().BeEmpty();
    }

    private async Task ShouldRefuseHelperAsync(string holder, BindingTarget target)
    {
        WayIn way = OnKick(holder);

        Result saved = await _rig.RunAsHelperAsync(
            BroadcastGuardRig.WithKickOpen(services => way.Create(services, target))
        );

        saved.ErrorCode.Should().Be("FORBIDDEN");
        saved.ErrorMessage.Should().Contain("End stream").And.Contain("obs:control:broadcast");
        _rig.Rows(way.Row).Should().BeEmpty();
    }

    private static BindingTarget CommandTarget(Guid id) =>
        new(BindingTargetKind.Command, id.ToString());

    private static async Task<Result> CreateRewardAsync(
        IServiceProvider services,
        BindingTarget target
    ) =>
        await services
            .GetRequiredService<IRewardService>()
            .CreateAsync(
                BroadcastGuardRig.Kick.ToString(),
                new()
                {
                    Title = "Say hello",
                    Cost = 100,
                    Target = target,
                },
                pushToTwitch: false
            );

    private static async Task<Result> UpdateRewardAsync(
        IServiceProvider services,
        string id,
        BindingTarget target
    ) =>
        await services
            .GetRequiredService<IRewardService>()
            .UpdateAsync(BroadcastGuardRig.Kick.ToString(), id, new() { Target = target });

    private static async Task<Result> CreateWebhookAsync(
        IServiceProvider services,
        BindingTarget target
    ) =>
        await services
            .GetRequiredService<IInboundWebhookEndpointService>()
            .CreateAsync(
                BroadcastGuardRig.Kick,
                BroadcastGuardRig.Helper,
                new()
                {
                    Name = "Say hello",
                    Adapter = WebhookAdapterKind.Kofi,
                    VerificationSecret = "kofi-check",
                    Target = target,
                }
            );

    private static async Task<Result> UpdateWebhookAsync(
        IServiceProvider services,
        string id,
        BindingTarget target
    ) =>
        await services
            .GetRequiredService<IInboundWebhookEndpointService>()
            .UpdateAsync(BroadcastGuardRig.Kick, Guid.Parse(id), new() { Target = target });
}
