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
using Microsoft.EntityFrameworkCore;
using NomNomzBot.Application.Abstractions.Content;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Domain.Commands.Entities;

namespace NomNomzBot.Infrastructure.Content.Commands;

/// <summary>
/// Links the moderator anniversary lines a channel brought over from the old bot to the anniversary itself. The
/// lines arrived as pick lists and the response arrived switched on but empty, so nothing happened on the day.
/// The supplied pipeline queues the moderator's most-requested song, announces a line that fits their time as a
/// moderator, and gives them a shoutout. Every step is an ordinary block.
/// </summary>
/// <remarks>
/// Only a response that is on and empty, on a channel that holds all the lists, is wired; a channel that deleted
/// the pipeline is left alone. The flow is not in <see cref="SuppliedEventFlow.For"/>, because a channel without
/// the lists has nothing to pick from: its reset gives the plain chat line. Order 88, after the cheer seeder.
/// </remarks>
public sealed class ModeratorAnniversaryFlowSeeder(IApplicationDbContext db) : ISeeder
{
    private const string EventType = "engagement.modiversary";
    private const string QueuedLines = "modiversary-track-append";
    private const string NoHistoryLines = "modiversary-track-skip-no-history";
    private const string MusicDownLines = "modiversary-track-skip-spotify-down";

    /// <summary>The lines and the banner color per time as a moderator; the last tier has no upper month.</summary>
    private static readonly IReadOnlyList<Tier> Tiers =
    [
        new("modiversary-rookie", "primary", 12),
        new("modiversary-veteran", "blue", 60),
        new("modiversary-relic", "purple", 119),
        new("modiversary-ancient", "orange", null),
    ];

    private static readonly List<string> NeededLists =
    [
        .. Tiers.Select(tier => tier.List),
        QueuedLines,
        NoHistoryLines,
        MusicDownLines,
    ];

    internal static readonly SuppliedEventFlow Flow = new(
        EventType,
        "Moderator anniversary",
        "Celebrates a moderator: their most-requested song, a line that fits their time as a "
            + "moderator, and a shoutout.",
        (pipelineId, channelId, _) => new StepList(pipelineId, channelId).Celebration()
    );

    public int Order => 88;

    public async Task SeedAsync(CancellationToken ct = default)
    {
        List<EventResponse> responses = await db
            .EventResponses.Where(response =>
                response.EventType == EventType
                && response.IsEnabled
                && response.PipelineId == null
                && string.IsNullOrEmpty(response.Message)
                && db.PickLists.Count(list =>
                    list.BroadcasterId == response.BroadcasterId && NeededLists.Contains(list.Name)
                ) == NeededLists.Count
                && !db
                    .Pipelines.IgnoreQueryFilters()
                    .Any(pipeline =>
                        pipeline.BroadcasterId == response.BroadcasterId
                        && pipeline.Name == Flow.PipelineName
                        && pipeline.DeletedAt != null
                    )
            )
            .ToListAsync(ct);

        foreach (EventResponse response in responses)
        {
            await Flow.BindAsync(db, response, ct);
            response.FollowsPlatformDefault = false;
        }

        await db.SaveChangesAsync(ct);
    }

    private sealed record Tier(string List, string Color, int? UpToMonths);

    /// <summary>Where a step stands: at the top, or in one arm of an <c>if</c>.</summary>
    private readonly record struct Lane(Guid? ParentId, string? Branch)
    {
        public static Lane Then(PipelineStep step) => new(step.Id, "then");

        public static Lane Else(PipelineStep step) => new(step.Id, "else");
    }

    private sealed class StepList(Guid pipelineId, Guid channelId)
    {
        private readonly List<PipelineStep> _steps = [];

        public List<PipelineStep> Celebration()
        {
            Lane top = new(null, null);
            Add(top, "song_request_favorite").ContinueOnError = true;
            // The lines came from the old bot and use its short names.
            Set(top, "months", "{engagement.months}");
            Set(top, "years", "{engagement.years}");
            Set(top, "track", "{music.favorite.track}");
            Set(top, "artist", "{music.favorite.artist}");

            PipelineStep queued = If(top, "{music.favorite.outcome}", "eq", "queued");
            Pick(Lane.Then(queued), QueuedLines, "song_line");
            PipelineStep none = If(Lane.Else(queued), "{music.favorite.outcome}", "eq", "none");
            Pick(Lane.Then(none), NoHistoryLines, "song_line");
            Pick(Lane.Else(none), MusicDownLines, "song_line");

            Lane lane = top;
            foreach (Tier tier in Tiers)
            {
                Lane answer = lane;
                if (tier.UpToMonths is { } months)
                {
                    PipelineStep fits = If(lane, "{engagement.months}", "lte", months.ToString());
                    answer = Lane.Then(fits);
                    lane = Lane.Else(fits);
                }

                Pick(answer, tier.List, "line");
                Add(
                    answer,
                    "announce",
                    ("message", "{line} {song_line}"),
                    ("color", tier.Color)
                ).ContinueOnError = true;
            }

            // The old bot spoke every shoutout.
            Add(
                top,
                "shoutout",
                ("user_id", "{user.id}"),
                ("priority", true),
                ("tts", true)
            ).ContinueOnError = true;
            return _steps;
        }

        private void Set(Lane lane, string name, string value) =>
            Add(lane, "set_variable", ("name", name), ("value", value));

        private void Pick(Lane lane, string list, string variable) =>
            Add(lane, "pick_from_list", ("list", list), ("variable", variable));

        private PipelineStep If(Lane lane, string left, string comparison, string right)
        {
            PipelineStep step = Add(lane, "comparison");
            step.BlockKind = "if";
            step.Conditions =
            [
                new()
                {
                    PipelineStepId = step.Id,
                    BroadcasterId = channelId,
                    ConditionType = "comparison",
                    LeftOperand = left,
                    Operator = comparison,
                    RightOperand = right,
                    Order = 0,
                },
            ];
            return step;
        }

        private PipelineStep Add(
            Lane lane,
            string actionType,
            params (string Key, object Value)[] config
        )
        {
            PipelineStep step = new()
            {
                Id = Guid.CreateVersion7(),
                PipelineId = pipelineId,
                BroadcasterId = channelId,
                ParentStepId = lane.ParentId,
                Branch = lane.Branch,
                ActionType = actionType,
                ConfigJson = JsonSerializer.Serialize(
                    config.ToDictionary(field => field.Key, field => field.Value)
                ),
                Order = _steps.Count,
                IsEnabled = true,
            };
            _steps.Add(step);
            return step;
        }
    }
}
