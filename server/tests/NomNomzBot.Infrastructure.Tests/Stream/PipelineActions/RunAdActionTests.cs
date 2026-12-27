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
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Infrastructure.Stream.PipelineActions;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Stream.PipelineActions;

/// <summary>An ad costs viewers and earns money, so <c>run_ad</c> never starts one nobody chose.</summary>
public sealed class RunAdActionTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("0")]
    [InlineData("45")]
    [InlineData("{args.1}")]
    public async Task Without_a_length_Twitch_takes_no_ad_starts(string? length)
    {
        ITwitchAdsApi ads = Substitute.For<ITwitchAdsApi>();
        RunAdAction step = new(ads, Substitute.For<IApplicationDbContext>());
        ActionDefinition action = new() { Type = "run_ad", Parameters = [] };
        if (length is not null)
            action.Parameters["length_seconds"] = JsonSerializer.SerializeToElement(length);

        ActionResult result = await step.ExecuteAsync(
            new()
            {
                BroadcasterId = Guid.Parse("0192a000-0000-7000-8000-00000000b701"),
                TriggeredByUserId = "tw-1",
                TriggeredByDisplayName = "Viewer",
                MessageId = "m1",
                RawMessage = "!ad",
            },
            action
        );

        result.Succeeded.Should().BeFalse();
        ads.ReceivedCalls().Should().BeEmpty();
    }
}
