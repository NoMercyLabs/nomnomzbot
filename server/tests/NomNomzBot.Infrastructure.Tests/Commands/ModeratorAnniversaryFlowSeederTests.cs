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

using System.Text.RegularExpressions;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using NomNomzBot.Application.Abstractions.Localization;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Abstractions.Templating;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.PickLists.Services;
using NomNomzBot.Domain.Commands.Entities;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Content.Commands;
using NomNomzBot.Infrastructure.PickLists.PipelineActions;
using NomNomzBot.Infrastructure.Platform.Pipeline;
using NomNomzBot.Infrastructure.Platform.Pipeline.CoreActions;
using NomNomzBot.Infrastructure.Tests.Content;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Commands;

/// <summary>
/// Stoney, 2026-12-27: "i had a special action on my old bot for mod aniversaries. it is not happening". The
/// response was on and empty. The seeder links the old lines to it, and the pipeline that comes out says the line
/// of the right tier and gives the shoutout.
/// </summary>
public sealed partial class ModeratorAnniversaryFlowSeederTests
{
    private const string EventType = "engagement.modiversary";
    private static readonly Guid Tenant = Guid.Parse("019f4b00-7777-7000-8000-000000000002");

    private static readonly string[] Lists =
    [
        "modiversary-rookie",
        "modiversary-veteran",
        "modiversary-relic",
        "modiversary-ancient",
        "modiversary-track-append",
        "modiversary-track-skip-no-history",
        "modiversary-track-skip-spotify-down",
    ];

    private static async Task<SeedTestDbContext> ChannelAsync(
        bool enabled = true,
        string? message = null,
        int lists = 7
    )
    {
        SeedTestDbContext db = SeedTestDbContext.New();
        db.Channels.Add(
            new()
            {
                Id = Tenant,
                OwnerUserId = Tenant,
                Name = "anniversary-channel",
                NameNormalized = "anniversary-channel",
            }
        );
        db.EventResponses.Add(
            new()
            {
                Id = Guid.CreateVersion7(),
                BroadcasterId = Tenant,
                EventType = EventType,
                ResponseType = "chat_message",
                Message = message,
                IsEnabled = enabled,
            }
        );
        foreach (string list in Lists.Take(lists))
            db.PickLists.Add(
                new()
                {
                    Id = Guid.CreateVersion7(),
                    BroadcasterId = Tenant,
                    Name = list,
                    Items = ["a line"],
                }
            );
        await db.SaveChangesAsync();
        return db;
    }

    [Theory]
    [InlineData(6, "queued", "rookie: Maya 6, track-append: Song by Band", "primary")]
    [InlineData(24, "none", "veteran: Maya 24, track-skip-no-history: Song by Band", "blue")]
    [InlineData(72, "queued", "relic: Maya 72, track-append: Song by Band", "purple")]
    [InlineData(
        120,
        "unavailable",
        "ancient: Maya 120, track-skip-spotify-down: Song by Band",
        "orange"
    )]
    public async Task An_anniversary_announces_the_line_of_its_tier_and_gives_a_shoutout(
        int months,
        string songOutcome,
        string expected,
        string color
    )
    {
        SeedTestDbContext db = await ChannelAsync();
        await new ModeratorAnniversaryFlowSeeder(db).SeedAsync();

        EventResponse response = db.EventResponses.Single();
        response.ResponseType.Should().Be("pipeline");
        response.IsEnabled.Should().BeTrue();
        Pipeline pipeline = db.Pipelines.Single();
        response.PipelineId.Should().Be(pipeline.Id);

        List<string> done = [];
        PipelineExecutionResult result = await Engine(db, songOutcome, done)
            .ExecuteAsync(
                new()
                {
                    BroadcasterId = Tenant,
                    TriggeredByUserId = "100000007",
                    TriggeredByDisplayName = "Maya",
                    // As the event response executor runs it: with the id, so the branches count.
                    PipelineId = pipeline.Id,
                    PipelineJson = pipeline.GraphJsonCache!,
                    MessageId = "m1",
                    RawMessage = "",
                    InitialVariables = new(StringComparer.OrdinalIgnoreCase)
                    {
                        ["user"] = "Maya",
                        ["user.id"] = "100000007",
                        ["engagement.months"] = months.ToString(),
                        ["engagement.years"] = "1",
                    },
                }
            );

        result.Outcome.Should().Be(PipelineOutcome.Completed, result.ErrorMessage);
        done.Should().Equal("song", $"announce {color} {expected}", "shoutout 100000007");
    }

    [Fact]
    public async Task A_second_start_adds_nothing_and_a_deleted_pipeline_stays_away()
    {
        SeedTestDbContext db = await ChannelAsync();
        await new ModeratorAnniversaryFlowSeeder(db).SeedAsync();
        await new ModeratorAnniversaryFlowSeeder(db).SeedAsync();
        db.Pipelines.Should().ContainSingle();

        db.Pipelines.Single().DeletedAt = new DateTime(2027, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        db.EventResponses.Single().PipelineId = null;
        await db.SaveChangesAsync();
        await new ModeratorAnniversaryFlowSeeder(db).SeedAsync();

        db.EventResponses.Single().PipelineId.Should().BeNull();
    }

    [Theory]
    [InlineData(false, null, 7)]
    [InlineData(true, "My own line", 7)]
    [InlineData(true, null, 6)]
    public async Task A_response_that_is_off_has_its_own_text_or_misses_lines_is_left_alone(
        bool enabled,
        string? message,
        int lists
    )
    {
        SeedTestDbContext db = await ChannelAsync(enabled, message, lists);

        await new ModeratorAnniversaryFlowSeeder(db).SeedAsync();

        db.Pipelines.Should().BeEmpty();
        EventResponse response = db.EventResponses.Single();
        response.IsEnabled.Should().Be(enabled);
        response.Message.Should().Be(message);
    }

    private static PipelineEngine Engine(
        SeedTestDbContext db,
        string songOutcome,
        List<string> done
    )
    {
        ITemplateResolver resolver = Substitute.For<ITemplateResolver>();
        resolver
            .ResolveAsync(
                Arg.Any<string>(),
                Arg.Any<IDictionary<string, string>>(),
                Arg.Any<Guid?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(call =>
                Fill(
                    call.Arg<string>(),
                    new Dictionary<string, string>(call.Arg<IDictionary<string, string>>())
                )
            );
        IPickListService lists = Substitute.For<IPickListService>();
        lists
            .PickRandomAsync(Tenant, Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                string name = call.Arg<string>().Replace("modiversary-", "");
                bool isSongLine = name.StartsWith("track", StringComparison.Ordinal);
                string words = isSongLine ? "{track} by {artist}" : "{user} {months},";
                return Result.Success($"{name}: {words}");
            });

        return new(
            db,
            Substitute.For<IChannelRegistry>(),
            [
                new SetVariableAction(),
                new PickFromListAction(lists, resolver, Substitute.For<IChannelRegistry>()),
                new FakeStep(
                    "song_request_favorite",
                    (ctx, _) =>
                    {
                        ctx.Variables["music.favorite.outcome"] = songOutcome;
                        ctx.Variables["music.favorite.track"] = "Song";
                        ctx.Variables["music.favorite.artist"] = "Band";
                        done.Add("song");
                    }
                ),
                new FakeStep(
                    "announce",
                    (ctx, step) =>
                        done.Add(
                            Fill(
                                $"announce {step.GetString("color")} {step.GetString("message")}",
                                ctx.Variables
                            )
                        )
                ),
                new FakeStep(
                    "shoutout",
                    (ctx, step) =>
                        done.Add(Fill($"shoutout {step.GetString("user_id")}", ctx.Variables))
                ),
            ],
            [new ComparisonCondition(resolver)],
            resolver,
            NullLogger<PipelineEngine>.Instance,
            TimeProvider.System
        );
    }

    private static string Fill(string template, Dictionary<string, string> variables) =>
        Placeholder()
            .Replace(
                template,
                match => variables.GetValueOrDefault(match.Groups[1].Value, match.Value)
            );

    [GeneratedRegex(@"\{([a-z_.]+)\}")]
    private static partial Regex Placeholder();

    private sealed class FakeStep(
        string actionType,
        Action<PipelineExecutionContext, ActionDefinition> run
    ) : ICommandAction
    {
        public string ActionType => actionType;

        public LocalizedText Category => new("pipeline.category.test_fixture");

        public LocalizedText Description => new("pipeline.test_fixture.description");

        public Task<ActionResult> ExecuteAsync(
            PipelineExecutionContext ctx,
            ActionDefinition action
        )
        {
            run(ctx, action);
            return Task.FromResult(ActionResult.Success());
        }
    }
}
