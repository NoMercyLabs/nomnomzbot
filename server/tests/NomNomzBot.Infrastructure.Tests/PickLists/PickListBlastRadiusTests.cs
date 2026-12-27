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

using NomNomzBot.Application.Common.Consequences;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Domain.Commands.Entities;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Commands;
using NomNomzBot.Infrastructure.PickLists;
using NomNomzBot.Infrastructure.Tests.Consequences;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.PickLists;

/// <summary>
/// WP-UI-13: renaming or deleting a random response list names every place that draws from it — the pipeline
/// steps (the <c>list</c> field and any step text holding <c>{list.pick.name}</c>) AND the command replies. A
/// rename only breaks what holds the NAME, so a step that holds the list's id is counted for the delete alone.
/// </summary>
public class PickListBlastRadiusTests
{
    private static readonly Guid Channel = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid OtherChannel = Guid.Parse("22222222-2222-2222-2222-222222222222");

    private static NomNomzBot.Domain.Identity.Entities.Channel NewChannel(Guid id, string name) =>
        new()
        {
            Id = id,
            OwnerUserId = Guid.CreateVersion7(),
            TwitchChannelId = id.ToString(),
            Name = name,
            NameNormalized = name,
            OverlayToken = name + "-token",
        };

    private static PipelineStep NewStep(
        Guid broadcaster,
        Guid pipelineId,
        string action,
        string config
    ) =>
        new()
        {
            Id = Guid.CreateVersion7(),
            BroadcasterId = broadcaster,
            PipelineId = pipelineId,
            ActionType = action,
            ConfigJson = config,
            Order = 0,
        };

    private static Command NewCommand(Guid broadcaster, string name, string reply) =>
        new()
        {
            Id = Guid.CreateVersion7(),
            BroadcasterId = broadcaster,
            Name = name,
            NameNormalized = name,
            TemplateResponse = reply,
        };

    private static async Task<Guid> SeedAsync(BlastRadiusSqliteTestDatabase database)
    {
        Guid listId = Guid.CreateVersion7();
        await using BlastRadiusTestDbContext seed = database.NewContext();
        seed.Channels.AddRange(
            NewChannel(Channel, "streamer"),
            NewChannel(OtherChannel, "someone")
        );
        Pipeline greetings = new()
        {
            Id = Guid.CreateVersion7(),
            BroadcasterId = Channel,
            Name = "Greetings",
        };
        Pipeline foreign = new()
        {
            Id = Guid.CreateVersion7(),
            BroadcasterId = OtherChannel,
            Name = "Not mine",
        };
        seed.Pipelines.AddRange(greetings, foreign);
        seed.PickLists.Add(
            new()
            {
                Id = listId,
                BroadcasterId = Channel,
                Name = "compliments",
            }
        );
        seed.PipelineSteps.AddRange(
            NewStep(Channel, greetings.Id, "pick_from_list", """{"list":"compliments"}"""),
            NewStep(
                Channel,
                greetings.Id,
                "send_message",
                """{"message":"Hi {list.pick.compliments}"}"""
            ),
            NewStep(Channel, greetings.Id, "pick_from_list", $$"""{"list":"{{listId}}"}"""),
            NewStep(
                Channel,
                greetings.Id,
                "send_message",
                """{"message":"Hi {list.pick.insults}"}"""
            ),
            NewStep(
                OtherChannel,
                foreign.Id,
                "send_message",
                """{"message":"{list.pick.compliments}"}"""
            )
        );
        seed.Commands.AddRange(
            NewCommand(Channel, "hello", "You are {list.pick.compliments}!"),
            NewCommand(Channel, "rude", "You are {list.pick.insults}!"),
            NewCommand(OtherChannel, "hello", "You are {list.pick.compliments}!")
        );
        await seed.SaveChangesAsync();
        return listId;
    }

    private static PickListService NewService(BlastRadiusTestDbContext db) =>
        new(db, Substitute.For<IEventBus>(), new PipelineStepReferenceScanner(db));

    [Fact]
    public async Task Rename_warning_lists_steps_and_command_replies_that_hold_the_name()
    {
        using BlastRadiusSqliteTestDatabase database = BlastRadiusSqliteTestDatabase.Open();
        Guid listId = await SeedAsync(database);

        await using BlastRadiusTestDbContext db = database.NewContext();
        Result<BlastRadiusDto> result = await NewService(db)
            .GetRenameBlastRadiusAsync(Channel, listId, CancellationToken.None);

        Assert.True(result.IsSuccess);
        BlastRadiusCategoryDto steps = result.Value.Categories.Single(c =>
            c.CategoryKey == BlastRadiusCategoryKeys.PipelineSteps
        );
        Assert.Equal(2, steps.Count);
        Assert.Equal(["Greetings"], steps.Sample);
        BlastRadiusCategoryDto commands = result.Value.Categories.Single(c =>
            c.CategoryKey == BlastRadiusCategoryKeys.Commands
        );
        Assert.Equal(1, commands.Count);
        Assert.Equal(["hello"], commands.Sample);
    }

    [Fact]
    public async Task Delete_question_counts_steps_by_name_id_and_text_plus_command_replies()
    {
        using BlastRadiusSqliteTestDatabase database = BlastRadiusSqliteTestDatabase.Open();
        Guid listId = await SeedAsync(database);

        await using BlastRadiusTestDbContext db = database.NewContext();
        Result<BlastRadiusDto> result = await NewService(db)
            .GetDeleteBlastRadiusAsync(Channel, listId, CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(
            3,
            result
                .Value.Categories.Single(c =>
                    c.CategoryKey == BlastRadiusCategoryKeys.PipelineSteps
                )
                .Count
        );
        BlastRadiusCategoryDto commands = result.Value.Categories.Single(c =>
            c.CategoryKey == BlastRadiusCategoryKeys.Commands
        );
        Assert.Equal(1, commands.Count);
        Assert.Equal(["hello"], commands.Sample);
    }

    [Fact]
    public async Task Delete_question_names_every_token_form_and_flags_a_name_it_cannot_tell()
    {
        using BlastRadiusSqliteTestDatabase database = BlastRadiusSqliteTestDatabase.Open();
        Guid listId = Guid.CreateVersion7();
        await using (BlastRadiusTestDbContext seed = database.NewContext())
        {
            seed.Channels.Add(NewChannel(Channel, "streamer"));
            Pipeline nested = new()
            {
                Id = Guid.CreateVersion7(),
                BroadcasterId = Channel,
                Name = "Nested",
            };
            seed.Pipelines.Add(nested);
            seed.PickLists.Add(
                new()
                {
                    Id = listId,
                    BroadcasterId = Channel,
                    Name = "compliments",
                }
            );
            seed.PipelineSteps.Add(
                NewStep(
                    Channel,
                    nested.Id,
                    "send_message",
                    """{"cases":[{"message":"{list.first:compliments}"}]}"""
                )
            );
            seed.Commands.AddRange(
                NewCommand(Channel, "colon", "You are {list.pick:compliments}!"),
                NewCommand(Channel, "later", "You are {list.pick:{args.1}}!")
            );
            await seed.SaveChangesAsync();
        }

        await using BlastRadiusTestDbContext db = database.NewContext();
        Result<BlastRadiusDto> result = await NewService(db)
            .GetDeleteBlastRadiusAsync(Channel, listId, CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(
            ["Nested"],
            result
                .Value.Categories.Single(c =>
                    c.CategoryKey == BlastRadiusCategoryKeys.PipelineSteps
                )
                .Sample
        );
        Assert.Equal(
            ["colon"],
            result
                .Value.Categories.Single(c => c.CategoryKey == BlastRadiusCategoryKeys.Commands)
                .Sample
        );
        Assert.True(result.Value.IsMinimum);
    }

    [Fact]
    public async Task Rename_warning_fails_rather_than_reporting_zero_for_another_channels_list()
    {
        using BlastRadiusSqliteTestDatabase database = BlastRadiusSqliteTestDatabase.Open();
        Guid listId = await SeedAsync(database);

        await using BlastRadiusTestDbContext db = database.NewContext();
        Result<BlastRadiusDto> result = await NewService(db)
            .GetRenameBlastRadiusAsync(OtherChannel, listId, CancellationToken.None);

        Assert.True(result.IsFailure);
        Assert.Equal("NOT_FOUND", result.ErrorCode);
    }
}
