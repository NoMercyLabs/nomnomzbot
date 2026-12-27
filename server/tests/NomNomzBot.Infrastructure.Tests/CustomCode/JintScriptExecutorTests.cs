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
using Microsoft.Extensions.Logging;
using NomNomzBot.Application.Contracts.CustomCode;
using NomNomzBot.Domain.CustomCode.Enums;
using NomNomzBot.Infrastructure.CustomCode.Jint;
using NomNomzBot.Infrastructure.Tests.Seeding;

namespace NomNomzBot.Infrastructure.Tests.CustomCode;

/// <summary>
/// Proves the self-host sandbox executor (custom-code.md §3.1, code-execution-sandbox.md §4.2): a benign script
/// runs and returns its output/vars; code-from-string (eval + the Function constructor) is blocked; a runaway loop
/// is contained; host calls reach the bridge only for granted capabilities, are denied otherwise, and are bounded
/// by the host-call budget. No fault ever escapes the sandbox — every case returns a value-typed outcome.
/// </summary>
public sealed class JintScriptExecutorTests
{
    private sealed class StubBridge(Func<string, IReadOnlyList<string>, string?> handler)
        : IScriptHostBridge
    {
        public HostImportDelegate Resolve(string capabilityKey) =>
            (key, args, ct) => handler(key, args);
    }

    private static readonly IScriptHostBridge NoBridge = new StubBridge((_, _) => null);

    // A deliberately generous wall clock for the outcome-asserting cases. The 2s production Baseline is a real
    // safety bound, but here it made the OUTCOME race engine construction: the CancellationToken watchdog is
    // armed before the fresh Jint engine + bootstrap are even built, so on a loaded CI box that setup could
    // consume the whole budget before the script's own line ran — flipping an expected Denied/Success/… to
    // Timeout (~1/1676). These scripts finish in microseconds once running, so the large ceiling is never
    // actually consumed; it only removes the race. Cases that assert a resource limit set their own tight
    // budget (A_runaway_loop_is_contained, A_script_that_exceeds_its_wall_clock_is_timed_out).
    private static readonly ScriptResourceBudget Generous = ScriptResourceBudget.Baseline with
    {
        WallClockMs = 30_000,
    };

    private static ScriptExecutionRequest Request(string js, params string[] args) =>
        new(
            "exec-1",
            js,
            "hash",
            new("u1", "User", args, new Dictionary<string, string>()),
            Generous
        );

    private static ScriptCapabilityGrant Grant(params string[] keys) =>
        new(
            Guid.NewGuid(),
            [.. keys.Select(k => new ScriptCapabilityDescriptor(k, "low", "ff", true))]
        );

    [Fact]
    public async Task Runs_a_benign_script_and_returns_output_and_vars()
    {
        JintScriptExecutor sut = new();

        ScriptExecutionOutcomeResult r = (
            await sut.ExecuteAsync(
                Request("bot.send('hello ' + bot.args[0]); bot.setVar('x', '42');", "world"),
                Grant(),
                NoBridge
            )
        ).Value;

        r.Outcome.Should().Be(ScriptExecutionOutcome.Success);
        r.ChatOutput.Should().Be("hello world");
        r.VariablesOut["x"].Should().Be("42");
    }

    [Fact]
    public async Task Calling_bot_stopPipeline_makes_the_outcome_stop_the_pipeline()
    {
        JintScriptExecutor sut = new();

        ScriptExecutionOutcomeResult r = (
            await sut.ExecuteAsync(
                Request("bot.send('last words'); bot.stopPipeline();"),
                Grant(),
                NoBridge
            )
        ).Value;

        r.Outcome.Should().Be(ScriptExecutionOutcome.Success);
        r.StopPipeline.Should().BeTrue();
        r.ChatOutput.Should().Be("last words");
    }

    [Fact]
    public async Task A_script_that_never_calls_bot_stopPipeline_lets_the_pipeline_go_on()
    {
        JintScriptExecutor sut = new();

        ScriptExecutionOutcomeResult r = (
            await sut.ExecuteAsync(Request("bot.send('hi');"), Grant(), NoBridge)
        ).Value;

        r.Outcome.Should().Be(ScriptExecutionOutcome.Success);
        r.StopPipeline.Should().BeFalse();
    }

    [Fact]
    public async Task Console_lines_are_kept_in_order_with_their_level()
    {
        JintScriptExecutor sut = new();

        ScriptExecutionOutcomeResult r = (
            await sut.ExecuteAsync(
                Request(
                    "console.log('hi', 2, { a: 1 }, [1, 'x'], null); console.info('note');"
                        + " console.warn('careful'); console.error('bad');"
                ),
                Grant(),
                NoBridge
            )
        ).Value;

        r.Outcome.Should().Be(ScriptExecutionOutcome.Success);
        r.LogLines.Should()
            .Equal("hi 2 {\"a\":1} [1,\"x\"] null", "note", "warn: careful", "error: bad");
    }

    [Fact]
    public async Task Console_lines_written_before_a_throw_survive_the_failure()
    {
        JintScriptExecutor sut = new();

        ScriptExecutionOutcomeResult r = (
            await sut.ExecuteAsync(
                Request("console.log('before'); throw new Error('boom');"),
                Grant(),
                NoBridge
            )
        ).Value;

        r.Outcome.Should().Be(ScriptExecutionOutcome.Faulted);
        r.LogLines.Should().Equal("before");
    }

    [Fact]
    public async Task A_console_flood_is_capped_and_says_how_much_was_dropped()
    {
        JintScriptExecutor sut = new();

        ScriptExecutionOutcomeResult r = (
            await sut.ExecuteAsync(
                Request("for (var i = 0; i < 250; i++) { console.log('line ' + i); }"),
                Grant(),
                NoBridge
            )
        ).Value;

        r.Outcome.Should().Be(ScriptExecutionOutcome.Success);
        r.LogLines.Should().HaveCount(JintScriptExecutor.MaxLogLines + 1);
        r.LogLines[0].Should().Be("line 0");
        r.LogLines[JintScriptExecutor.MaxLogLines - 1]
            .Should()
            .Be($"line {JintScriptExecutor.MaxLogLines - 1}");
        r.LogLines[^1]
            .Should()
            .Be($"{250 - JintScriptExecutor.MaxLogLines} more console line(s) not shown.");
    }

    [Fact]
    public async Task Eval_is_blocked()
    {
        JintScriptExecutor sut = new();

        ScriptExecutionOutcomeResult r = (
            await sut.ExecuteAsync(Request("eval('1+1');"), Grant(), NoBridge)
        ).Value;

        r.Outcome.Should().Be(ScriptExecutionOutcome.Faulted);
    }

    [Fact]
    public async Task The_function_constructor_code_from_string_is_blocked()
    {
        JintScriptExecutor sut = new();

        ScriptExecutionOutcomeResult r = (
            await sut.ExecuteAsync(
                Request("(function(){}).constructor('return 1')();"),
                Grant(),
                NoBridge
            )
        ).Value;

        r.Outcome.Should().Be(ScriptExecutionOutcome.Faulted);
    }

    [Fact]
    public async Task Nnz_time_sleep_actually_blocks_for_roughly_the_requested_duration()
    {
        JintScriptExecutor sut = new();

        ScriptExecutionOutcomeResult r = (
            await sut.ExecuteAsync(
                Request("NomNomz.time.sleep(200); bot.send('done');"),
                Grant(),
                NoBridge
            )
        ).Value;

        r.Outcome.Should().Be(ScriptExecutionOutcome.Success);
        r.ChatOutput.Should().Be("done");
        // Proves the sleep is a REAL pause (not a no-op sugar) — the execution's own elapsed time must have
        // actually grown by roughly the requested amount, not just returned instantly.
        r.ElapsedMs.Should().BeGreaterThanOrEqualTo(180);
    }

    /// <summary>
    /// NomNomz.time.sleep(ms) is clamped host-side (JintScriptExecutor.MaxSleepMs) so one call can never claim the
    /// whole per-execution wall-clock budget. Proven the same way as the wall-clock timeout case below: a script
    /// asking to sleep far longer than the budget allows must still finish successfully inside a budget that is
    /// generous relative to the clamp but nowhere near enough for the UNCLAMPED request — if the clamp were not
    /// applied, this would time out instead.
    /// </summary>
    [Fact]
    public async Task Nnz_time_sleep_is_clamped_so_it_cannot_consume_the_whole_wall_clock_budget()
    {
        JintScriptExecutor sut = new();
        ScriptExecutionRequest request = Request(
            "NomNomz.time.sleep(999999); bot.send('done');"
        ) with
        {
            // 10 s of headroom over the 5 s clamp: engine start-up under full-suite load used up a 1 s margin.
            Budget = ScriptResourceBudget.Baseline with
            {
                WallClockMs = 15_000,
            },
        };

        ScriptExecutionOutcomeResult r = (await sut.ExecuteAsync(request, Grant(), NoBridge)).Value;

        r.Outcome.Should().Be(ScriptExecutionOutcome.Success);
        r.ChatOutput.Should().Be("done");
    }

    [Fact]
    public async Task A_runaway_loop_is_contained()
    {
        JintScriptExecutor sut = new();

        ScriptExecutionOutcomeResult r = (
            await sut.ExecuteAsync(Request("while (true) {}"), Grant(), NoBridge)
        ).Value;

        r.Outcome.Should().BeOneOf(ScriptExecutionOutcome.Faulted, ScriptExecutionOutcome.Timeout);
    }

    /// <summary>
    /// The wall-clock watchdog maps to <see cref="ScriptExecutionOutcome.Timeout"/>. A busy loop with the
    /// statement cap lifted can ONLY be ended by the clock, so this deterministically times out — it can never
    /// race engine setup (the loop never finishes on its own) and never falls to a statement-overflow fault.
    /// This holds the Timeout coverage the deflaked outcome-cases above deliberately no longer rely on.
    /// </summary>
    [Fact]
    public async Task A_script_that_exceeds_its_wall_clock_is_timed_out()
    {
        JintScriptExecutor sut = new();
        ScriptExecutionRequest request = Request("while (true) {}") with
        {
            Budget = ScriptResourceBudget.Baseline with
            {
                WallClockMs = 250,
                MaxFuelOrStatements = int.MaxValue,
            },
        };

        ScriptExecutionOutcomeResult r = (await sut.ExecuteAsync(request, Grant(), NoBridge)).Value;

        r.Outcome.Should().Be(ScriptExecutionOutcome.Timeout);
    }

    [Fact]
    public async Task A_granted_host_call_reaches_the_bridge()
    {
        JintScriptExecutor sut = new();
        StubBridge bridge = new((key, _) => key == "chat.send" ? "ok" : null);

        ScriptExecutionOutcomeResult r = (
            await sut.ExecuteAsync(
                Request("bot.setVar('out', bot.call('chat.send', 'hi'));"),
                Grant("chat.send"),
                bridge
            )
        ).Value;

        r.Outcome.Should().Be(ScriptExecutionOutcome.Success);
        r.VariablesOut["out"].Should().Be("ok");
        r.HostCallCount.Should().Be(1);
    }

    [Fact]
    public async Task A_runaway_regular_expression_names_its_own_limit()
    {
        JintScriptExecutor sut = new();
        StubBridge bridge = new((_, _) => null);

        ScriptExecutionOutcomeResult r = (
            await sut.ExecuteAsync(
                Request("/^(a+)+$/.test('a'.repeat(40) + '!');"),
                Grant(),
                bridge
            )
        ).Value;

        r.Outcome.Should().Be(ScriptExecutionOutcome.Timeout);
        r.ErrorMessage.Should().Be("A regular expression ran longer than its 1 second limit.");
    }

    [Fact]
    public async Task A_host_fault_stays_hidden_from_the_script_but_reaches_the_server_log()
    {
        ListLogger<JintScriptExecutor> log = new();
        JintScriptExecutor sut = new(log);
        StubBridge bridge = new((_, _) => throw new InvalidOperationException("db is gone"));

        ScriptExecutionOutcomeResult r = (
            await sut.ExecuteAsync(
                Request("bot.call('chat.send', 'hi');"),
                Grant("chat.send"),
                bridge
            )
        ).Value;

        r.Outcome.Should().Be(ScriptExecutionOutcome.Faulted);
        r.ErrorMessage.Should().Be("Script execution faulted.");
        log.Entries.Should()
            .ContainSingle(e =>
                e.Level == LogLevel.Warning
                && e.Message.Contains("exec-1")
                && e.Message.Contains("InvalidOperationException: db is gone")
            );
    }

    /// <summary>
    /// A granted host call is a real network round trip in production (tts.speak synthesizes through an
    /// external provider; chat.send hits Twitch). The wall-clock budget bounds the WHOLE execution including
    /// those calls, on the SAME token -- so a 2000ms baseline killed a script that did nothing wrong the
    /// moment one slow synth (measured 1089ms live) landed after a chat.send. This proves the production
    /// Baseline, not an inflated test-only budget, survives a single call slower than the OLD 2000ms ceiling.
    /// </summary>
    [Fact]
    public async Task The_production_baseline_survives_one_slow_host_call()
    {
        JintScriptExecutor sut = new();
        StubBridge bridge = new(
            (key, _) =>
            {
                Thread.Sleep(2500); // longer than the retired 2000ms baseline, well under the current one
                return key == "tts.speak" ? "ok" : null;
            }
        );
        ScriptExecutionRequest request = Request(
            "bot.setVar('out', bot.call('tts.speak', 'hi'));"
        ) with
        {
            Budget = ScriptResourceBudget.Baseline,
        };

        ScriptExecutionOutcomeResult r = (
            await sut.ExecuteAsync(request, Grant("tts.speak"), bridge)
        ).Value;

        r.Outcome.Should().Be(ScriptExecutionOutcome.Success);
        r.VariablesOut["out"].Should().Be("ok");
    }

    [Fact]
    public async Task An_ungranted_capability_is_denied()
    {
        JintScriptExecutor sut = new();

        ScriptExecutionOutcomeResult r = (
            await sut.ExecuteAsync(Request("bot.call('music.queue', 's');"), Grant(), NoBridge)
        ).Value;

        r.Outcome.Should().Be(ScriptExecutionOutcome.Denied);
    }

    [Fact]
    public async Task The_host_call_budget_is_enforced()
    {
        JintScriptExecutor sut = new();
        StubBridge bridge = new((_, _) => "ok");
        ScriptExecutionRequest request = Request(
            "for (var i = 0; i < 5; i++) { bot.call('x', 'a'); }"
        ) with
        {
            Budget = ScriptResourceBudget.Baseline with { MaxHostCalls = 2 },
        };

        ScriptExecutionOutcomeResult r = (
            await sut.ExecuteAsync(request, Grant("x"), bridge)
        ).Value;

        r.Outcome.Should().Be(ScriptExecutionOutcome.HostBudgetExceeded);
    }

    [Fact]
    public async Task Compile_declares_the_capabilities_the_script_calls()
    {
        JintScriptExecutor sut = new();

        ScriptCompilation compilation = (
            await sut.CompileAsync("bot.call('chat.send', 'hi'); bot.call(\"music.queue\", 's');")
        ).Value;

        compilation.DeclaredCapabilities.Should().BeEquivalentTo("chat.send", "music.queue");
    }
}
