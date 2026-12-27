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

using System.Text.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Time.Testing;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.CustomCode;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Domain.Chat.Interfaces;
using NomNomzBot.Domain.CustomCode.Entities;
using NomNomzBot.Domain.CustomCode.Enums;
using NomNomzBot.Infrastructure.CustomCode;
using NomNomzBot.Infrastructure.CustomCode.Jint;
using NomNomzBot.Infrastructure.CustomCode.PipelineActions;
using NomNomzBot.Infrastructure.Platform.Auth;
using NomNomzBot.Infrastructure.Platform.Persistence;
using NomNomzBot.Infrastructure.Tests.Chat;
using NomNomzBot.Infrastructure.Tests.Platform;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.CustomCode;

/// <summary>
/// A request from a linked YouTube channel runs the scripts of the Twitch channel that owns its config, and
/// answers in the YouTube chat. A channel that is not linked never reaches another streamer's script.
/// </summary>
public sealed class ScriptRunnerLinkedChannelTests
{
    private static readonly DateTimeOffset Now = new(2026, 6, 22, 12, 0, 0, TimeSpan.Zero);

    private static ScriptRunner Build(
        AppDbContext db,
        CurrentTenantService tenant,
        IChatProvider chat
    )
    {
        IScriptCapabilityBroker broker = Substitute.For<IScriptCapabilityBroker>();
        broker
            .BuildGrantAsync(
                Arg.Any<Guid>(),
                Arg.Any<IReadOnlyList<string>>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(
                Result.Success(
                    new ScriptCapabilityGrant(
                        LinkedChannelsDatabase.Twitch,
                        [new("chat.reply", "tos", "ff", true)]
                    )
                )
            );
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
            chat,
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
            new FakeTimeProvider(Now),
            tenant: tenant
        );
    }

    private static async Task<Guid> SeedTwitchScriptAsync(LinkedChannelsDatabase database)
    {
        await using AppDbContext db = database.NewContext();
        CodeScript script = new()
        {
            BroadcasterId = LinkedChannelsDatabase.Twitch,
            Name = "s",
            IsEnabled = true,
            CreatedAt = Now.UtcDateTime,
            UpdatedAt = Now.UtcDateTime,
        };
        CodeScriptVersion version = new()
        {
            CodeScriptId = script.Id,
            BroadcasterId = LinkedChannelsDatabase.Twitch,
            Version = 1,
            SourceCode = "NomNomz.api.chat.reply('thanks!');",
            CompiledJs = "NomNomz.api.chat.reply('thanks!');",
            CompiledHash = "h",
            ValidationStatus = "valid",
            DeclaredCapabilitiesJson = "[\"chat.reply\"]",
            CreatedAt = Now.UtcDateTime,
        };
        db.CodeScripts.Add(script);
        db.CodeScriptVersions.Add(version);
        await db.SaveChangesAsync();
        script.CurrentVersionId = version.Id;
        await db.SaveChangesAsync();
        return script.Id;
    }

    private static ScriptInvocation Invocation() =>
        new("exec-1", "u1", "User", [], new Dictionary<string, string>())
        {
            ReplyTo = new("m-9", "Bamo"),
        };

    [Fact]
    public async Task A_linked_channels_command_and_step_run_the_owners_script_in_their_own_chat()
    {
        using LinkedChannelsDatabase database = new();
        Guid id = await SeedTwitchScriptAsync(database);
        CurrentTenantService tenant = new();
        tenant.SetTenant(LinkedChannelsDatabase.YouTube);
        await using AppDbContext db = database.NewRequestContext(tenant);
        IChatProvider chat = Substitute.For<IChatProvider>();
        chat.SendReplyAsync(
                LinkedChannelsDatabase.YouTube,
                "m-9",
                "thanks!",
                Arg.Any<CancellationToken>()
            )
            .Returns(true);
        ScriptRunner sut = Build(db, tenant, chat);

        // A "code" command calls the runner itself; a run_code step goes through the action.
        Result<ScriptRunResult> command = await sut.RunAsync(
            id,
            LinkedChannelsDatabase.YouTube,
            Invocation()
        );
        ActionResult step = await new RunCodeAction(sut).ExecuteAsync(
            new()
            {
                BroadcasterId = LinkedChannelsDatabase.YouTube,
                TriggeredByUserId = "u1",
                TriggeredByDisplayName = "Bamo",
                MessageId = "m-9",
                RawMessage = "!cmd",
            },
            new()
            {
                Type = "run_code",
                Parameters = new Dictionary<string, JsonElement>
                {
                    ["code_script_id"] = JsonSerializer.SerializeToElement(id.ToString()),
                },
            }
        );

        command.IsSuccess.Should().BeTrue(command.ErrorMessage);
        command.Value.Outcome.Should().Be(ScriptExecutionOutcome.Success);
        step.Succeeded.Should().BeTrue(step.ErrorMessage);
        await chat.Received(2)
            .SendReplyAsync(
                LinkedChannelsDatabase.YouTube,
                "m-9",
                "thanks!",
                Arg.Any<CancellationToken>()
            );
        tenant.BroadcasterId.Should().Be(LinkedChannelsDatabase.YouTube);
    }

    [Fact]
    public async Task A_channel_that_is_not_linked_cannot_run_the_script()
    {
        using LinkedChannelsDatabase database = new();
        Guid id = await SeedTwitchScriptAsync(database);
        CurrentTenantService tenant = new();
        tenant.SetTenant(LinkedChannelsDatabase.UnlinkedYouTube);
        await using AppDbContext db = database.NewRequestContext(tenant);
        IChatProvider chat = Substitute.For<IChatProvider>();
        ScriptRunner sut = Build(db, tenant, chat);

        Result<ScriptRunResult> result = await sut.RunAsync(
            id,
            LinkedChannelsDatabase.UnlinkedYouTube,
            Invocation()
        );

        result.ErrorCode.Should().Be("NOT_FOUND");
        chat.ReceivedCalls().Should().BeEmpty();
        await using AppDbContext check = database.NewContext();
        (await check.CodeScripts.SingleAsync()).LastRanAt.Should().BeNull();
    }
}
