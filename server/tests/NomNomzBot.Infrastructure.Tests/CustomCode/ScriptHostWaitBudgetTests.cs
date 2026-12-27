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

using System.Diagnostics;
using FluentAssertions;
using NomNomzBot.Application.Contracts.CustomCode;
using NomNomzBot.Domain.CustomCode.Enums;
using NomNomzBot.Infrastructure.CustomCode;
using NomNomzBot.Infrastructure.CustomCode.Jint;

namespace NomNomzBot.Infrastructure.Tests.CustomCode;

/// <summary>
/// Waiting on a host call is not script time (S-SCRIPT-TTS-WAIT). A tts.speak clip waits 7-15 s on the box, so a
/// script that only waits on its host calls must not run out of its own wall-clock budget, and that wait must
/// not be metered. A script that burns time on its own still times out, and every host call has its own
/// deadline, past which only that call fails, the way a refused call does.
/// </summary>
public sealed class ScriptHostWaitBudgetTests
{
    // A host edge that waits like a slow TTS provider: it honours the call's token, as the real bridge does.
    private sealed class SlowBridge(int waitMs, string? answer = "ok") : IScriptHostBridge
    {
        public HostImportDelegate Resolve(string capabilityKey) =>
            (capabilityKey == ScriptHostErrorCodes.LastErrorKey) switch
            {
                true => (_, _, _) => null,
                false => (_, _, ct) =>
                {
                    Task.Delay(waitMs, ct).GetAwaiter().GetResult();
                    return answer;
                },
            };
    }

    private static ScriptExecutionRequest Request(string js, ScriptResourceBudget budget) =>
        new("exec-1", js, "hash", new("u1", "User", [], new Dictionary<string, string>()), budget);

    private static ScriptCapabilityGrant Grant(params string[] keys) =>
        new(
            Guid.NewGuid(),
            [.. keys.Select(k => new ScriptCapabilityDescriptor(k, "low", "ff", true))]
        );

    [Fact]
    public async Task A_host_call_longer_than_the_run_budget_does_not_time_the_script_out()
    {
        JintScriptExecutor sut = new();
        ScriptResourceBudget budget = ScriptResourceBudget.Baseline with { WallClockMs = 1000 };

        ScriptExecutionOutcomeResult r = (
            await sut.ExecuteAsync(
                Request(
                    "bot.setVar('out', bot.call('tts.speak', 'hi')); bot.send('after');",
                    budget
                ),
                Grant("tts.speak"),
                new SlowBridge(3000)
            )
        ).Value;

        r.Outcome.Should().Be(ScriptExecutionOutcome.Success, r.ErrorMessage);
        r.VariablesOut["out"].Should().Be("ok");
        r.ChatOutput.Should().Be("after");
        r.HostWaitMs.Should().BeGreaterThanOrEqualTo(2900);
    }

    [Fact]
    public async Task A_script_that_loops_on_its_own_after_a_host_call_still_times_out()
    {
        JintScriptExecutor sut = new();
        ScriptResourceBudget budget = ScriptResourceBudget.Baseline with
        {
            WallClockMs = 1000,
            MaxFuelOrStatements = int.MaxValue,
        };
        Stopwatch whole = Stopwatch.StartNew();

        ScriptExecutionOutcomeResult r = (
            await sut.ExecuteAsync(
                Request("bot.call('tts.speak', 'hi'); bot.send('spoke'); while (true) {}", budget),
                Grant("tts.speak"),
                new SlowBridge(5000)
            )
        ).Value;

        // A loop its own budget does not stop ends minutes later, on the cap of the whole run.
        r.Outcome.Should().Be(ScriptExecutionOutcome.Timeout);
        r.FailureShape?.LimitKey.Should().Be("script.wall_clock_ms");
        r.ChatOutput.Should().Be("spoke");
        ShouldLeaveOutTheHostWait(r, whole.ElapsedMilliseconds);
    }

    /// <summary>Measured against the whole call, so a busy machine makes both sides longer.</summary>
    private static void ShouldLeaveOutTheHostWait(ScriptExecutionOutcomeResult r, long wholeMs)
    {
        r.HostWaitMs.Should().BeGreaterThanOrEqualTo(4900);
        r.ElapsedMs.Should().BeLessThanOrEqualTo(wholeMs - r.HostWaitMs);
    }

    [Fact]
    public async Task A_host_call_past_its_own_deadline_fails_only_that_call()
    {
        JintScriptExecutor sut = new();
        ScriptResourceBudget budget = ScriptResourceBudget.Baseline with
        {
            WallClockMs = 30_000,
            MaxHostCallMs = 300,
        };

        ScriptExecutionOutcomeResult r = (
            await sut.ExecuteAsync(
                Request(
                    "var r = bot.call('tts.speak', 'hi');"
                        + " bot.setVar('r', r === null ? 'null' : r);"
                        + " var e = NomNomz.lastError; bot.setVar('code', e ? e.code : 'none');"
                        + " bot.send('went on');",
                    budget
                ),
                Grant("tts.speak"),
                new SlowBridge(60_000)
            )
        ).Value;

        r.Outcome.Should().Be(ScriptExecutionOutcome.Success, r.ErrorMessage);
        r.VariablesOut["r"].Should().Be("null");
        r.VariablesOut["code"].Should().Be(ScriptHostErrorCodes.UpstreamFailed);
        r.ChatOutput.Should().Be("went on");
        // A missed 300 ms deadline would wait the full minute; a loaded runner fired it after 5.4 s.
        r.HostWaitMs.Should().BeLessThan(30_000);
    }

    [Fact]
    public async Task A_slow_action_past_its_deadline_still_answers_with_a_failed_result()
    {
        JintScriptExecutor sut = new();
        ScriptResourceBudget budget = ScriptResourceBudget.Baseline with
        {
            WallClockMs = 30_000,
            MaxHostCallMs = 300,
        };

        ScriptExecutionOutcomeResult r = (
            await sut.ExecuteAsync(
                Request("bot.setVar('r', bot.call('actions.invoke:tts_synthesize'));", budget),
                Grant("actions.invoke:tts_synthesize"),
                new SlowBridge(60_000)
            )
        ).Value;

        r.Outcome.Should().Be(ScriptExecutionOutcome.Success, r.ErrorMessage);
        r.VariablesOut["r"].Should().Contain("\"success\":false").And.Contain("300 ms limit");
    }

    [Fact]
    public async Task The_next_successful_call_clears_a_deadline_error()
    {
        JintScriptExecutor sut = new();
        ScriptResourceBudget budget = ScriptResourceBudget.Baseline with
        {
            WallClockMs = 30_000,
            MaxHostCallMs = 300,
        };
        int calls = 0;
        IScriptHostBridge bridge = new FirstSlowBridge(() => ++calls);

        ScriptExecutionOutcomeResult r = (
            await sut.ExecuteAsync(
                Request(
                    "bot.call('tts.speak', 'one'); var second = bot.call('tts.speak', 'two');"
                        + " bot.setVar('second', second); bot.setVar('error', NomNomz.lastError === null ? 'none' : 'set');",
                    budget
                ),
                Grant("tts.speak"),
                bridge
            )
        ).Value;

        r.Outcome.Should().Be(ScriptExecutionOutcome.Success, r.ErrorMessage);
        r.VariablesOut["second"].Should().Be("ok");
        r.VariablesOut["error"].Should().Be("none");
    }

    [Fact]
    public async Task The_run_time_excludes_the_host_call_wait_but_keeps_the_script_sleep()
    {
        JintScriptExecutor sut = new();
        ScriptResourceBudget budget = ScriptResourceBudget.Baseline with { WallClockMs = 30_000 };
        Stopwatch whole = Stopwatch.StartNew();

        ScriptExecutionOutcomeResult r = (
            await sut.ExecuteAsync(
                Request("bot.call('tts.speak', 'hi'); NomNomz.time.sleep(300);", budget),
                Grant("tts.speak"),
                new SlowBridge(5000)
            )
        ).Value;

        r.Outcome.Should().Be(ScriptExecutionOutcome.Success, r.ErrorMessage);
        r.ElapsedMs.Should().BeGreaterThanOrEqualTo(280);
        ShouldLeaveOutTheHostWait(r, whole.ElapsedMilliseconds);
    }

    // The first call waits past any small deadline; every later call answers at once.
    private sealed class FirstSlowBridge(Func<int> count) : IScriptHostBridge
    {
        public HostImportDelegate Resolve(string capabilityKey) =>
            (capabilityKey == ScriptHostErrorCodes.LastErrorKey) switch
            {
                true => (_, _, _) => null,
                false => (_, _, ct) =>
                {
                    if (count() == 1)
                        Task.Delay(5000, ct).GetAwaiter().GetResult();
                    return "ok";
                },
            };
    }
}
