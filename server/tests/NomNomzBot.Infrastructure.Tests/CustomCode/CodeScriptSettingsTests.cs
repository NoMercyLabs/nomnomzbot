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
using NomNomzBot.Application.Abstractions.Auth;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.CustomCode;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Domain.CustomCode.Entities;
using NomNomzBot.Infrastructure.CustomCode;
using NomNomzBot.Infrastructure.CustomCode.Jint;
using NomNomzBot.Infrastructure.Tests.Chat;
using NomNomzBot.Infrastructure.Tests.Identity;
using NomNomzBot.Infrastructure.Widgets.Bundling;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.CustomCode;

/// <summary>
/// A code script declares its settings form in its own code with <c>NomNomz.defineSettings({ fields })</c>. Proves the
/// whole flow over the real esbuild, Jint and in-memory database: the save stores the three declared fields, the
/// detail read returns them, a values PUT with a wrong type is refused and stores nothing, and a run reads the saved
/// value (and a default for an untouched field) through <c>NomNomz.settings</c>.
/// </summary>
public sealed class CodeScriptSettingsTests
{
    private static readonly Guid Channel = Guid.Parse("0192a000-0000-7000-8000-0000000090c3");
    private static readonly DateTimeOffset Now = new(2026, 12, 4, 12, 0, 0, TimeSpan.Zero);

    private const string Code = """
        NomNomz.defineSettings({
          fields: [
            { key: 'greeting', label: 'Greeting', type: 'text', default: 'hi' },
            { key: 'times', label: 'Times', type: 'number', default: 2, min: 1, max: 5 },
            { key: 'loud', label: 'Loud', type: 'bool', default: false },
          ],
        });
        bot.send(NomNomz.settings.greeting + ':' + NomNomz.settings.times + ':' + NomNomz.settings.loud);
        """;

    private static CodeScriptService ServiceFor(AuthDbContext db)
    {
        ICurrentTenantService tenant = Substitute.For<ICurrentTenantService>();
        tenant.BroadcasterId.Returns(Channel);
        return new(
            db,
            tenant,
            new JintScriptExecutor(),
            ScriptBundlers.Real(),
            new RecordingEventBus(),
            new FakeTimeProvider(Now),
            new WidgetDependencyAllowlist(),
            new ScriptBudget(),
            ScriptBundlers.Stripper()
        );
    }

    private static ScriptRunner RunnerFor(AuthDbContext db)
    {
        IScriptCapabilityBroker broker = Substitute.For<IScriptCapabilityBroker>();
        broker
            .BuildGrantAsync(
                Arg.Any<Guid>(),
                Arg.Any<IReadOnlyList<string>>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success(new ScriptCapabilityGrant(Channel, [])));
        IScriptExecutionMeter meter = Substitute.For<IScriptExecutionMeter>();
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
            Substitute.For<NomNomzBot.Domain.Chat.Interfaces.IChatProvider>(),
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
        return new(
            db,
            new JintScriptExecutor(),
            broker,
            meter,
            bridgeFactory,
            new FakeTimeProvider(Now)
        );
    }

    private static async Task<Guid> SaveScriptAsync(CodeScriptService sut, string code)
    {
        Dictionary<string, string> files = new() { ["index.ts"] = code };
        Result<CodeScriptDetailDto> created = await sut.CreateProjectAsync(
            "greeter",
            null,
            new(files, new("index.ts", "script", "typescript", []))
        );
        created.IsSuccess.Should().BeTrue(created.ErrorMessage);
        await sut.SetEnabledAsync(created.Value.Id, true);
        return created.Value.Id;
    }

    private static Task<Result<ScriptRunResult>> RunAsync(ScriptRunner runner, Guid scriptId) =>
        runner.RunAsync(
            scriptId,
            Channel,
            new("run-1", "42", "Viewer", [], new Dictionary<string, string>())
        );

    [Fact]
    public async Task ADeclaredForm_IsStored_Returned_Validated_AndReadByTheRun()
    {
        AuthDbContext db = AuthTestBuilder.NewContext();
        CodeScriptService sut = ServiceFor(db);
        Guid scriptId = await SaveScriptAsync(sut, Code);

        // The save stored the three declared fields on the published version.
        CodeScriptVersion version = db.CodeScriptVersions.Single(v => v.CodeScriptId == scriptId);
        version.SettingsSchemaJson.Should().NotBeNullOrEmpty();

        // The detail read returns the same three fields, with their types and defaults.
        CodeScriptDetailDto detail = (await sut.GetAsync(scriptId)).Value;
        detail
            .SettingsFields.Select(f => (f.Key, f.Type))
            .Should()
            .Equal(("greeting", "text"), ("times", "number"), ("loud", "bool"));
        detail.SettingsFields.Single(f => f.Key == "times").Max.Should().Be(5);
        detail.SettingsValues.Should().BeEmpty();

        // A value of the wrong type, and one outside the declared range, are refused and store nothing.
        Result<CodeScriptDetailDto> wrongType = await sut.SaveSettingsAsync(
            scriptId,
            new Dictionary<string, object?> { ["times"] = "many" }
        );
        wrongType.IsFailure.Should().BeTrue();
        wrongType.ErrorCode.Should().Be("VALIDATION_FAILED");
        (await sut.SaveSettingsAsync(scriptId, new Dictionary<string, object?> { ["times"] = 9 }))
            .IsFailure.Should()
            .BeTrue();
        (
            await sut.SaveSettingsAsync(
                scriptId,
                new Dictionary<string, object?> { ["unknown"] = true }
            )
        )
            .IsFailure.Should()
            .BeTrue();
        db.CodeScripts.Single(s => s.Id == scriptId).SettingsJson.Should().BeNull();

        // A run with nothing saved reads the declared defaults.
        ScriptRunner runner = RunnerFor(db);
        (await RunAsync(runner, scriptId)).Value.Output.Should().Be("hi:2:false");

        // A valid save is returned on the detail, and the next run reads it; the untouched fields keep defaults.
        Result<CodeScriptDetailDto> saved = await sut.SaveSettingsAsync(
            scriptId,
            new Dictionary<string, object?> { ["greeting"] = "welcome", ["times"] = 4 }
        );
        saved.IsSuccess.Should().BeTrue(saved.ErrorMessage);
        saved.Value.SettingsValues["greeting"].Should().Be("welcome");
        (await RunAsync(runner, scriptId)).Value.Output.Should().Be("welcome:4:false");
    }
}
