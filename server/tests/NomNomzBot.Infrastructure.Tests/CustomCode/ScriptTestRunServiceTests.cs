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

using FluentAssertions;
using Newtonsoft.Json;
using NomNomzBot.Application.Abstractions.Auth;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.CustomCode;
using NomNomzBot.Application.Contracts.Tts;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.DevPlatform.Dtos;
using NomNomzBot.Application.Platform.Services;
using NomNomzBot.Domain.CustomCode.Entities;
using NomNomzBot.Infrastructure.CustomCode;
using NomNomzBot.Infrastructure.CustomCode.Jint;
using NomNomzBot.Infrastructure.Platform.Eventing;
using NomNomzBot.Infrastructure.Tests.Chat;
using NomNomzBot.Infrastructure.Tests.Identity;
using NomNomzBot.Infrastructure.Widgets.Bundling;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.CustomCode;

/// <summary>
/// Proves the code-script DRY-RUN (custom-code.md §6): the real sandbox runs the real logic, but side-effecting
/// capabilities are CAPTURED (recorded, never dispatched) while reads run live; a throwing script fails without
/// leaving effects; a run-time capability denial still denies; and a captured storage write leaves the store
/// untouched.
/// </summary>
public sealed class ScriptTestRunServiceTests
{
    private static readonly Guid Channel = Guid.Parse("0192a000-0000-7000-8000-00000000f001");

    private static (ScriptTestRunService Sut, AuthDbContext Db, ScriptStorageService Storage) Build(
        bool flagsEnabled = true,
        ITtsDispatchService? tts = null,
        NomNomzBot.Domain.Chat.Interfaces.IChatProvider? chat = null,
        NomNomzBot.Application.Widgets.Services.IWidgetEventNotifier? widgetNotifier = null,
        string? registeredActionType = null,
        IScriptExecutor? executor = null,
        NomNomzBot.Application.Widgets.Services.IWidgetService? widgetService = null
    )
    {
        widgetService ??= Substitute.For<NomNomzBot.Application.Widgets.Services.IWidgetService>();
        chat ??= Substitute.For<NomNomzBot.Domain.Chat.Interfaces.IChatProvider>();
        widgetNotifier ??=
            Substitute.For<NomNomzBot.Application.Widgets.Services.IWidgetEventNotifier>();
        tts ??= Substitute.For<ITtsDispatchService>();
        AuthDbContext db = AuthTestBuilder.NewContext();
        ICurrentTenantService tenant = Substitute.For<ICurrentTenantService>();
        tenant.BroadcasterId.Returns(Channel);

        IFeatureService features = Substitute.For<IFeatureService>();
        features
            .IsFeatureEnabledAsync(
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(flagsEnabled);
        Microsoft.Extensions.DependencyInjection.ServiceCollection actions = new();
        if (registeredActionType is not null)
        {
            ICommandAction action = Substitute.For<ICommandAction>();
            action.ActionType.Returns(registeredActionType);
            Microsoft.Extensions.DependencyInjection.ServiceCollectionServiceExtensions.AddSingleton(
                actions,
                action
            );
        }
        ScriptCapabilityBroker broker = new(
            features,
            Microsoft.Extensions.DependencyInjection.ServiceCollectionContainerBuilderExtensions.BuildServiceProvider(
                actions
            )
        );

        ScriptStorageService storage = new(db);
        ScriptHostBridgeFactory bridgeFactory = new(
            chat,
            Substitute.For<NomNomzBot.Application.Economy.Services.ICurrencyAccountService>(),
            Substitute.For<NomNomzBot.Application.Music.Services.IMusicService>(),
            Substitute.For<IHttpClientFactory>(),
            storage,
            tts,
            widgetService,
            widgetNotifier,
            Substitute.For<NomNomzBot.Application.Rewards.Services.IRewardService>(),
            Substitute.For<NomNomzBot.Application.Contracts.Analytics.IViewerAnalyticsService>(),
            Substitute.For<NomNomzBot.Application.Tts.Services.ITtsConfigService>(),
            Substitute.For<NomNomzBot.Application.Commands.Services.IScheduledPipelineService>(),
            db,
            Substitute.For<NomNomzBot.Application.Chat.Services.ISevenTvUserPaintResolver>(),
            Substitute.For<IOwnerActionService>(),
            Substitute.For<ITwitchUsersApi>(),
            TestMentionTargets.LoginsOnly(),
            Substitute.For<NomNomzBot.Application.Dashboard.Services.IStreamStatsService>()
        );

        ITriggerSampleCatalog samples = new TriggerSampleCatalog(
            [new FollowSampleSource(), new CommandSampleSource()],
            TimeProvider.System
        );
        return (
            new(
                db,
                tenant,
                executor ?? new JintScriptExecutor(),
                broker,
                bridgeFactory,
                tts,
                samples,
                new CodeScriptService(
                    db,
                    tenant,
                    executor ?? new JintScriptExecutor(),
                    ScriptBundlers.Real(),
                    new RecordingEventBus(),
                    TimeProvider.System,
                    new WidgetDependencyAllowlist(),
                    new ScriptBudget(),
                    ScriptBundlers.Stripper()
                )
            ),
            db,
            storage
        );
    }

    private static async Task<Guid> SeedAsync(
        AuthDbContext db,
        string js,
        IReadOnlyList<string> declaredCapabilities
    )
    {
        CodeScript script = new()
        {
            BroadcasterId = Channel,
            Name = "s",
            Language = "typescript",
            IsEnabled = true,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow,
        };
        db.CodeScripts.Add(script);
        CodeScriptVersion version = new()
        {
            CodeScriptId = script.Id,
            BroadcasterId = Channel,
            Version = 1,
            SourceCode = js,
            CompiledJs = js,
            CompiledHash = "h",
            ValidationStatus = "valid",
            DeclaredCapabilitiesJson = JsonConvert.SerializeObject(declaredCapabilities),
            CreatedAt = DateTime.UtcNow,
        };
        db.CodeScriptVersions.Add(version);
        script.CurrentVersionId = version.Id;
        await db.SaveChangesAsync();
        return script.Id;
    }

    private sealed class FollowSampleSource : ITriggerSampleSource
    {
        public TriggerSample Sample(DateTimeOffset now) =>
            new(
                "FollowEvent",
                "channel.follow",
                "42",
                "Sample Follower",
                new Dictionary<string, string>
                {
                    ["user"] = "Sample Follower",
                    ["user.id"] = "42",
                    ["followed_at"] = now.ToString("O"),
                }
            );
    }

    private sealed class CommandSampleSource : ITriggerSampleSource
    {
        public TriggerSample Sample(DateTimeOffset now) =>
            new(
                "command",
                "command",
                "42",
                "Sample Viewer",
                new Dictionary<string, string>
                {
                    ["user"] = "Sample Viewer",
                    ["args"] = string.Empty,
                    ["args.count"] = "0",
                    ["target"] = string.Empty,
                }
            );
    }

    private static ScriptTestRunRequest Request() => new(new Dictionary<string, string>(), []);

    [Fact]
    public async Task An_executor_failure_is_returned_with_its_code_not_thrown()
    {
        IScriptExecutor executor = Substitute.For<IScriptExecutor>();
        executor
            .ExecuteAsync(
                Arg.Any<ScriptExecutionRequest>(),
                Arg.Any<ScriptCapabilityGrant>(),
                Arg.Any<IScriptHostBridge>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(
                Result.Failure<ScriptExecutionOutcomeResult>("sandbox is down", "SANDBOX_DOWN")
            );
        (ScriptTestRunService sut, AuthDbContext db, _) = Build(executor: executor);
        Guid id = await SeedAsync(db, "bot.send('x');", []);

        Result<TestRunResultDto> result = await sut.RunAsync(id, Request());

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be("SANDBOX_DOWN");
        result.ErrorMessage.Should().Be("sandbox is down");
    }

    [Fact]
    public async Task Captures_side_effects_runs_reads_real_and_leaves_the_store_untouched()
    {
        (ScriptTestRunService sut, AuthDbContext db, ScriptStorageService storage) = Build();
        (await storage.SetAsync(Channel, "seeded", "hello")).IsSuccess.Should().BeTrue();

        const string js = """
            var v = nnz.api.storage.get('seeded');
            nnz.api.chat.send('read=' + v);
            nnz.api.storage.set('written', 'x');
            """;
        Guid id = await SeedAsync(db, js, ["storage.get", "chat.send", "storage.set"]);

        await sut.RunAsync(id, Request()); // warm Jint (cold-start deflake, see ScriptRunnerTests)
        TestRunResultDto result = (await sut.RunAsync(id, Request())).Value;

        result.Success.Should().BeTrue();
        // The real read reached the live store and its value flowed into the (captured) chat text.
        result.ChatOutput.Should().ContainSingle().Which.Should().Be("read=hello");
        // chat.send and storage.set are captured; storage.get (a read) ran real and is NOT an effect.
        result
            .CapturedEffects.Select(e => e.Name)
            .Should()
            .BeEquivalentTo("chat.send", "storage.set");
        result
            .CapturedEffects.Single(e => e.Name == "storage.set")
            .ArgsPreview.Should()
            .Contain("written");

        // The captured write never persisted; the pre-seeded key is intact.
        (await storage.GetAsync(Channel, "written"))
            .Should()
            .BeNull();
        (await storage.GetAsync(Channel, "seeded")).Should().Be("hello");
    }

    [Fact]
    public async Task A_test_run_shows_the_variables_the_script_changed_and_what_it_logged()
    {
        (ScriptTestRunService sut, AuthDbContext db, _) = Build();
        const string js = """
            bot.setVar('mood', 'happy');
            bot.setVar('count', '3');
            bot.setVar('keep', 'same');
            console.log('mood is', bot.getVar('mood'));
            """;
        Guid id = await SeedAsync(db, js, []);
        ScriptTestRunRequest request = new(
            new Dictionary<string, string> { ["mood"] = "calm", ["keep"] = "same" },
            []
        );

        await sut.RunAsync(id, request); // warm Jint
        TestRunResultDto result = (await sut.RunAsync(id, request)).Value;

        result.Success.Should().BeTrue(result.Error);
        result
            .VariablesSet.Should()
            .BeEquivalentTo(new Dictionary<string, string> { ["mood"] = "happy", ["count"] = "3" });
        result.Console.Should().Equal("mood is happy");
    }

    [Fact]
    public async Task A_failed_run_reports_the_line_and_column_of_the_throw()
    {
        (ScriptTestRunService sut, AuthDbContext db, _) = Build();
        Guid id = await SeedAsync(db, "const a = 1;\nthrow new Error('boom');\n", []);

        await sut.RunAsync(id, Request()); // warm Jint
        TestRunResultDto result = (await sut.RunAsync(id, Request())).Value;

        result.Success.Should().BeFalse();
        result.ErrorPosition.Should().NotBeNull();
        result.ErrorPosition!.Line.Should().Be(2);
        result.ErrorPosition.Column.Should().BeGreaterThan(0);
        result.Error.Should().Contain($"(line 2, column {result.ErrorPosition.Column})");
    }

    [Fact]
    public async Task A_passing_run_has_no_error_position()
    {
        (ScriptTestRunService sut, AuthDbContext db, _) = Build();
        Guid id = await SeedAsync(db, "const a = 1;\n", []);

        TestRunResultDto result = (await sut.RunAsync(id, Request())).Value;

        result.Success.Should().BeTrue();
        result.ErrorPosition.Should().BeNull();
    }

    [Fact]
    public async Task A_throwing_script_fails_with_an_error_and_no_effects()
    {
        (ScriptTestRunService sut, AuthDbContext db, _) = Build();
        Guid id = await SeedAsync(db, "throw new Error('boom');", []);

        await sut.RunAsync(id, Request()); // warm Jint
        TestRunResultDto result = (await sut.RunAsync(id, Request())).Value;

        result.Success.Should().BeFalse();
        result.Error.Should().NotBeNullOrEmpty();
        result.CapturedEffects.Should().BeEmpty();
        result.ChatOutput.Should().BeEmpty();
    }

    [Fact]
    public async Task A_capability_the_grant_did_not_include_is_denied_and_never_captured()
    {
        (ScriptTestRunService sut, AuthDbContext db, _) = Build();
        // The script calls chat.send but declares nothing → the grant is empty → the executor denies at run time.
        Guid id = await SeedAsync(db, "nnz.api.chat.send('hi');", []);

        await sut.RunAsync(id, Request()); // warm Jint
        TestRunResultDto result = (await sut.RunAsync(id, Request())).Value;

        result.Success.Should().BeFalse();
        result.Error.Should().Contain("chat.send");
        result.CapturedEffects.Should().BeEmpty();
    }

    [Fact]
    public async Task A_grant_forbidden_by_a_disabled_feature_flag_fails_closed()
    {
        (ScriptTestRunService sut, AuthDbContext db, _) = Build(flagsEnabled: false);
        Guid id = await SeedAsync(db, "nnz.api.chat.send('hi');", ["chat.send"]);

        TestRunResultDto result = (await sut.RunAsync(id, Request())).Value;

        result.Success.Should().BeFalse();
        result.Error.Should().NotBeNullOrEmpty();
        result.CapturedEffects.Should().BeEmpty();
    }

    // A test run speaks nothing, but the script must get the same result shape a live run gets: the voice the
    // channel would really use, the length, and a duration (0, nothing was synthesized). A null voice made
    // `t.voiceId.length` throw only in the preview.
    [Fact]
    public async Task A_captured_tts_speak_returns_the_voice_a_live_run_would_use()
    {
        ITtsDispatchService tts = Substitute.For<ITtsDispatchService>();
        tts.ResolveVoiceAsync(
                Channel,
                Arg.Any<string>(),
                Arg.Is<string?>(v => v == null),
                Arg.Any<TtsSpeaker>(),
                Arg.Any<CancellationToken>()
            )
            .Returns("en-GB-Sonia");
        (ScriptTestRunService sut, AuthDbContext db, _) = Build(tts: tts);
        const string js = """
            var t = nnz.api.tts.speak('hello world');
            nnz.api.chat.send(t.voiceId + '|' + t.characterCount + '|' + t.durationMs);
            """;
        Guid id = await SeedAsync(db, js, ["tts.speak", "chat.send"]);

        await sut.RunAsync(id, Request()); // warm Jint
        TestRunResultDto result = (await sut.RunAsync(id, Request())).Value;

        result.Success.Should().BeTrue();
        result.ChatOutput.Should().ContainSingle().Which.Should().Be("en-GB-Sonia|11|0");
        result.CapturedEffects.Select(e => e.Name).Should().Contain("tts.speak");
        await tts.DidNotReceiveWithAnyArgs().RequestSpeakAsync(default!);
    }

    // A live run refuses a voice the catalogue does not know, and the script sees null. The preview must too.
    [Fact]
    public async Task A_captured_tts_speak_with_an_unknown_voice_returns_null_like_a_live_run()
    {
        ITtsDispatchService tts = Substitute.For<ITtsDispatchService>();
        tts.ResolveVoiceAsync(
                Channel,
                Arg.Any<string>(),
                "no-such-voice",
                Arg.Any<TtsSpeaker>(),
                Arg.Any<CancellationToken>()
            )
            .Returns((string?)null);
        (ScriptTestRunService sut, AuthDbContext db, _) = Build(tts: tts);
        const string js = """
            var t = nnz.api.tts.speak('hello', 'no-such-voice');
            nnz.api.chat.send(t === null ? 'refused' : 'spoke');
            """;
        Guid id = await SeedAsync(db, js, ["tts.speak", "chat.send"]);

        await sut.RunAsync(id, Request()); // warm Jint
        TestRunResultDto result = (await sut.RunAsync(id, Request())).Value;

        result.ChatOutput.Should().ContainSingle().Which.Should().Be("refused");
    }

    private const string ChatsUserAndRole = """
        nnz.api.chat.send(bot.getVar('user') + '|' + bot.getVar('user.role') + '|' + bot.getVar('followed_at'));
        """;

    [Fact]
    public async Task A_command_trigger_turns_the_request_args_into_one_based_arg_variables()
    {
        (ScriptTestRunService sut, AuthDbContext db, _) = Build();
        Guid id = await SeedAsync(
            db,
            "nnz.api.chat.send(bot.getVar('args.1') + '|' + bot.getVar('args.2') + '|' + bot.getVar('args.count') + '|' + bot.getVar('args'));",
            ["chat.send"]
        );
        ScriptTestRunRequest request = new(
            new Dictionary<string, string>(),
            ["20", "6"],
            Trigger: "command"
        );

        TestRunResultDto result = (await sut.RunAsync(id, request)).Value;

        result.Success.Should().BeTrue(result.Error);
        result.ChatOutput.Should().ContainSingle().Which.Should().Be("20|6|2|20 6");
    }

    [Fact]
    public async Task A_trigger_seeds_the_sample_variables_and_the_viewer_role_like_the_live_event()
    {
        (ScriptTestRunService sut, AuthDbContext db, _) = Build();
        Guid id = await SeedAsync(db, ChatsUserAndRole, ["chat.send"]);
        ScriptTestRunRequest request = new(
            new Dictionary<string, string>(),
            [],
            Trigger: "FollowEvent",
            Role: "moderator"
        );

        await sut.RunAsync(id, request); // warm Jint
        TestRunResultDto result = (await sut.RunAsync(id, request)).Value;

        result.Success.Should().BeTrue(result.Error);
        string[] parts = result.ChatOutput.Should().ContainSingle().Subject.Split('|');
        parts[0].Should().Be("Sample Follower");
        parts[1].Should().Be("moderator");
        DateTimeOffset
            .Parse(parts[2])
            .Should()
            .BeCloseTo(DateTimeOffset.UtcNow, TimeSpan.FromMinutes(1));
    }

    [Fact]
    public async Task A_request_variable_overrides_the_same_key_of_the_sample()
    {
        (ScriptTestRunService sut, AuthDbContext db, _) = Build();
        Guid id = await SeedAsync(db, ChatsUserAndRole, ["chat.send"]);
        ScriptTestRunRequest request = new(
            new Dictionary<string, string> { ["user"] = "Edited Name" },
            [],
            Trigger: "FollowEvent"
        );

        await sut.RunAsync(id, request); // warm Jint
        TestRunResultDto result = (await sut.RunAsync(id, request)).Value;

        result.ChatOutput.Should().ContainSingle().Which.Should().StartWith("Edited Name|");
    }

    [Fact]
    public async Task A_role_alias_is_normalised_to_its_token()
    {
        (ScriptTestRunService sut, AuthDbContext db, _) = Build();
        Guid id = await SeedAsync(db, ChatsUserAndRole, ["chat.send"]);
        ScriptTestRunRequest request = new(
            new Dictionary<string, string>(),
            [],
            Trigger: "FollowEvent",
            Role: "mod"
        );

        await sut.RunAsync(id, request); // warm Jint
        TestRunResultDto result = (await sut.RunAsync(id, request)).Value;

        result.ChatOutput.Should().ContainSingle().Which.Split('|')[1].Should().Be("moderator");
    }

    [Fact]
    public async Task An_unknown_role_fails_validation_naming_the_role_and_runs_nothing()
    {
        (ScriptTestRunService sut, AuthDbContext db, _) = Build();
        Guid id = await SeedAsync(db, ChatsUserAndRole, ["chat.send"]);
        ScriptTestRunRequest request = new(new Dictionary<string, string>(), [], Role: "king");

        Result<TestRunResultDto> result = await sut.RunAsync(id, request);

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be("VALIDATION_FAILED");
        result.ErrorMessage.Should().Contain("king");
    }

    [Fact]
    public async Task An_unknown_trigger_fails_validation_naming_the_id_and_runs_nothing()
    {
        (ScriptTestRunService sut, AuthDbContext db, _) = Build();
        Guid id = await SeedAsync(db, ChatsUserAndRole, ["chat.send"]);
        ScriptTestRunRequest request = new(
            new Dictionary<string, string>(),
            [],
            Trigger: "NopeEvent"
        );

        Result<TestRunResultDto> result = await sut.RunAsync(id, request);

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be("VALIDATION_FAILED");
        result.ErrorMessage.Should().Contain("NopeEvent");
    }

    [Fact]
    public async Task A_request_without_trigger_or_role_behaves_as_before()
    {
        (ScriptTestRunService sut, AuthDbContext db, _) = Build();
        Guid id = await SeedAsync(
            db,
            "nnz.api.chat.send(bot.getVar('user') === null ? 'none' : 'some');",
            ["chat.send"]
        );

        await sut.RunAsync(id, Request()); // warm Jint
        TestRunResultDto result = (await sut.RunAsync(id, Request())).Value;

        result.ChatOutput.Should().ContainSingle().Which.Should().Be("none");
    }

    [Fact]
    public async Task The_timeline_lists_console_chat_and_effects_in_the_order_they_happened()
    {
        (ScriptTestRunService sut, AuthDbContext db, _) = Build();
        const string js = """
            console.log('a');
            nnz.api.chat.send('b');
            nnz.api.storage.set('k', 'c');
            console.log('d');
            """;
        Guid id = await SeedAsync(db, js, ["chat.send", "storage.set"]);

        await sut.RunAsync(id, Request()); // warm Jint
        TestRunResultDto result = (await sut.RunAsync(id, Request())).Value;

        result.Success.Should().BeTrue(result.Error);
        result.Timeline.Select(t => t.Seq).Should().Equal(1, 2, 3, 4);
        result.Timeline.Select(t => t.Kind).Should().Equal("console", "chat", "effect", "console");
        result.Timeline[0].Text.Should().Be("a");
        result.Timeline[1].Text.Should().Be("b");
        result.Timeline[2].Text.Should().Contain("storage.set").And.Contain("k");
        result.Timeline[3].Text.Should().Be("d");

        // The old fields keep their values for existing clients.
        result.ChatOutput.Should().Equal("b");
        result.CapturedEffects.Select(e => e.Name).Should().Equal("chat.send", "storage.set");
        result.Console.Should().Equal("a", "d");
    }

    [Fact]
    public async Task A_follow_test_run_shows_the_chat_the_obs_scene_switch_and_the_widget_emit_in_order()
    {
        NomNomzBot.Domain.Chat.Interfaces.IChatProvider chat =
            Substitute.For<NomNomzBot.Domain.Chat.Interfaces.IChatProvider>();
        NomNomzBot.Application.Widgets.Services.IWidgetEventNotifier widgetNotifier =
            Substitute.For<NomNomzBot.Application.Widgets.Services.IWidgetEventNotifier>();
        NomNomzBot.Application.Widgets.Services.IWidgetService widgetService =
            Substitute.For<NomNomzBot.Application.Widgets.Services.IWidgetService>();
        NomNomzBot.Application.Widgets.Dtos.WidgetDetail alerts = new(
            Id: Guid.NewGuid(),
            Name: "alerts",
            Description: null,
            Framework: "vue",
            Source: "custom",
            IsEnabled: true,
            OverlayUrl: null,
            ActiveVersionId: null,
            GalleryItemId: null,
            Settings: new(),
            EventSubscriptions: [],
            LastRuntimeError: null,
            LastRanAt: null,
            CreatedAt: DateTime.UtcNow,
            UpdatedAt: DateTime.UtcNow,
            GalleryUpdateAvailable: false,
            IsAttached: true,
            IsCustomized: false
        );
        widgetService
            .ListAsync(Arg.Any<string>(), Arg.Any<PaginationParams>(), Arg.Any<CancellationToken>())
            .Returns(
                Result.Success(
                    new PagedList<NomNomzBot.Application.Widgets.Dtos.WidgetDetail>(
                        [alerts],
                        1,
                        100,
                        1
                    )
                )
            );
        (ScriptTestRunService sut, AuthDbContext db, _) = Build(
            chat: chat,
            widgetNotifier: widgetNotifier,
            registeredActionType: "obs_switch_scene",
            widgetService: widgetService
        );
        const string js = """
            nnz.api.chat.send('Welcome ' + bot.getVar('user') + '!');
            nnz.api.actions.invoke('obs_switch_scene', { scene: 'Follow Alert' });
            nnz.api.widget.emit('alerts', 'follow', { who: bot.getVar('user') });
            """;
        Guid id = await SeedAsync(
            db,
            js,
            ["chat.send", "actions.invoke:obs_switch_scene", "widget.emit"]
        );
        ScriptTestRunRequest request = new(
            new Dictionary<string, string>(),
            [],
            Trigger: "FollowEvent"
        );

        await sut.RunAsync(id, request); // warm Jint
        TestRunResultDto result = (await sut.RunAsync(id, request)).Value;

        result.Success.Should().BeTrue(result.Error);
        result.Timeline.Select(t => t.Seq).Should().Equal(1, 2, 3);
        result.Timeline.Select(t => t.Kind).Should().Equal("chat", "effect", "effect");
        result.Timeline[0].Text.Should().Contain("Sample Follower");
        result
            .Timeline[1]
            .Text.Should()
            .Contain("actions.invoke:obs_switch_scene")
            .And.Contain("Follow Alert");
        result.Timeline[2].Text.Should().Contain("widget.emit").And.Contain("follow");

        // Nothing went out live: no real chat message and no real widget push.
        await chat.DidNotReceiveWithAnyArgs().SendMessageAsync(default, default!);
        await widgetNotifier
            .DidNotReceiveWithAnyArgs()
            .SendWidgetEventAsync(default, default, default!, default);
    }

    [Fact]
    public async Task A_chat_send_appears_once_in_the_timeline()
    {
        (ScriptTestRunService sut, AuthDbContext db, _) = Build();
        Guid id = await SeedAsync(db, "nnz.api.chat.send('only');", ["chat.send"]);

        await sut.RunAsync(id, Request()); // warm Jint
        TestRunResultDto result = (await sut.RunAsync(id, Request())).Value;

        result.Timeline.Should().ContainSingle().Which.Kind.Should().Be("chat");
        result.Timeline[0].Text.Should().Be("only");
    }

    [Fact]
    public async Task Bot_send_at_the_end_of_the_script_is_the_last_timeline_row()
    {
        (ScriptTestRunService sut, AuthDbContext db, _) = Build();
        const string js = """
            nnz.api.chat.send('first');
            console.log('middle');
            bot.send('last');
            """;
        Guid id = await SeedAsync(db, js, ["chat.send"]);

        await sut.RunAsync(id, Request()); // warm Jint
        TestRunResultDto result = (await sut.RunAsync(id, Request())).Value;

        result.Timeline.Select(t => t.Text).Should().Equal("first", "middle", "last");
        result.Timeline[^1].Kind.Should().Be("chat");
        result.Timeline.Select(t => t.Seq).Should().Equal(1, 2, 3);
    }

    private static ProjectDto EditorProject(string code) =>
        new(
            new Dictionary<string, string> { ["index.ts"] = code },
            new("index.ts", "script", "typescript", [])
        );

    [Fact]
    public async Task Given_project_files_the_run_executes_them_and_stores_nothing()
    {
        (ScriptTestRunService sut, AuthDbContext db, _) = Build();
        Guid id = await SeedAsync(db, "nnz.api.chat.send('saved code');", ["chat.send"]);
        Guid? liveBefore = db.CodeScripts.Single(s => s.Id == id).CurrentVersionId;

        Result<TestRunResultDto> result = await sut.RunAsync(
            id,
            Request() with
            {
                Project = EditorProject("nnz.api.chat.send('editor code');"),
            }
        );

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        result.Value.Success.Should().BeTrue(result.Value.Error);
        result.Value.ChatOutput.Should().Equal("editor code");
        db.CodeScriptVersions.Count(v => v.CodeScriptId == id).Should().Be(1);
        db.CodeScripts.Single(s => s.Id == id).CurrentVersionId.Should().Be(liveBefore);
    }

    [Fact]
    public async Task Project_files_with_a_syntax_error_fail_with_the_reason_and_line_and_store_nothing()
    {
        (ScriptTestRunService sut, AuthDbContext db, _) = Build();
        Guid id = await SeedAsync(db, "nnz.api.chat.send('saved code');", ["chat.send"]);
        Guid? liveBefore = db.CodeScripts.Single(s => s.Id == id).CurrentVersionId;

        Result<TestRunResultDto> result = await sut.RunAsync(
            id,
            Request() with
            {
                Project = EditorProject("let a = 1;\nlet b = 2;\nlet c = ;\n"),
            }
        );

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be("VALIDATION_FAILED");
        result.ErrorMessage.Should().Contain("index.ts:3:9");
        ProjectBuildFailure failure = result
            .ErrorData.Should()
            .BeOfType<ProjectBuildFailure>()
            .Subject;
        failure.Errors.Should().ContainSingle();
        failure.Errors[0].Line.Should().Be(3);
        failure.Errors[0].File.Should().Be("index.ts");
        db.CodeScriptVersions.Count(v => v.CodeScriptId == id).Should().Be(1);
        db.CodeScripts.Single(s => s.Id == id).CurrentVersionId.Should().Be(liveBefore);
    }

    [Fact]
    public async Task Without_project_files_the_saved_version_runs()
    {
        (ScriptTestRunService sut, AuthDbContext db, _) = Build();
        Guid id = await SeedAsync(db, "nnz.api.chat.send('saved code');", ["chat.send"]);

        Result<TestRunResultDto> result = await sut.RunAsync(id, Request());

        result.Value.Success.Should().BeTrue(result.Value.Error);
        result.Value.ChatOutput.Should().Equal("saved code");
    }
}
