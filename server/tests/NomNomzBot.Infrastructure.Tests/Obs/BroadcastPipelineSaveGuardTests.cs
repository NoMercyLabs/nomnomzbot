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
using Microsoft.Extensions.DependencyInjection;
using NomNomzBot.Application.AutomationApi.Services;
using NomNomzBot.Application.Commands.Services;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Domain.Automation.Entities;
using NomNomzBot.Domain.Commands.Entities;
using NomNomzBot.Domain.Commands.Enums;
using NomNomzBot.Domain.Commands.ValueObjects;
using NomNomzBot.Infrastructure.Platform.Persistence;
using Timer = NomNomzBot.Domain.Commands.Entities.Timer;

namespace NomNomzBot.Infrastructure.Tests.Obs;

/// <summary>
/// A helper who may edit commands, timers and the like, but may not start or stop the stream, cannot get there
/// through a saved pipeline: not by pointing something at it, and not by changing who can use what points at it.
/// </summary>
public sealed class BroadcastPipelineSaveGuardTests : IDisposable
{
    private static readonly string Channel = BroadcastGuardRig.Channel.ToString();

    private readonly BroadcastGuardRig _rig = new();

    public void Dispose() => _rig.Dispose();

    public static TheoryData<string> WaysIn => Having(_ => true);
    public static TheoryData<string> WaysToLoosen => Having(way => way.Loosen is not null);
    public static TheoryData<string> WaysToRepoint => Having(way => way.Repoint is not null);
    public static TheoryData<string> WaysToEnable => Having(way => way.Enable is not null);
    public static TheoryData<string> WaysToDelete => Having(way => way.Delete is not null);

    private static TheoryData<string> Having(Func<WayIn, bool> wanted) =>
        [.. BroadcastWaysIn.All.Where(entry => wanted(entry.Value)).Select(entry => entry.Key)];

    private BindingTarget EndStream() =>
        BroadcastGuardRig.Pipeline(
            _rig.AddPipeline("End stream", BroadcastGuardRig.Hello, BroadcastGuardRig.EndStream)
        );

    private BindingTarget Harmless() =>
        BroadcastGuardRig.Pipeline(_rig.AddPipeline("Say hello", BroadcastGuardRig.Hello));

    /// <summary>Saved with no person behind it, as the bot itself does.</summary>
    private async Task<string> SavedAsync(WayIn way, BindingTarget target)
    {
        ShouldBeSaved(await _rig.RunAsync(services => way.Create(services, target)));
        return _rig.Column(way.Row, way.IdColumn);
    }

    private static void ShouldBeSaved(Result result) =>
        result.IsSuccess.Should().BeTrue(result.ErrorMessage);

    private static void ShouldBeRefused(Result result)
    {
        result.ErrorCode.Should().Be("FORBIDDEN");
        result.ErrorMessage.Should().Contain("End stream").And.Contain("obs:control:broadcast");
    }

    [Theory]
    [MemberData(nameof(WaysIn))]
    public async Task Only_a_person_with_the_right_points_something_at_a_broadcast_pipeline(
        string name
    )
    {
        WayIn way = BroadcastWaysIn.All[name];
        BindingTarget target = EndStream();

        Result refused = await _rig.RunAsHelperAsync(services => way.Create(services, target));

        ShouldBeRefused(refused);
        _rig.Rows(way.Row).Should().BeEmpty();

        _rig.MayBroadcast = true;
        ShouldBeSaved(await _rig.RunAsHelperAsync(services => way.Create(services, target)));
        _rig.Rows(way.Row).Should().ContainSingle();
    }

    [Theory]
    [MemberData(nameof(WaysIn))]
    public async Task Anyone_points_something_at_another_pipeline(string name)
    {
        WayIn way = BroadcastWaysIn.All[name];
        BindingTarget target = Harmless();

        ShouldBeSaved(await _rig.RunAsHelperAsync(services => way.Create(services, target)));

        _rig.Rows(way.Row).Should().ContainSingle();
    }

    [Theory]
    [MemberData(nameof(WaysToLoosen))]
    public async Task Only_a_person_with_the_right_changes_who_can_use_it(string name)
    {
        WayIn way = BroadcastWaysIn.All[name];
        BindingTarget target = EndStream();
        string id = await SavedAsync(way, target);
        List<string> before = _rig.Rows(way.Row);

        Result refused = await _rig.RunAsHelperAsync(services => way.Loosen!(services, id, target));

        ShouldBeRefused(refused);
        _rig.Rows(way.Row).Should().Equal(before);

        _rig.MayBroadcast = true;
        ShouldBeSaved(await _rig.RunAsHelperAsync(services => way.Loosen!(services, id, target)));
        _rig.Rows(way.Row).Should().NotEqual(before);
    }

    [Theory]
    [MemberData(nameof(WaysToLoosen))]
    public async Task Anyone_changes_who_can_use_another_pipeline(string name)
    {
        WayIn way = BroadcastWaysIn.All[name];
        BindingTarget target = Harmless();
        string id = await SavedAsync(way, target);
        List<string> before = _rig.Rows(way.Row);

        ShouldBeSaved(await _rig.RunAsHelperAsync(services => way.Loosen!(services, id, target)));

        _rig.Rows(way.Row).Should().NotEqual(before);
    }

    [Theory]
    [MemberData(nameof(WaysToRepoint))]
    public async Task A_helper_cannot_move_a_saved_trigger_to_a_broadcast_pipeline(string name)
    {
        WayIn way = BroadcastWaysIn.All[name];
        string id = await SavedAsync(way, Harmless());
        BindingTarget target = EndStream();
        List<string> before = _rig.Rows(way.Row);

        Result refused = await _rig.RunAsHelperAsync(services =>
            way.Repoint!(services, id, target)
        );

        ShouldBeRefused(refused);
        _rig.Rows(way.Row).Should().Equal(before);

        _rig.MayBroadcast = true;
        ShouldBeSaved(await _rig.RunAsHelperAsync(services => way.Repoint!(services, id, target)));
        _rig.Rows(way.Row).Should().NotEqual(before);
    }

    [Theory]
    [MemberData(nameof(WaysToEnable))]
    public async Task A_helper_turns_it_off_but_not_on_again(string name)
    {
        WayIn way = BroadcastWaysIn.All[name];
        string id = await SavedAsync(way, EndStream());

        ShouldBeSaved(await _rig.RunAsHelperAsync(services => way.Disable!(services, id)));
        _rig.Column(way.Row, "IsEnabled").Should().Be("0");

        ShouldBeRefused(await _rig.RunAsHelperAsync(services => way.Enable!(services, id)));
        _rig.Column(way.Row, "IsEnabled").Should().Be("0");

        _rig.MayBroadcast = true;
        ShouldBeSaved(await _rig.RunAsHelperAsync(services => way.Enable!(services, id)));
        _rig.Column(way.Row, "IsEnabled").Should().Be("1");
    }

    [Theory]
    [MemberData(nameof(WaysToDelete))]
    public async Task A_helper_deletes_it(string name)
    {
        WayIn way = BroadcastWaysIn.All[name];
        string id = await SavedAsync(way, EndStream());
        List<string> before = _rig.Rows(way.Row);

        ShouldBeSaved(await _rig.RunAsHelperAsync(services => way.Delete!(services, id)));

        _rig.Rows(way.Row).Should().NotEqual(before);
    }

    [Fact]
    public async Task Only_a_person_with_the_right_resets_the_event_whose_supplied_flow_ends_the_stream()
    {
        const string raidOut = "channel.raid.out";
        ShouldBeSaved(
            await _rig.RunAsync(async services =>
                (Result)
                    await services
                        .GetRequiredService<IEventResponseService>()
                        .UpsertAsync(Channel, raidOut, new() { IsEnabled = false })
            )
        );
        Task<Result> ResetAsync() =>
            _rig.RunAsHelperAsync(services =>
                services
                    .GetRequiredService<IEventResponseService>()
                    .ResetToDefaultAsync(Channel, raidOut, confirmed: true)
            );

        Result refused = await ResetAsync();

        refused.ErrorCode.Should().Be("FORBIDDEN");
        _rig.Column(typeof(EventResponse), "IsEnabled").Should().Be("0");

        _rig.MayBroadcast = true;
        ShouldBeSaved(await ResetAsync());
        _rig.Column(typeof(EventResponse), "IsEnabled").Should().Be("1");
    }

    [Fact]
    public async Task A_helper_changes_the_name_and_the_description()
    {
        BindingTarget target = EndStream();
        await SavedAsync(BroadcastWaysIn.All["command"], target);
        string timer = await SavedAsync(BroadcastWaysIn.All["timer"], target);

        ShouldBeSaved(
            await _rig.RunAsHelperAsync(services =>
                services
                    .GetRequiredService<ICommandService>()
                    .UpdateAsync(Channel, "end", new() { Description = "Ends the stream" })
            )
        );
        // The form sends the whole timer; only the name differs from what is stored.
        ShouldBeSaved(
            await _rig.RunAsHelperAsync(services =>
                services
                    .GetRequiredService<ITimerManagementService>()
                    .UpdateAsync(
                        Channel,
                        Guid.Parse(timer),
                        new()
                        {
                            Name = "Closing time",
                            Messages = [],
                            IntervalMinutes = 30,
                            IsEnabled = true,
                            Target = target,
                        }
                    )
            )
        );

        _rig.Column(typeof(Command), "Description").Should().Be("Ends the stream");
        _rig.Column(typeof(Timer), "Name").Should().Be("Closing time");
    }

    /// <summary>Every road from a trigger to the step that ends the stream.</summary>
    [Theory]
    [InlineData("two pipelines deep")]
    [InlineData("a pipeline scheduled by name")]
    [InlineData("a command scheduled by name")]
    [InlineData("an action scheduled by type")]
    [InlineData("a command")]
    [InlineData("an action")]
    [InlineData("an action that runs a pipeline")]
    public async Task The_step_is_found_along_every_road(string road)
    {
        Guid end = _rig.AddPipeline("End stream", BroadcastGuardRig.EndStream);
        Guid command = _rig.AddCommand("end", end);
        BindingTarget target = road switch
        {
            "two pipelines deep" => Holding(
                RunPipeline(_rig.AddPipeline("inner", RunPipeline(end)))
            ),
            "a pipeline scheduled by name" => Holding(Schedule(new { pipeline = "end STREAM" })),
            "a command scheduled by name" => Holding(Schedule(new { command = "!End" })),
            "an action scheduled by type" => Holding(
                Schedule(
                    new { action_type = "obs_streaming", action_params = new { action = "stop" } }
                )
            ),
            "a command" => new(BindingTargetKind.Command, command.ToString()),
            "an action" => new(
                BindingTargetKind.Action,
                ActionType: "obs_streaming",
                Params: Fields(new { action = "stop" })
            ),
            _ => new(
                BindingTargetKind.Action,
                ActionType: "run_pipeline",
                Params: Fields(new { pipeline = end })
            ),
        };
        WayIn way = BroadcastWaysIn.All["event response"];

        Result refused = await _rig.RunAsHelperAsync(services => way.Create(services, target));

        refused.ErrorCode.Should().Be("FORBIDDEN");
        refused.ErrorMessage.Should().Contain("obs:control:broadcast");
        _rig.Rows(way.Row).Should().BeEmpty();
    }

    [Fact]
    public async Task Pipelines_that_run_each_other_end_the_search()
    {
        Guid first = _rig.AddPipeline("first", Schedule(new { pipeline = "second" }));
        Guid second = _rig.AddPipeline("second", RunPipeline(first));
        WayIn way = BroadcastWaysIn.All["event response"];

        ShouldBeSaved(
            await _rig.RunAsHelperAsync(services =>
                way.Create(services, BroadcastGuardRig.Pipeline(second))
            )
        );
    }

    /// <summary>
    /// A token without a list of targets starts what its maker may start, so a helper's own token is harmless.
    /// A new secret for the streamer's token would hand over the streamer's right.
    /// </summary>
    [Theory]
    [InlineData("invoke", false, false, false)]
    [InlineData("invoke", false, true, true)]
    [InlineData("invoke", true, false, true)]
    [InlineData("read", false, false, true)]
    public async Task A_new_secret_for_a_token_that_starts_everything_needs_the_right_of_its_maker(
        string scope,
        bool ownToken,
        bool mayBroadcast,
        bool saved
    )
    {
        EndStream();
        Guid maker = ownToken ? BroadcastGuardRig.Helper : Guid.CreateVersion7();
        ShouldBeSaved(await _rig.RunAsHelperAsync(services => IssueAsync(services, maker, scope)));
        Guid token = Guid.Parse(_rig.Column(typeof(AutomationApiToken), "Id"));
        string before = _rig.Column(typeof(AutomationApiToken), "TokenHash");
        _rig.MayBroadcast = mayBroadcast;

        Result rotated = await _rig.RunAsHelperAsync(services => RotateAsync(services, token));

        rotated.IsSuccess.Should().Be(saved, rotated.ErrorMessage);
        if (!saved)
            rotated.ErrorCode.Should().Be("FORBIDDEN");
        (_rig.Column(typeof(AutomationApiToken), "TokenHash") != before).Should().Be(saved);
    }

    /// <summary>A picked step counts next to the pinned targets, also for the person who made the key.</summary>
    [Theory]
    [InlineData("obs_streaming", false, false)]
    [InlineData("obs_streaming", true, true)]
    [InlineData("send_message", false, true)]
    public async Task A_new_secret_for_a_pinned_key_needs_the_broadcast_right_for_a_picked_broadcast_step(
        string step,
        bool mayBroadcast,
        bool saved
    )
    {
        AutomationApiToken token = new()
        {
            BroadcasterId = BroadcastGuardRig.Channel,
            Name = "deck",
            TokenHash = "before",
            TokenPrefix = "nnzb_ak_test",
            ScopesJson = """["invoke"]""",
            AllowedTargetsJson = BindingTargetJson.SerializeList([Harmless()]),
            AllowedStepsJson = JsonSerializer.Serialize(new[] { step }),
            CreatedByUserId = BroadcastGuardRig.Helper,
        };
        await _rig.RunAsync(services =>
        {
            AppDbContext db = services.GetRequiredService<AppDbContext>();
            db.AutomationApiTokens.Add(token);
            return db.SaveChangesAsync();
        });
        _rig.MayBroadcast = mayBroadcast;

        Result rotated = await _rig.RunAsHelperAsync(services => RotateAsync(services, token.Id));

        rotated.IsSuccess.Should().Be(saved, rotated.ErrorMessage);
        (_rig.Column(typeof(AutomationApiToken), "TokenHash") != "before").Should().Be(saved);
    }

    /// <summary>A step that schedules a pipeline by name follows the name, so a new name can point it here.</summary>
    [Fact]
    public async Task A_helper_cannot_give_a_broadcast_pipeline_a_name_that_a_step_schedules()
    {
        Guid end = _rig.AddPipeline("End stream", BroadcastGuardRig.EndStream);
        _rig.AddPipeline("outer", Schedule(new { pipeline = "closing" }));

        ShouldBeRefused(
            await _rig.RunAsHelperAsync(services => RenameAsync(services, end, "Closing"))
        );
        ShouldBeSaved(
            await _rig.RunAsHelperAsync(services => RenameAsync(services, end, "Goodbye"))
        );
        _rig.MayBroadcast = true;
        ShouldBeSaved(
            await _rig.RunAsHelperAsync(services => RenameAsync(services, end, "Closing"))
        );
    }

    private static async Task<Result> RenameAsync(
        IServiceProvider services,
        Guid id,
        string name
    ) =>
        await services
            .GetRequiredService<IPipelineService>()
            .UpdateAsync(Channel, id, new() { Name = name });

    private static async Task<Result> RotateAsync(IServiceProvider services, Guid token) =>
        await services
            .GetRequiredService<IAutomationApiTokenService>()
            .RotateAsync(BroadcastGuardRig.Channel, token, BroadcastGuardRig.Helper);

    private static async Task<Result> IssueAsync(
        IServiceProvider services,
        Guid maker,
        string scope
    ) =>
        await services
            .GetRequiredService<IAutomationApiTokenService>()
            .CreateAsync(
                BroadcastGuardRig.Channel,
                maker,
                new() { Name = "deck", Scopes = [scope] }
            );

    private BindingTarget Holding(string step) =>
        BroadcastGuardRig.Pipeline(_rig.AddPipeline("outer", step));

    private static string RunPipeline(Guid id) =>
        JsonSerializer.Serialize(new { type = "run_pipeline", pipeline = id });

    private static string Schedule(object fields)
    {
        Dictionary<string, JsonElement> step = Fields(fields);
        step["type"] = JsonSerializer.SerializeToElement("schedule_pipeline");
        return JsonSerializer.Serialize(step);
    }

    private static Dictionary<string, JsonElement> Fields(object fields) =>
        JsonSerializer
            .SerializeToElement(fields)
            .EnumerateObject()
            .ToDictionary(field => field.Name, field => field.Value);
}
