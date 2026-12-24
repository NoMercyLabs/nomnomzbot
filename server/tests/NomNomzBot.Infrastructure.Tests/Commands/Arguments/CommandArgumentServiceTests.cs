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

using System.Runtime.CompilerServices;
using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.Caching.Memory;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Commands.Builtin;
using NomNomzBot.Application.Commands.Dtos;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Widgets.Services;
using NomNomzBot.Domain.Commands.Entities;
using NomNomzBot.Domain.Commands.Enums;
using NomNomzBot.Domain.CustomCode.Entities;
using NomNomzBot.Domain.Platform;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Commands;
using NomNomzBot.Infrastructure.Commands.Arguments;
using NomNomzBot.Infrastructure.Identity.PipelineActions;
using NomNomzBot.Infrastructure.PickLists.PipelineActions;
using NomNomzBot.Infrastructure.Platform.Pipeline;
using NomNomzBot.Infrastructure.Platform.Templating;
using NomNomzBot.Infrastructure.Stream.PipelineActions;
using NomNomzBot.Infrastructure.Tests.Identity;
using NomNomzBot.Infrastructure.Tests.Persistence;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Commands.Arguments;

/// <summary>
/// What a command takes, read from its reply, its pipeline or its script. The commands have the shape of the
/// real ones on a live channel.
/// </summary>
public sealed class CommandArgumentServiceTests : IDisposable
{
    private static readonly Guid Channel = Guid.Parse("0192a000-0000-7000-8000-000000001901");
    private static readonly DateTime Earlier = new(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);

    private readonly AuthDbContext _db = AuthTestBuilder.NewContext();
    private readonly MemoryCache _cache = new(new MemoryCacheOptions());
    private readonly CommandArgumentService _arguments;

    public CommandArgumentServiceTests()
    {
        _arguments = new(
            _db,
            Substitute.For<IBuiltinCommandCatalog>(),
            [
                Bare<ShoutoutAction>(),
                Bare<SetPronounAction>(),
                Bare<PickFromListAction>(),
                Bare<StartRaidAction>(),
            ],
            _cache
        );
    }

    public void Dispose()
    {
        _cache.Dispose();
        _db.Dispose();
    }

    [Theory]
    [InlineData("{user.name} slaps {args} around with a trout.", "user")]
    [InlineData("{args.1}, you're doing amazing!", "user")]
    [InlineData("{args.1} and {args.2} are a match.", "user text")]
    [InlineData("{user.name} looks at {target}.", "user")]
    [InlineData("Type your args after the command.", "")]
    public async Task A_reply_says_what_it_takes(string reply, string expected)
    {
        Command command = AddCommand("slap");
        command.TemplateResponse = reply;

        (await ReadAsync(command)).Should().Be(expected);
    }

    [Fact]
    public async Task A_word_handed_to_a_shoutout_is_a_user()
    {
        Pipeline pipeline = AddPipeline("so");
        AddStep(pipeline, "shoutout", new { user_id = "{args.1}" });

        (await ReadAsync(AddCommand("so", pipeline))).Should().Be("user");
    }

    [Theory]
    [InlineData("{args.1}")]
    [InlineData("{args}")]
    [InlineData("{target}")]
    public async Task A_word_handed_to_a_raid_is_a_channel_also_when_a_reply_names_it(string target)
    {
        Pipeline pipeline = AddPipeline("raid");
        AddStep(pipeline, "start_raid", new { target });
        AddStep(pipeline, "send_message", new { message = "We go to @{args.1}!" });

        (await ReadAsync(AddCommand("raid", pipeline))).Should().Be("channel");
    }

    [Fact]
    public async Task Setpronoun_takes_a_user_and_then_a_pronoun()
    {
        Pipeline pipeline = AddPipeline("setpronoun");
        AddStep(pipeline, "set_pronoun", new { username = "{args.1}", pronoun = "{args.2}" });
        Command command = AddCommand("setpronoun", pipeline);

        IReadOnlyList<CommandArgument> taken = await ListAsync(command);

        taken
            .Select(argument => (argument.Kind, argument.Name))
            .Should()
            .Equal(("user", "user"), ("text", "pronoun"));
    }

    [Fact]
    public async Task A_check_on_the_target_in_a_nested_step_is_a_user()
    {
        Pipeline pipeline = AddPipeline("roast");
        PipelineStep block = AddStep(pipeline, "if", new { });
        block.Conditions.Add(
            new()
            {
                Id = Guid.CreateVersion7(),
                BroadcasterId = Channel,
                ConditionType = "comparison",
                LeftOperand = "{args.count}",
                RightOperand = "0",
            }
        );
        PipelineStep inside = AddStep(
            pipeline,
            "send_message",
            new { message = "{target.messages} messages and still no friends." }
        );
        inside.ParentStepId = block.Id;

        (await ReadAsync(AddCommand("roast", pipeline))).Should().Be("user");
    }

    [Fact]
    public async Task Yell_takes_one_text()
    {
        Pipeline pipeline = AddPipeline("yell");
        AddStep(pipeline, "play_tts", new { text = "{args}" });

        (await ReadAsync(AddCommand("yell", pipeline))).Should().Be("text");
    }

    // An imported pipeline has only its graph: no step rows exist until somebody saves it.
    [Theory]
    [InlineData(
        """{"steps":[{"action":{"type":"send_reply","message":"YELL WHAT?!"},"condition":{"type":"comparison","left":"{args.count}","operator":"eq","right":"0"},"stop_on_match":true},{"action":{"type":"play_tts","text":"{args}"}}]}""",
        "text"
    )]
    [InlineData(
        """{"steps":[{"action":{"type":"send_message","message":"No data."},"condition":{"type":"comparison","left":"{target.messages}","operator":"lte","right":"0"},"stop_on_match":true}]}""",
        "user"
    )]
    [InlineData(
        """{"steps":[{"action":{"type":"set_pronoun","username":"{args.1}","pronoun":"{args.2}"},"continue_on_error":true}]}""",
        "user text"
    )]
    [InlineData(
        """{"steps":[{"action":{"type":"pick_from_list","list":"verdicts","variable":"line"}},{"action":{"type":"send_message","message":"{line}"}}]}""",
        "user"
    )]
    [InlineData("""{"steps":[{"action":{"type":"send_message","message":"Hi."}}]}""", "")]
    [InlineData("{}", "")]
    [InlineData("this is not a graph", "")]
    public async Task A_pipeline_stored_as_only_a_graph_says_what_it_takes(
        string graph,
        string expected
    )
    {
        AddPickList("verdicts", "The People versus {target}.");
        Pipeline pipeline = AddPipeline("imported");
        pipeline.GraphJsonCache = graph;

        (await ReadAsync(AddCommand("imported", pipeline))).Should().Be(expected);
    }

    [Fact]
    public async Task A_script_started_from_only_a_graph_counts()
    {
        CodeScript script = AddScript("bot.say(bot.args.join(' '));");
        Pipeline pipeline = AddPipeline("translate");
        pipeline.GraphJsonCache = $$$"""
            {"steps":[{"action":{"type":"run_code","code_script_id":"{{{script.Id}}}"}}]}
            """;

        (await ReadAsync(AddCommand("translate", pipeline))).Should().Be("text");
    }

    [Fact]
    public async Task An_edit_of_only_a_graph_shows_on_the_next_read()
    {
        Pipeline pipeline = AddPipeline("yell");
        pipeline.GraphJsonCache = """{"steps":[{"action":{"type":"play_tts","text":"A"}}]}""";
        Command command = AddCommand("yell", pipeline);
        string before = await ReadAsync(command);

        pipeline.GraphJsonCache = """{"steps":[{"action":{"type":"play_tts","text":"{args}"}}]}""";

        (before, await ReadAsync(command)).Should().Be(("", "text"));
    }

    // The engine runs the rows when there are any, so an old graph beside them says nothing.
    [Fact]
    public async Task A_graph_beside_step_rows_does_not_count()
    {
        Pipeline pipeline = AddPipeline("yell");
        pipeline.GraphJsonCache = """{"steps":[{"action":{"type":"play_tts","text":"{args}"}}]}""";
        AddStep(pipeline, "play_tts", new { text = "Hello." });

        (await ReadAsync(AddCommand("yell", pipeline))).Should().Be("");
    }

    [Fact]
    public async Task A_line_from_a_pick_list_counts_as_the_step_that_draws_it()
    {
        AddPickList("karen_lines", "{target} wants to see the manager.");
        Pipeline pipeline = AddPipeline("karen");
        AddStep(pipeline, "send_message", new { message = "{list.pick.karen_lines}" });

        (await ReadAsync(AddCommand("karen", pipeline))).Should().Be("user");
    }

    [Fact]
    public async Task A_pipeline_that_starts_another_passes_its_words_on()
    {
        Pipeline called = AddPipeline("greet");
        AddStep(called, "shoutout", new { user_id = "{args.1}" });
        Pipeline caller = AddPipeline("caller");
        AddStep(
            caller,
            "run_pipeline",
            new { pipeline = OwnedIdCodec.Encode(called.Id), args = (string[])["{args.2}"] }
        );

        (await ReadAsync(AddCommand("greet", caller))).Should().Be("text user");
    }

    [Theory]
    [InlineData("const who = (bot.args[0] || '').replace(/^@/, '');", "user")]
    [InlineData(
        "const who = bot.args[0].charAt(0) === '@' ? bot.args[0].replace(/^@/, '') : bot.args.join(' ').trim();",
        "user"
    )]
    [InlineData(
        "const a = (bot.args[0] || '').replace(/^@/, ''); const b = (bot.args[1] || '').replace(/^@/, '');",
        "user user"
    )]
    [InlineData("const message = bot.args.join(' '); bot.say(message);", "text")]
    [InlineData(
        "let args = bot.args.slice(); if (args.length > 0 && args[0].charAt(0) === '@') { args = args.slice(1); } bot.say(args.join(' '));",
        "user text"
    )]
    [InlineData("// reads bot.args[0]\nbot.say('type your bot.args[0] here');", "")]
    [InlineData("bot.say('hello');", "")]
    [InlineData("this does not parse (", "")]
    public async Task A_script_says_what_it_takes(string source, string expected)
    {
        Command command = AddCommand("hug");
        command.Tier = "code";
        command.CodeScriptId = AddScript(source).Id;

        (await ReadAsync(command)).Should().Be(expected);
    }

    [Fact]
    public async Task An_old_reply_left_on_a_script_command_does_not_count()
    {
        Command command = AddCommand("tts");
        command.Tier = "code";
        command.TemplateResponse = "{target}";
        command.CodeScriptId = AddScript("bot.say(bot.args.join(' '));").Id;

        (await ReadAsync(command)).Should().Be("text");
    }

    [Fact]
    public async Task A_script_started_by_a_pipeline_step_counts()
    {
        CodeScript script = AddScript("const who = (bot.args[0] || '').replace(/^@/, '');");
        Pipeline pipeline = AddPipeline("fight");
        AddStep(pipeline, "run_code", new { code_script_id = OwnedIdCodec.Encode(script.Id) });

        (await ReadAsync(AddCommand("fight", pipeline))).Should().Be("user");
    }

    [Fact]
    public async Task A_command_that_starts_another_takes_what_that_one_takes()
    {
        Command slap = AddCommand("slap");
        slap.TemplateResponse = "{user.name} slaps {args}.";
        Command shortcut = AddCommand("s");
        shortcut.TargetKind = BindingTargetKind.Command;
        shortcut.TargetCommandId = slap.Id;

        (await ReadAsync(shortcut)).Should().Be("user");
    }

    [Fact]
    public async Task An_edit_shows_on_the_next_read()
    {
        Command command = AddCommand("slap");
        command.TemplateResponse = "Ouch!";
        Pipeline pipeline = AddPipeline("yell");
        PipelineStep step = AddStep(pipeline, "send_message", new { message = "AAA" });
        Command yell = AddCommand("yell", pipeline);
        string before = $"{await ReadAsync(command)}|{await ReadAsync(yell)}";

        command.TemplateResponse = "{user.name} slaps {args}.";
        step.ConfigJson = """{"message":"{args}"}""";
        step.UpdatedAt = Earlier.AddDays(1);

        string after = $"{await ReadAsync(command)}|{await ReadAsync(yell)}";
        (before, after).Should().Be(("|", "user|text"));
    }

    [Fact]
    public async Task A_new_script_version_shows_on_the_next_read()
    {
        CodeScript script = AddScript("bot.say('hello');");
        Command command = AddCommand("hug");
        command.Tier = "code";
        command.CodeScriptId = script.Id;
        string before = await ReadAsync(command);

        Publish(script, "bot.say(bot.args.join(' '));");

        (before, await ReadAsync(command)).Should().Be(("", "text"));
    }

    // Nothing but the condition changes, and it is saved the way the dashboard saves a pipeline.
    [Theory]
    [InlineData("left", "{args}")]
    [InlineData("right", "{args}")]
    [InlineData("note", "{args}")]
    public async Task A_saved_edit_of_only_a_condition_shows_on_the_next_read(
        string field,
        string value
    )
    {
        PipelineService pipelines = new(
            _db,
            new PassThroughUnitOfWork(),
            Substitute.For<IEventBus>(),
            new CommandConfigValidator([Bare<ShoutoutAction>()], new TemplateHelperValidator()),
            Substitute.For<IChannelRegistry>(),
            Substitute.For<IOverlayPresenceRegistry>()
        );
        Pipeline pipeline = AddPipeline("guarded");
        Command command = AddCommand("guarded", pipeline);
        await _db.SaveChangesAsync();
        Dictionary<string, string> condition = new()
        {
            ["type"] = "comparison",
            ["operator"] = "eq",
            ["left"] = "1",
            ["right"] = "1",
            ["note"] = "none",
        };

        await SaveAsync();
        string before = await ReadAsync(command);
        condition[field] = value;
        await SaveAsync();

        (before, await ReadAsync(command)).Should().Be(("", "text"));

        async Task SaveAsync()
        {
            Result<PipelineDto> saved = await pipelines.UpdateAsync(
                Channel.ToString(),
                pipeline.Id,
                new()
                {
                    GraphJsonCache = JsonSerializer.SerializeToElement(
                        new
                        {
                            steps = new object[]
                            {
                                new
                                {
                                    action = new { type = "shoutout", user_id = "1" },
                                    condition,
                                },
                            },
                        }
                    ),
                }
            );
            saved.IsSuccess.Should().BeTrue(saved.ErrorMessage);
        }
    }

    // The field list of an action uses no injected service, so none is built.
    private static ICommandAction Bare<T>()
        where T : class, ICommandAction => (T)RuntimeHelpers.GetUninitializedObject(typeof(T));

    private async Task<IReadOnlyList<CommandArgument>> ListAsync(Command command)
    {
        await _db.SaveChangesAsync();
        return (await _arguments.ListForChannelAsync(Channel))[command.Id];
    }

    private async Task<string> ReadAsync(Command command) =>
        string.Join(' ', (await ListAsync(command)).Select(argument => argument.Kind));

    private Command AddCommand(string name, Pipeline? pipeline = null)
    {
        Command command = new()
        {
            Id = Guid.CreateVersion7(),
            BroadcasterId = Channel,
            Name = name,
            NameNormalized = name,
            Tier = pipeline is null ? "template" : "pipeline",
            PipelineId = pipeline?.Id,
            IsEnabled = true,
        };
        _db.Commands.Add(command);
        return command;
    }

    private Pipeline AddPipeline(string name)
    {
        Pipeline pipeline = new()
        {
            Id = Guid.CreateVersion7(),
            BroadcasterId = Channel,
            Name = name,
        };
        _db.Pipelines.Add(pipeline);
        return pipeline;
    }

    private void AddPickList(string name, string line) =>
        _db.PickLists.Add(
            new()
            {
                Id = Guid.CreateVersion7(),
                BroadcasterId = Channel,
                Name = name,
                Items = [line],
            }
        );

    private PipelineStep AddStep<T>(Pipeline pipeline, string action, T config)
    {
        PipelineStep step = new()
        {
            Id = Guid.CreateVersion7(),
            PipelineId = pipeline.Id,
            BroadcasterId = Channel,
            ActionType = action,
            ConfigJson = JsonSerializer.Serialize(config),
            UpdatedAt = Earlier,
        };
        _db.PipelineSteps.Add(step);
        return step;
    }

    private CodeScript AddScript(string source)
    {
        CodeScript script = new()
        {
            BroadcasterId = Channel,
            Name = "script",
            IsEnabled = true,
        };
        _db.CodeScripts.Add(script);
        Publish(script, source);
        return script;
    }

    private void Publish(CodeScript script, string source)
    {
        CodeScriptVersion version = new()
        {
            CodeScriptId = script.Id,
            BroadcasterId = Channel,
            SourceCode = source,
            CompiledJs = source,
        };
        _db.CodeScriptVersions.Add(version);
        script.CurrentVersionId = version.Id;
    }
}
