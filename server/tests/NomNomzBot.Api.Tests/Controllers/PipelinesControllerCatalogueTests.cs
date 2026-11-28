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
using Microsoft.AspNetCore.Mvc;
using NomNomzBot.Api.Controllers.V1;
using NomNomzBot.Api.Models;
using NomNomzBot.Application.Abstractions.Localization;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Commands.Dtos;
using NomNomzBot.Application.Commands.Services;
using NomNomzBot.Application.Contracts.PlatformContent;
using NSubstitute;

namespace NomNomzBot.Api.Tests.Controllers;

/// <summary>
/// Proves the pipeline action-catalogue endpoint (commands-pipelines.md §3.13): it emits a descriptor for every
/// registered <see cref="ICommandAction"/> and <see cref="ICommandCondition"/> — sourced from the DI registry so
/// the builder palette can never drift — carrying each action's <see cref="LocalizedText"/> Category/Description
/// KEYS through to the wire DTO unchanged (S-SCHEMA-I18N-d — every action supplies its own, there is no default).
/// </summary>
public sealed class PipelinesControllerCatalogueTests
{
    private sealed class FakeAction(
        string type,
        string category,
        IReadOnlyList<PipelineActionFieldDescriptor>? fields = null
    ) : ICommandAction
    {
        public string ActionType => type;
        public LocalizedText Category => new(category);
        public LocalizedText Description => new($"pipeline.{type}.description");
        public IReadOnlyList<PipelineActionFieldDescriptor> Fields => fields ?? [];

        public Task<Application.Abstractions.Pipeline.ActionResult> ExecuteAsync(
            PipelineExecutionContext ctx,
            ActionDefinition action
        ) => Task.FromResult(Application.Abstractions.Pipeline.ActionResult.Success(string.Empty));
    }

    private sealed class FakeCondition(string type) : ICommandCondition
    {
        public string ConditionType => type;

        public Task<bool> EvaluateAsync(
            PipelineExecutionContext ctx,
            ConditionDefinition condition
        ) => Task.FromResult(true);
    }

    [Fact]
    public void Catalogue_lists_every_registered_action_and_condition_ordered_by_category_then_type()
    {
        List<ICommandAction> actions =
        [
            new FakeAction("timeout", "moderation"),
            new FakeAction("send_message", "chat"),
        ];
        List<ICommandCondition> conditions = [new FakeCondition("user_role")];
        PipelinesController controller = new(
            Substitute.For<IPipelineService>(),
            Substitute.For<IPipelineTestRunService>(),
            Substitute.For<ICommandConfigValidator>(),
            actions,
            conditions,
            Substitute.For<IPlatformDefaultRestoreService>(),
            Substitute.For<IActionPermissionGuard>(),
            Substitute.For<NomNomzBot.Application.Abstractions.Auth.ICurrentUserService>()
        );

        IActionResult result = controller.ListActionCatalogue("chan");

        OkObjectResult ok = result.Should().BeOfType<OkObjectResult>().Subject;
        StatusResponseDto<PipelineCatalogueDto> body = ok
            .Value.Should()
            .BeOfType<StatusResponseDto<PipelineCatalogueDto>>()
            .Subject;
        PipelineCatalogueDto data = body.Data!;

        data.Actions.Should().HaveCount(2);
        // Ordered category→type: chat/send_message before moderation/timeout.
        data.Actions[0].Type.Should().Be("send_message");
        data.Actions[0].Category.Key.Should().Be("chat");
        data.Actions[0].Description.Key.Should().Be("pipeline.send_message.description");
        data.Actions[1].Type.Should().Be("timeout");
        data.Conditions.Should().ContainSingle().Which.Type.Should().Be("user_role");
    }

    [Fact]
    public void Catalogue_maps_field_descriptors_including_kind_and_enum_options()
    {
        List<ICommandAction> actions =
        [
            new FakeAction(
                "timeout",
                "moderation",
                [
                    new("user_id", PipelineActionFieldKind.TwitchUser, Required: false),
                    new("duration", PipelineActionFieldKind.Number, Required: true),
                    new(
                        "mode",
                        PipelineActionFieldKind.Enum,
                        Required: true,
                        Options: ["off", "track", "context"]
                    ),
                ]
            ),
        ];
        PipelinesController controller = new(
            Substitute.For<IPipelineService>(),
            Substitute.For<IPipelineTestRunService>(),
            Substitute.For<ICommandConfigValidator>(),
            actions,
            [],
            Substitute.For<IPlatformDefaultRestoreService>(),
            Substitute.For<IActionPermissionGuard>(),
            Substitute.For<NomNomzBot.Application.Abstractions.Auth.ICurrentUserService>()
        );

        IActionResult result = controller.ListActionCatalogue("chan");

        OkObjectResult ok = result.Should().BeOfType<OkObjectResult>().Subject;
        PipelineCatalogueDto data = ok
            .Value.Should()
            .BeOfType<StatusResponseDto<PipelineCatalogueDto>>()
            .Subject.Data!;

        IReadOnlyList<PipelineActionFieldDto> fields = data.Actions[0].Fields;
        fields.Should().HaveCount(3);
        fields[0].Name.Should().Be("user_id");
        fields[0].Kind.Should().Be("twitch_user");
        fields[0].Required.Should().BeFalse();
        fields[1].Kind.Should().Be("number");
        fields[1].Required.Should().BeTrue();
        fields[2].Kind.Should().Be("enum");
        fields[2].Options.Should().BeEquivalentTo(["off", "track", "context"]);
    }

    [Fact]
    public void Catalogue_carries_Templated_so_the_builder_knows_which_fields_take_placeholders()
    {
        ICommandAction[] actions =
        [
            new FakeAction(
                "send_message",
                "chat",
                [
                    new("message", PipelineActionFieldKind.Text, Required: true, Templated: true),
                    new("delay", PipelineActionFieldKind.Number),
                    new("announce", PipelineActionFieldKind.Boolean),
                ]
            ),
        ];
        PipelinesController controller = new(
            Substitute.For<IPipelineService>(),
            Substitute.For<IPipelineTestRunService>(),
            Substitute.For<ICommandConfigValidator>(),
            actions,
            [],
            Substitute.For<IPlatformDefaultRestoreService>(),
            Substitute.For<IActionPermissionGuard>(),
            Substitute.For<NomNomzBot.Application.Abstractions.Auth.ICurrentUserService>()
        );

        OkObjectResult ok = controller
            .ListActionCatalogue("chan")
            .Should()
            .BeOfType<OkObjectResult>()
            .Subject;
        PipelineCatalogueDto data = ok
            .Value.Should()
            .BeOfType<StatusResponseDto<PipelineCatalogueDto>>()
            .Subject.Data!;

        IReadOnlyList<PipelineActionFieldDto> fields = data.Actions.Single().Fields;
        fields.Single(f => f.Name == "message").Templated.Should().BeTrue();
        fields.Single(f => f.Name == "delay").Templated.Should().BeFalse();
        fields.Single(f => f.Name == "announce").Templated.Should().BeFalse();
    }

    [Fact]
    public void Catalogue_carries_DeclaresVariable_and_default_for_fields_that_name_a_variable()
    {
        ICommandAction[] actions =
        [
            new FakeAction(
                "set_variable",
                "flow",
                [
                    new(
                        "name",
                        PipelineActionFieldKind.Text,
                        Required: true,
                        DeclaresVariable: true
                    ),
                    new("value", PipelineActionFieldKind.Text, Templated: true),
                ]
            ),
            new FakeAction(
                "pick_from_list",
                "pick_lists",
                [
                    new("list", PipelineActionFieldKind.Text, Required: true),
                    new(
                        "variable",
                        PipelineActionFieldKind.Text,
                        DeclaresVariable: true,
                        DeclaredVariableDefault: "pick"
                    ),
                ]
            ),
        ];
        PipelinesController controller = new(
            Substitute.For<IPipelineService>(),
            Substitute.For<IPipelineTestRunService>(),
            Substitute.For<ICommandConfigValidator>(),
            actions,
            [],
            Substitute.For<IPlatformDefaultRestoreService>(),
            Substitute.For<IActionPermissionGuard>(),
            Substitute.For<NomNomzBot.Application.Abstractions.Auth.ICurrentUserService>()
        );

        OkObjectResult ok = controller
            .ListActionCatalogue("chan")
            .Should()
            .BeOfType<OkObjectResult>()
            .Subject;
        PipelineCatalogueDto data = ok
            .Value.Should()
            .BeOfType<StatusResponseDto<PipelineCatalogueDto>>()
            .Subject.Data!;

        PipelineActionDescriptorDto pick = data.Actions.Single(a => a.Type == "pick_from_list");
        PipelineActionDescriptorDto set = data.Actions.Single(a => a.Type == "set_variable");

        set.Fields.Single(f => f.Name == "name").DeclaresVariable.Should().BeTrue();
        set.Fields.Single(f => f.Name == "name").DeclaredVariableDefault.Should().BeNull();
        set.Fields.Single(f => f.Name == "value").DeclaresVariable.Should().BeFalse();
        pick.Fields.Single(f => f.Name == "variable").DeclaresVariable.Should().BeTrue();
        pick.Fields.Single(f => f.Name == "variable").DeclaredVariableDefault.Should().Be("pick");
        pick.Fields.Single(f => f.Name == "list").DeclaresVariable.Should().BeFalse();
    }

    [Fact]
    public void Catalogue_carries_the_most_values_a_list_field_takes()
    {
        ICommandAction[] actions =
        [
            new FakeAction(
                "set_stream_info",
                "stream",
                [
                    new("title", PipelineActionFieldKind.Text),
                    new("tags", PipelineActionFieldKind.Text, Repeatable: true, MaxItems: 10),
                ]
            ),
        ];
        PipelinesController controller = new(
            Substitute.For<IPipelineService>(),
            Substitute.For<IPipelineTestRunService>(),
            Substitute.For<ICommandConfigValidator>(),
            actions,
            [],
            Substitute.For<IPlatformDefaultRestoreService>(),
            Substitute.For<IActionPermissionGuard>(),
            Substitute.For<NomNomzBot.Application.Abstractions.Auth.ICurrentUserService>()
        );

        PipelineCatalogueDto data = controller
            .ListActionCatalogue("chan")
            .Should()
            .BeOfType<OkObjectResult>()
            .Subject.Value.Should()
            .BeOfType<StatusResponseDto<PipelineCatalogueDto>>()
            .Subject.Data!;

        PipelineActionDescriptorDto step = data.Actions.Single(a => a.Type == "set_stream_info");
        step.Fields.Single(f => f.Name == "tags").MaxItems.Should().Be(10);
        step.Fields.Single(f => f.Name == "title").MaxItems.Should().BeNull();
    }
}
