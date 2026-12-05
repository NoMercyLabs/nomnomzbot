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
using NomNomzBot.Application.Contracts.CustomCode;
using NomNomzBot.Domain.CustomCode.Enums;
using NomNomzBot.Infrastructure.CustomCode.Jint;

namespace NomNomzBot.Infrastructure.Tests.CustomCode;

// Stoney, 2026-12-04: "I am expecting you to be proactieve and to not miss stupid things like types for settimeout
// or any other expectations for a proper editor." A script that uses the standard timers must run them, not fail.
public sealed class JintScriptTimerTests
{
    private sealed class StubBridge : IScriptHostBridge
    {
        public HostImportDelegate Resolve(string capabilityKey) => (_, _, _) => null;
    }

    private static readonly ScriptResourceBudget Generous = ScriptResourceBudget.Baseline with
    {
        WallClockMs = 30_000,
    };

    private static async Task<ScriptExecutionOutcomeResult> RunAsync(
        string js,
        ScriptResourceBudget? budget = null
    )
    {
        JintScriptExecutor sut = new();
        ScriptExecutionRequest request = new(
            "exec-timers",
            js,
            "hash",
            new("u1", "User", [], new Dictionary<string, string>()),
            budget ?? Generous
        );
        return (await sut.ExecuteAsync(request, new(Guid.NewGuid(), []), new StubBridge())).Value;
    }

    [Fact]
    public async Task A_timeout_callback_runs_after_the_main_code_before_the_run_ends()
    {
        ScriptExecutionOutcomeResult r = await RunAsync(
            "let o = ''; setTimeout(() => { o += 'b'; bot.setVar('o', o); }, 10); o += 'a'; bot.setVar('o', o);"
        );

        r.Outcome.Should().Be(ScriptExecutionOutcome.Success);
        r.VariablesOut["o"].Should().Be("ab");
    }

    [Fact]
    public async Task Timeouts_fire_in_the_order_of_their_delay_and_pass_their_extra_arguments()
    {
        // Each timer is due on the real clock from the moment it is set, like a browser. A loaded CI runner took
        // more than 25 ms between two calls (run 47522501563), so the delays differ by far more than that.
        ScriptExecutionOutcomeResult r = await RunAsync(
            "let o = ''; const add = (s) => { o += s; bot.setVar('o', o); };"
                + "setTimeout(add, 400, 'c'); setTimeout(add, 5, 'b'); add('a');"
        );

        r.VariablesOut["o"].Should().Be("abc");
    }

    [Fact]
    public async Task A_cleared_timeout_never_runs()
    {
        ScriptExecutionOutcomeResult r = await RunAsync(
            "bot.setVar('ran', 'no'); const id = setTimeout(() => bot.setVar('ran', 'yes'), 5); clearTimeout(id);"
        );

        r.Outcome.Should().Be(ScriptExecutionOutcome.Success);
        r.VariablesOut["ran"].Should().Be("no");
    }

    [Fact]
    public async Task An_interval_repeats_until_it_is_cleared()
    {
        ScriptExecutionOutcomeResult r = await RunAsync(
            "let n = 0; const id = setInterval(() => { n++; bot.setVar('n', String(n)); if (n === 3) clearInterval(id); }, 5);"
        );

        r.Outcome.Should().Be(ScriptExecutionOutcome.Success);
        r.VariablesOut["n"].Should().Be("3");
    }

    [Fact]
    public async Task An_interval_never_cleared_ends_at_the_time_budget_and_says_why()
    {
        ScriptExecutionOutcomeResult r = await RunAsync(
            "setInterval(() => {}, 5);",
            ScriptResourceBudget.Baseline with
            {
                WallClockMs = 300,
            }
        );

        r.Outcome.Should().Be(ScriptExecutionOutcome.Timeout);
        r.ErrorMessage.Should().Contain("clearInterval");
    }

    [Fact]
    public async Task Awaited_promises_and_queued_microtasks_finish_before_the_run_ends()
    {
        ScriptExecutionOutcomeResult r = await RunAsync(
            "async function later() { await null; bot.setVar('awaited', 'yes'); }"
                + "later(); queueMicrotask(() => bot.setVar('micro', 'yes'));"
                + "setTimeout(async () => { await Promise.resolve(); bot.setVar('inTimer', 'yes'); }, 5);"
        );

        r.Outcome.Should().Be(ScriptExecutionOutcome.Success);
        r.VariablesOut["awaited"].Should().Be("yes");
        r.VariablesOut["micro"].Should().Be("yes");
        r.VariablesOut["inTimer"].Should().Be("yes");
    }

    [Fact]
    public async Task An_error_thrown_inside_a_timer_fails_the_run_with_its_message()
    {
        ScriptExecutionOutcomeResult r = await RunAsync(
            "setTimeout(() => { throw new Error('boom in timer'); }, 5);"
        );

        r.Outcome.Should().Be(ScriptExecutionOutcome.Faulted);
        r.ErrorMessage.Should().Contain("boom in timer");
    }

    [Fact]
    public async Task A_timer_without_a_function_is_refused_with_a_plain_reason()
    {
        ScriptExecutionOutcomeResult r = await RunAsync("setTimeout('bot.send(1)', 5);");

        r.Outcome.Should().Be(ScriptExecutionOutcome.Faulted);
        r.ErrorMessage.Should().Contain("setTimeout needs a function");
    }
}
