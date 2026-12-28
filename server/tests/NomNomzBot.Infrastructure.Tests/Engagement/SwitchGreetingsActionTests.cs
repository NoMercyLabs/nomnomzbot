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
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Abstractions.RateLimiting;
using NomNomzBot.Application.Engagement.Dtos;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Engagement;
using NomNomzBot.Infrastructure.Engagement.PipelineActions;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Engagement;

public sealed class SwitchGreetingsActionTests
{
    private static readonly Guid Channel = Guid.Parse("0192b100-0000-7000-8000-00000000c0e1");

    [Fact]
    public async Task One_greeting_goes_off_and_every_other_setting_stays()
    {
        await using EngagementTestDbContext db = EngagementTestDbContext.New();
        EngagementService service = new(
            db,
            Substitute.For<IEventBus>(),
            Substitute.For<ICooldownManager>()
        );
        await service.UpdateConfigAsync(Channel, new(true, true, false, [5, 10], 45));
        SwitchGreetingsAction step = new(Substitute.For<IChannelRegistry>(), service);
        PipelineExecutionContext run = new()
        {
            BroadcasterId = Channel,
            TriggeredByUserId = "111",
            TriggeredByDisplayName = "Alice",
            MessageId = "m1",
            RawMessage = "!greet",
            CancellationToken = default,
        };

        ActionResult result = await step.ExecuteAsync(
            run,
            new()
            {
                Type = "switch_greetings",
                Parameters = new()
                {
                    ["greeting"] = JsonSerializer.SerializeToElement("first_time"),
                    ["state"] = JsonSerializer.SerializeToElement("off"),
                },
            }
        );

        result.Succeeded.Should().BeTrue();
        run.Variables["switch.state"].Should().Be("off");
        EngagementConfigDto saved = (await service.GetConfigAsync(Channel)).Value;
        saved.Should().BeEquivalentTo(new EngagementConfigDto(false, true, false, [5, 10], 45));
    }
}
