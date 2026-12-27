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
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Domain.Chat.Interfaces;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Community;
using NomNomzBot.Infrastructure.Community.PipelineActions;
using NomNomzBot.Infrastructure.Tests.Identity;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Community.PipelineActions;

/// <summary>
/// The chain start_chat_poll, wait, end_chat_poll: the time of the poll is often over before the last step, and a
/// next step such as a raid acts on the winner, so a tie must never name one.
/// </summary>
public sealed class EndChatPollActionTests
{
    private static readonly Guid Tenant = Guid.Parse("019f7f00-7777-7000-8000-000000000701");

    [Theory]
    [InlineData(1, "winner", "Factorio", "Factorio: 2, Peak: 0")]
    [InlineData(2, "tie", "", "Factorio: 1, Peak: 1")]
    public async Task A_poll_whose_time_is_over_still_hands_on_its_result(
        int secondVote,
        string outcome,
        string winner,
        string results
    )
    {
        FakeTimeProvider time = new(new(2026, 12, 27, 12, 0, 0, TimeSpan.Zero));
        ChatPollService polls = new(
            AuthTestBuilder.NewContext(),
            Substitute.For<IChannelRegistry>(),
            Substitute.For<IChatProvider>(),
            time,
            Substitute.For<IEventBus>(),
            NullLogger<ChatPollService>.Instance
        );
        PipelineExecutionContext run = new()
        {
            BroadcasterId = Tenant,
            TriggeredByUserId = "tw-1",
            TriggeredByDisplayName = "Viewer",
            MessageId = "m1",
            RawMessage = "!vote",
        };
        ActionDefinition start = new()
        {
            Type = "start_chat_poll",
            Parameters = new()
            {
                ["question"] = JsonSerializer.SerializeToElement("Next game?"),
                ["options"] = JsonSerializer.SerializeToElement<string[]>([
                    "Factorio",
                    "Peak",
                    "{args.3}",
                ]),
                ["duration_seconds"] = JsonSerializer.SerializeToElement(60),
            },
        };

        ActionResult started = await new StartChatPollAction(polls).ExecuteAsync(run, start);
        started.Succeeded.Should().BeTrue(started.ErrorMessage);
        Guid pollId = Guid.Parse(run.Variables["chat_poll.id"]);
        await polls.RecordVoteAsync(Tenant, pollId, "twitch", "viewer-1", 1);
        await polls.RecordVoteAsync(Tenant, pollId, "twitch", "viewer-2", secondVote);
        time.Advance(TimeSpan.FromSeconds(61));

        ActionResult ended = await new EndChatPollAction(polls).ExecuteAsync(
            run,
            new() { Type = "end_chat_poll" }
        );

        ended.Succeeded.Should().BeTrue(ended.ErrorMessage);
        run.Variables["chat_poll.outcome"].Should().Be(outcome);
        run.Variables["chat_poll.winner"].Should().Be(winner);
        run.Variables["chat_poll.results"].Should().Be(results);
    }
}
