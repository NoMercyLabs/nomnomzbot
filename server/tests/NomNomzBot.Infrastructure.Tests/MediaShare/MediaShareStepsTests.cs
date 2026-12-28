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
using Microsoft.Extensions.DependencyInjection;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.MediaShare.Services;
using NomNomzBot.Domain.MediaShare.Entities;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.MediaShare;
using NomNomzBot.Infrastructure.MediaShare.PipelineActions;
using NomNomzBot.Infrastructure.Tests.Economy;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.MediaShare;

/// <summary>The steps that manage media share, on the real media share service and database.</summary>
public sealed class MediaShareStepsTests : IDisposable
{
    private readonly MoneyHistoryFixture _fixture = new(services =>
    {
        services.AddSingleton(Substitute.For<IMediaSourceResolver>());
        services.AddSingleton(Substitute.For<IChannelRegistry>());
        services.AddScoped<IMediaShareService, MediaShareService>();
    });

    public MediaShareStepsTests() => _fixture.AddChannel();

    public void Dispose() => _fixture.Dispose();

    [Fact]
    public async Task Switching_on_keeps_the_other_settings()
    {
        _fixture.Db.MediaShareConfigs.Add(
            new()
            {
                BroadcasterId = MoneyHistoryFixture.Channel,
                IsEnabled = false,
                MaxDurationSeconds = 90,
                MaxQueueLength = 7,
                EligibilityJson = """{"minRole":"subscriber"}""",
            }
        );
        await _fixture.Db.SaveChangesAsync();

        ActionResult result = await RunAsync<SwitchMediaShareAction>("message-1", ("state", "on"));

        result.Succeeded.Should().BeTrue(result.ErrorMessage);
        MediaShareConfig saved = _fixture.Db.MediaShareConfigs.AsNoTracking().Single();
        saved.IsEnabled.Should().BeTrue();
        saved.MaxDurationSeconds.Should().Be(90);
        saved.MaxQueueLength.Should().Be(7);
        saved.EligibilityJson.Should().Be("""{"minRole":"subscriber"}""");
    }

    // Each call is a new run in a new scope, as when the same trigger is delivered again.
    private async Task<ActionResult> RunAsync<TAction>(
        string messageId,
        params (string Key, string Value)[] parameters
    )
        where TAction : ICommandAction
    {
        using IServiceScope scope = _fixture.Services.CreateScope();
        TAction action = ActivatorUtilities.CreateInstance<TAction>(scope.ServiceProvider);
        PipelineExecutionContext run = new()
        {
            BroadcasterId = MoneyHistoryFixture.Channel,
            TriggeredByUserId = "",
            TriggeredByDisplayName = "Mod",
            MessageId = messageId,
            RawMessage = "!step",
        };

        return await action.ExecuteAsync(
            run,
            new()
            {
                Type = action.ActionType,
                Parameters = parameters.ToDictionary(
                    parameter => parameter.Key,
                    parameter => JsonSerializer.SerializeToElement(parameter.Value)
                ),
            }
        );
    }
}
