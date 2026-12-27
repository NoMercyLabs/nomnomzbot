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

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Domain.Community.Events;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Platform.Eventing;
using NomNomzBot.Infrastructure.Platform.Templating.Helpers.LiveEvents;

namespace NomNomzBot.Infrastructure.Community.EventHandlers;

/// <summary>
/// Handles poll lifecycle events.
/// Executes the event_response:poll_begin / poll_end pipeline if configured.
/// </summary>
public sealed class PollBeganHandler
    : TwitchAlertHandlerBase<PollBeganEvent>,
        IEventHandler<PollBeganEvent>
{
    protected override string EventTypeKey => "channel.poll.begin";

    public PollBeganHandler(IServiceScopeFactory s, IPipelineEngine p, ILogger<PollBeganHandler> l)
        : base(s, p, l) { }

    protected override string? GetUserId(PollBeganEvent e) => e.BroadcasterId.ToString();

    protected override string? GetUserDisplayName(PollBeganEvent e) => null;

    protected override Dictionary<string, string> BuildVariables(PollBeganEvent e) =>
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["poll.id"] = e.PollId,
            ["poll.title"] = e.Title,
            ["poll.duration"] = HumanDuration(e.DurationSeconds),
            ["poll.choices"] = string.Join(", ", e.Choices.Select(c => c.Title)),
        };

    protected override PollBeganEvent SampleEvent(DateTimeOffset now) =>
        new()
        {
            PollId = "ed961efd-8a3f-4cf5-a9d0-e616c590cd2a",
            Title = "Which game next?",
            Choices = [new("c1", "Elden Ring", 0, 0), new("c2", "Hades II", 0, 0)],
            DurationSeconds = 120,
            EndsAt = now.AddMinutes(2),
        };

    public Task HandleAsync(PollBeganEvent @event, CancellationToken ct = default) =>
        HandleCoreAsync(@event, ct);
}

/// <summary>Handles poll ended events and optionally posts results to chat.</summary>
public sealed class PollEndedHandler
    : TwitchAlertHandlerBase<PollEndedEvent>,
        IEventHandler<PollEndedEvent>
{
    protected override string EventTypeKey => "channel.poll.end";

    public PollEndedHandler(IServiceScopeFactory s, IPipelineEngine p, ILogger<PollEndedHandler> l)
        : base(s, p, l) { }

    protected override string? GetUserId(PollEndedEvent e) => e.BroadcasterId.ToString();

    protected override string? GetUserDisplayName(PollEndedEvent e) => null;

    protected override Dictionary<string, string> BuildVariables(PollEndedEvent e)
    {
        PollChoice? winner = ChatPollLeaders.WinnerOf(e.Choices);
        int total = e.Choices.Sum(c => c.Votes);
        string winnerPercentage = string.Empty;
        if (winner is not null)
            winnerPercentage = $" ({PollText.Percent(winner.Votes, total)})";
        // The lines say "Nobody voted" for an empty winner; a tie names nobody.
        string noWinner = total == 0 ? string.Empty : ChatPollLeaders.NoWinner;

        return new(StringComparer.OrdinalIgnoreCase)
        {
            ["poll.id"] = e.PollId,
            ["poll.title"] = e.Title,
            ["poll.status"] = e.Status,
            ["poll.winner"] = winner?.Title ?? noWinner,
            ["poll.winner.votes"] = winner?.Votes.ToString() ?? "0",
            ["poll.winner.percentage"] = winnerPercentage,
            ["poll.results"] = string.Join(
                " | ",
                e.Choices.Select(c =>
                    (total == 0) switch
                    {
                        true => $"{c.Title}: {c.Votes}",
                        false => $"{c.Title}: {c.Votes} ({PollText.Percent(c.Votes, total)})",
                    }
                )
            ),
        };
    }

    /// <summary>Only a poll that ran to its end announces a winner; a terminated or archived one stays silent.</summary>
    protected override bool Responds(PollEndedEvent e) =>
        string.Equals(e.Status, "completed", StringComparison.OrdinalIgnoreCase);

    protected override PollEndedEvent SampleEvent(DateTimeOffset now) =>
        new()
        {
            PollId = "ed961efd-8a3f-4cf5-a9d0-e616c590cd2a",
            Title = "Which game next?",
            Status = "completed",
            Choices = [new("c1", "Elden Ring", 14, 3), new("c2", "Hades II", 31, 8)],
            WinningChoiceId = "c2",
        };

    public Task HandleAsync(PollEndedEvent @event, CancellationToken ct = default) =>
        HandleCoreAsync(@event, ct);
}
