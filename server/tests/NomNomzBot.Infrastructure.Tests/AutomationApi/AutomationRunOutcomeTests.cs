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
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.AutomationApi.Dtos;
using NomNomzBot.Application.AutomationApi.Services;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Infrastructure.Tests.Platform;

namespace NomNomzBot.Infrastructure.Tests.AutomationApi;

/// <summary>A press can tell how its run ended, and stays one run however the wait ends.</summary>
public sealed class AutomationRunOutcomeTests : IDisposable
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);

    private readonly AutomationKeyRig _rig = new();

    public void Dispose() => _rig.Dispose();

    [Fact]
    public async Task A_step_that_worked_is_done()
    {
        _rig.Step.Answer.SetResult(ActionResult.Success("changed"));

        AutomationInvokeResult result = (await PressAsync(wait: true)).Value;

        result.Outcome.Should().Be("done");
        result.Reason.Should().BeNull();
    }

    [Fact]
    public async Task A_step_that_failed_gives_its_reason()
    {
        _rig.Step.Answer.SetResult(ActionResult.Failure("That reward no longer exists."));

        AutomationInvokeResult result = (await PressAsync(wait: true)).Value;

        result.Outcome.Should().Be("failed");
        result.Reason.Should().Be("That reward no longer exists.");
    }

    [Fact]
    public async Task A_press_that_does_not_ask_is_answered_before_the_step_ends()
    {
        AutomationInvokeResult result = (await PressAsync(wait: false).WaitAsync(Patience)).Value;

        result.Accepted.Should().BeTrue();
        result.Outcome.Should().BeNull();
    }

    [Fact]
    public async Task A_slow_step_is_running_after_five_seconds_and_ends_as_the_same_one_run()
    {
        Task<Result<AutomationInvokeResult>> press = PressAsync(wait: true);
        await _rig.Clock.WaitStarted.Task.WaitAsync(Patience);

        _rig.Clock.Advance(TimeSpan.FromSeconds(5));
        AutomationInvokeResult result = (await press.WaitAsync(Patience)).Value;
        _rig.Step.Answer.SetResult(ActionResult.Success());

        result.Outcome.Should().Be("running");
        (await _rig.Step.Ended.Task.WaitAsync(Patience)).Should().BeFalse("the run goes on");
        _rig.Step.Runs.Should().Be(1);
    }

    [Fact]
    public async Task A_caller_that_leaves_does_not_stop_the_run()
    {
        using CancellationTokenSource caller = new();
        Task<Result<AutomationInvokeResult>> press = PressAsync(wait: true, caller.Token);
        await _rig.Clock.WaitStarted.Task.WaitAsync(Patience);

        await caller.CancelAsync();
        await press.Awaiting(pressed => pressed).Should().ThrowAsync<OperationCanceledException>();
        _rig.Step.Answer.SetResult(ActionResult.Success());

        (await _rig.Step.Ended.Task.WaitAsync(Patience)).Should().BeFalse("the run goes on");
        _rig.Step.Runs.Should().Be(1);
    }

    private async Task<Result<AutomationInvokeResult>> PressAsync(
        bool wait,
        CancellationToken ct = default
    )
    {
        AutomationPrincipal key = await _rig.SaveKeyAsync(LinkedChannelsDatabase.Twitch);
        return await _rig.AsKeyAsync(
            key,
            (IAutomationCommandService commands) =>
                commands.InvokePipelineAsync(
                    key,
                    new()
                    {
                        Kind = "action",
                        ActionType = AutomationKeyRig.RewardStep.Type,
                        WaitForOutcome = wait,
                    },
                    ct
                )
        );
    }
}
