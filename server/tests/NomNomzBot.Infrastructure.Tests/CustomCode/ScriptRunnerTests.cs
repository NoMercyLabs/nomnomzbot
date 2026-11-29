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
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Time.Testing;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.CustomCode;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Domain.CustomCode.Entities;
using NomNomzBot.Domain.CustomCode.Enums;
using NomNomzBot.Infrastructure.Billing;
using NomNomzBot.Infrastructure.CustomCode;
using NomNomzBot.Infrastructure.CustomCode.Jint;
using NomNomzBot.Infrastructure.Tests.Billing;
using NomNomzBot.Infrastructure.Tests.Chat;
using NomNomzBot.Infrastructure.Tests.Identity;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.CustomCode;

/// <summary>
/// Proves the script run orchestrator (custom-code.md §3.5): a run executes the active valid version and surfaces
/// its output, recording LastRanAt; a disabled script or one with no valid published version fails closed (Faulted)
/// before reaching the executor.
/// </summary>
public sealed class ScriptRunnerTests
{
    private static readonly Guid Channel = Guid.Parse("0192a000-0000-7000-8000-00000000a001");
    private static readonly DateTimeOffset Now = new(2026, 6, 22, 12, 0, 0, TimeSpan.Zero);

    private static (ScriptRunner Sut, AuthDbContext Db) Build(
        NomNomzBot.Domain.Chat.Interfaces.IChatProvider? chat = null,
        IScriptExecutor? executor = null,
        IScriptExecutionMeter? failingMeter = null,
        IScriptHostBridgeFactory? factory = null,
        params string[] granted
    )
    {
        AuthDbContext db = AuthTestBuilder.NewContext();
        IScriptCapabilityBroker broker = Substitute.For<IScriptCapabilityBroker>();
        broker
            .BuildGrantAsync(
                Arg.Any<Guid>(),
                Arg.Any<IReadOnlyList<string>>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(ci =>
                Result.Success(
                    new ScriptCapabilityGrant(
                        Channel,
                        [
                            .. granted.Select(key => new ScriptCapabilityDescriptor(
                                key,
                                "tos",
                                "ff",
                                true
                            )),
                        ]
                    )
                )
            );
        IScriptExecutionMeter meter = failingMeter ?? Substitute.For<IScriptExecutionMeter>();
        if (failingMeter is null)
            meter
                .CheckSandboxBudgetAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
                .Returns(Result.Success(new QuotaCheck(true, -1, 0, default, default)));
        meter
            .RecordSandboxUsageAsync(
                Arg.Any<Guid>(),
                Arg.Any<long>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success());
        ScriptHostBridgeFactory bridgeFactory = new(
            chat ?? Substitute.For<NomNomzBot.Domain.Chat.Interfaces.IChatProvider>(),
            Substitute.For<NomNomzBot.Application.Economy.Services.ICurrencyAccountService>(),
            Substitute.For<NomNomzBot.Application.Music.Services.IMusicService>(),
            Substitute.For<IHttpClientFactory>(),
            Substitute.For<IScriptStorageService>(),
            Substitute.For<NomNomzBot.Application.Contracts.Tts.ITtsDispatchService>(),
            Substitute.For<NomNomzBot.Application.Widgets.Services.IWidgetService>(),
            Substitute.For<NomNomzBot.Application.Widgets.Services.IWidgetEventNotifier>(),
            Substitute.For<NomNomzBot.Application.Rewards.Services.IRewardService>(),
            Substitute.For<NomNomzBot.Application.Contracts.Analytics.IViewerAnalyticsService>(),
            Substitute.For<NomNomzBot.Application.Tts.Services.ITtsConfigService>(),
            Substitute.For<NomNomzBot.Application.Commands.Services.IScheduledPipelineService>(),
            db,
            Substitute.For<NomNomzBot.Application.Chat.Services.ISevenTvUserPaintResolver>(),
            Substitute.For<IOwnerActionService>(),
            Substitute.For<ITwitchUsersApi>(),
            TestMentionTargets.LoginsOnly(),
            Substitute.For<NomNomzBot.Application.Dashboard.Services.IStreamStatsService>()
        );
        return (
            new(
                db,
                executor ?? new JintScriptExecutor(),
                broker,
                meter,
                factory ?? bridgeFactory,
                new FakeTimeProvider(Now)
            ),
            db
        );
    }

    private static async Task<Guid> SeedAsync(
        AuthDbContext db,
        bool enabled,
        bool withValidVersion,
        string js = "bot.send('hello');"
    )
    {
        CodeScript script = new()
        {
            BroadcasterId = Channel,
            Name = "s",
            Language = "typescript",
            IsEnabled = enabled,
            CreatedAt = Now.UtcDateTime,
            UpdatedAt = Now.UtcDateTime,
        };
        db.CodeScripts.Add(script);
        if (withValidVersion)
        {
            CodeScriptVersion version = new()
            {
                CodeScriptId = script.Id,
                BroadcasterId = Channel,
                Version = 1,
                SourceCode = js,
                CompiledJs = js,
                CompiledHash = "h",
                ValidationStatus = "valid",
                CreatedAt = Now.UtcDateTime,
            };
            db.CodeScriptVersions.Add(version);
            script.CurrentVersionId = version.Id;
        }
        await db.SaveChangesAsync();
        return script.Id;
    }

    private static ScriptInvocation Invocation() =>
        new("exec-1", "u1", "User", [], new Dictionary<string, string>());

    [Fact]
    public async Task Runs_the_active_version_and_records_last_ran()
    {
        (ScriptRunner sut, AuthDbContext db) = Build();
        Guid id = await SeedAsync(db, enabled: true, withValidVersion: true);

        // Warm Jint once. Its first engine construction + JIT is cold-start-heavy; on a loaded CI box that can
        // consume the whole 2s production wall-clock budget before the script's own line runs — flaking
        // Success → Timeout (~1/1700). The warm-up run's result is irrelevant; the asserted run below executes
        // against a hot engine. Deflake only; the production ScriptResourceBudget is untouched (cf. d27f8df).
        await sut.RunAsync(id, Invocation());

        ScriptRunResult r = (await sut.RunAsync(id, Invocation())).Value;

        r.Outcome.Should().Be(ScriptExecutionOutcome.Success);
        r.Output.Should().Be("hello");
        db.CodeScripts.Single().LastRanAt.Should().NotBeNull();
    }

    [Fact]
    public async Task An_executor_failure_is_returned_with_its_code_not_thrown()
    {
        IScriptExecutor executor = Substitute.For<IScriptExecutor>();
        executor
            .ExecuteAsync(
                Arg.Any<ScriptExecutionRequest>(),
                Arg.Any<ScriptCapabilityGrant>(),
                Arg.Any<IScriptHostBridge>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(
                Result.Failure<ScriptExecutionOutcomeResult>("sandbox is down", "SANDBOX_DOWN")
            );
        (ScriptRunner sut, AuthDbContext db) = Build(executor: executor);
        Guid id = await SeedAsync(db, enabled: true, withValidVersion: true);

        Result<ScriptRunResult> result = await sut.RunAsync(id, Invocation());

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be("SANDBOX_DOWN");
        result.ErrorMessage.Should().Be("sandbox is down");
    }

    [Fact]
    public async Task A_reply_from_the_script_threads_under_the_message_that_started_it()
    {
        NomNomzBot.Domain.Chat.Interfaces.IChatProvider chat =
            Substitute.For<NomNomzBot.Domain.Chat.Interfaces.IChatProvider>();
        chat.SendReplyAsync(Channel, "m-9", "thanks!", Arg.Any<CancellationToken>()).Returns(true);
        (ScriptRunner sut, AuthDbContext db) = Build(chat, granted: "chat.reply");
        Guid id = await SeedAsync(
            db,
            enabled: true,
            withValidVersion: true,
            js: "nnz.api.chat.reply('thanks!');"
        );

        ScriptRunResult r = (
            await sut.RunAsync(
                id,
                Invocation() with
                {
                    ReplyTo = new ScriptReplyTarget("m-9", "Bamo"),
                }
            )
        ).Value;

        r.Outcome.Should().Be(ScriptExecutionOutcome.Success, r.ErrorMessage);
        await chat.Received(1)
            .SendReplyAsync(Channel, "m-9", "thanks!", Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task The_metered_run_time_leaves_out_the_wait_inside_a_host_call()
    {
        NomNomzBot.Domain.Chat.Interfaces.IChatProvider chat =
            Substitute.For<NomNomzBot.Domain.Chat.Interfaces.IChatProvider>();
        chat.SendReplyAsync(Channel, "m-9", "thanks!", Arg.Any<CancellationToken>())
            .Returns(async ci =>
            {
                await Task.Delay(2000, ci.Arg<CancellationToken>());
                return true;
            });
        IScriptExecutionMeter meter = Substitute.For<IScriptExecutionMeter>();
        meter
            .CheckSandboxBudgetAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success(new QuotaCheck(true, -1, 0, default, default)));
        List<long> metered = [];
        (ScriptRunner sut, AuthDbContext db) = Build(
            chat,
            failingMeter: meter,
            granted: "chat.reply"
        );
        meter
            .RecordSandboxUsageAsync(
                Channel,
                Arg.Do<long>(metered.Add),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success());
        Guid id = await SeedAsync(
            db,
            enabled: true,
            withValidVersion: true,
            js: "nnz.api.chat.reply('thanks!');"
        );
        ScriptInvocation invocation = Invocation() with
        {
            ReplyTo = new ScriptReplyTarget("m-9", "Viewer"),
        };

        // Warm Jint once so its cold start is not part of the measured run.
        await sut.RunAsync(id, invocation);
        ScriptRunResult r = (await sut.RunAsync(id, invocation)).Value;

        r.Outcome.Should().Be(ScriptExecutionOutcome.Success, r.ErrorMessage);
        metered.Should().HaveCount(2);
        metered[1].Should().BeLessThan(1000);
    }

    [Fact]
    public async Task A_disabled_script_fails_closed()
    {
        (ScriptRunner sut, AuthDbContext db) = Build();
        Guid id = await SeedAsync(db, enabled: false, withValidVersion: true);

        ScriptRunResult r = (await sut.RunAsync(id, Invocation())).Value;

        r.Outcome.Should().Be(ScriptExecutionOutcome.Faulted);
    }

    [Fact]
    public async Task The_run_is_held_to_the_author_of_the_running_version()
    {
        Guid author = Guid.Parse("0192a000-0000-7000-8000-000000009003");
        IScriptHostBridgeFactory factory = Substitute.For<IScriptHostBridgeFactory>();
        IScriptExecutor executor = Substitute.For<IScriptExecutor>();
        executor
            .ExecuteAsync(default!, default!, default!)
            .ReturnsForAnyArgs(
                Result.Failure<ScriptExecutionOutcomeResult>("not run here", "NOT_RUN")
            );
        (ScriptRunner sut, AuthDbContext db) = Build(executor: executor, factory: factory);
        Guid id = await SeedAsync(db, enabled: true, withValidVersion: true);
        db.CodeScriptVersions.Single().AuthorUserId = author;
        await db.SaveChangesAsync();

        await sut.RunAsync(id, Invocation());

        factory.Received(1).Create(Arg.Any<Guid>(), "u1", Arg.Any<ScriptReplyTarget?>(), author);
    }

    [Fact]
    public async Task A_script_with_no_valid_version_fails_closed()
    {
        (ScriptRunner sut, AuthDbContext db) = Build();
        Guid id = await SeedAsync(db, enabled: true, withValidVersion: false);

        ScriptRunResult r = (await sut.RunAsync(id, Invocation())).Value;

        r.Outcome.Should().Be(ScriptExecutionOutcome.Faulted);
    }

    [Fact]
    public async Task A_failed_quota_check_denies_the_run_and_the_script_never_executes()
    {
        IScriptExecutionMeter failing = Substitute.For<IScriptExecutionMeter>();
        failing
            .CheckSandboxBudgetAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(Result.Failure<QuotaCheck>("usage store down", "USAGE_DOWN"));
        IScriptExecutor executor = Substitute.For<IScriptExecutor>();
        (ScriptRunner sut, AuthDbContext db) = Build(executor: executor, failingMeter: failing);
        Guid id = await SeedAsync(db, enabled: true, withValidVersion: true);

        Result<ScriptRunResult> result = await sut.RunAsync(id, Invocation());

        result.IsSuccess.Should().BeTrue();
        result.Value.Outcome.Should().Be(ScriptExecutionOutcome.Denied);
        result.Value.DenialReason.Should().Be(ScriptDenialReason.QuotaExceeded);
        result
            .Value.ErrorMessage.Should()
            .Be("Sandbox execution quota could not be verified, so the script was not run.");
        await executor.DidNotReceiveWithAnyArgs().ExecuteAsync(default!, default!, default!);
    }

    [Fact]
    public async Task A_plan_without_script_time_refuses_the_run_before_it_starts_and_records_nothing()
    {
        IScriptExecutor executor = Substitute.For<IScriptExecutor>();
        FakeTimeProvider clock = new(Now);
        AuthDbContext db = AuthTestBuilder.NewContext();
        ScriptExecutionMeter meter = new(
            new UsageMeteringService(
                db,
                TestTiers.WithLimit("sandbox_exec_ms", 0),
                new RecordingEventBus(),
                clock,
                TestConfiguration.Empty()
            ),
            clock
        );
        ScriptRunner sut = new(
            db,
            executor,
            Substitute.For<IScriptCapabilityBroker>(),
            meter,
            Substitute.For<IScriptHostBridgeFactory>(),
            clock
        );
        Guid id = await SeedAsync(db, enabled: true, withValidVersion: true);

        Result<ScriptRunResult> result = await sut.RunAsync(id, Invocation());

        result.IsSuccess.Should().BeTrue();
        result.Value.Outcome.Should().Be(ScriptExecutionOutcome.Denied);
        result.Value.DenialReason.Should().Be(ScriptDenialReason.QuotaExceeded);
        result.Value.ErrorMessage.Should().Be("Code scripts need the Base plan.");
        await executor.DidNotReceiveWithAnyArgs().ExecuteAsync(default!, default!, default!);
        (await db.UsageRecords.CountAsync()).Should().Be(0);
        (await db.CodeScripts.SingleAsync(s => s.Id == id)).LastRanAt.Should().BeNull();
    }
}
