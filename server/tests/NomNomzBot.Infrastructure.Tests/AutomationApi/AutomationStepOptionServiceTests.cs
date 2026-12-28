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
using NomNomzBot.Application.AutomationApi.Dtos;
using NomNomzBot.Application.AutomationApi.Services;
using NomNomzBot.Application.Commands.Dtos;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Pipeline;
using NomNomzBot.Infrastructure.Tests.Platform;

namespace NomNomzBot.Infrastructure.Tests.AutomationApi;

/// <summary>A key gets the choices of its own steps only, from the main channel of its own streamer only.</summary>
public sealed class AutomationStepOptionServiceTests : IDisposable
{
    private readonly AutomationKeyRig _rig = new();

    public void Dispose() => _rig.Dispose();

    [Fact]
    public async Task A_step_field_says_where_its_choices_come_from()
    {
        AutomationPrincipal key = await _rig.SaveKeyAsync(
            LinkedChannelsDatabase.Twitch,
            [AutomationKeyRig.RewardStep.Type]
        );

        Result<IReadOnlyList<PipelineActionDescriptorDto>> steps = await _rig.AsKeyAsync(
            key,
            (IAutomationCommandService commands) => commands.ListStepsAsync(key)
        );

        steps.Value.Should().ContainSingle().Which.Fields[0].OptionsFrom.Should().Be("reward");
    }

    [Fact]
    public async Task Each_channel_gets_the_rewards_of_its_own_main_channel_and_no_others()
    {
        await _rig.SaveRewardAsync(LinkedChannelsDatabase.Twitch, "Hydrate");
        await _rig.SaveRewardAsync(LinkedChannelsDatabase.Twitch, "Posture");
        await _rig.SaveRewardAsync(LinkedChannelsDatabase.YouTube, "Own row");
        await _rig.SaveRewardAsync(LinkedChannelsDatabase.UnlinkedYouTube, "Stranger");

        Result<PipelineOptionListResult> main = await ListAsync(LinkedChannelsDatabase.Twitch);
        Result<PipelineOptionListResult> linked = await ListAsync(LinkedChannelsDatabase.YouTube);
        Result<PipelineOptionListResult> stranger = await ListAsync(
            LinkedChannelsDatabase.UnlinkedYouTube
        );

        Labels(main).Should().Equal("Hydrate", "Posture");
        Labels(linked).Should().Equal("Hydrate", "Posture");
        Labels(stranger).Should().Equal("Stranger");
    }

    [Fact]
    public async Task A_key_without_a_step_that_uses_the_kind_gets_no_choices()
    {
        await _rig.SaveRewardAsync(LinkedChannelsDatabase.Twitch, "Hydrate");

        Result<PipelineOptionListResult> result = await ListAsync(
            LinkedChannelsDatabase.Twitch,
            [AutomationKeyRig.ChatStep]
        );

        result.ErrorCode.Should().Be("FORBIDDEN");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task The_choices_stop_when_the_maker_loses_the_right_on_the_main_channel(
        bool hasPickedSteps
    )
    {
        await _rig.SaveRewardAsync(LinkedChannelsDatabase.Twitch, "Hydrate");
        _rig.Take(LinkedChannelsDatabase.Twitch, "reward:manage");
        List<string>? steps = hasPickedSteps switch
        {
            true => [AutomationKeyRig.RewardStep.Type],
            false => null,
        };

        Result<PipelineOptionListResult> result = await ListAsync(
            LinkedChannelsDatabase.YouTube,
            steps
        );

        result.ErrorCode.Should().Be("FORBIDDEN");
    }

    [Theory]
    [InlineData("text")]
    [InlineData("no_such_kind")]
    public async Task A_kind_without_choices_is_refused(string kind)
    {
        Result<PipelineOptionListResult> result = await ListAsync(
            LinkedChannelsDatabase.Twitch,
            kind: kind
        );

        result.ErrorCode.Should().Be("VALIDATION_FAILED");
    }

    private static IEnumerable<string> Labels(Result<PipelineOptionListResult> result) =>
        result.Value.Items.Select(option => option.Label);

    private async Task<Result<PipelineOptionListResult>> ListAsync(
        Guid channel,
        IReadOnlyList<string>? steps = null,
        string kind = "reward"
    )
    {
        AutomationPrincipal key = await _rig.SaveKeyAsync(channel, steps);
        return await _rig.AsKeyAsync(
            key,
            (IAutomationStepOptionService options) =>
                options.ListAsync(key, kind, new(Search: null, Value: null, new()))
        );
    }
}
