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
using NomNomzBot.Application.Abstractions.Localization;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Infrastructure.Platform.Pipeline;
using NomNomzBot.Infrastructure.Platform.Templating;

namespace NomNomzBot.Infrastructure.Tests.Platform.Pipeline;

/// <summary>
/// PE-03: the validate endpoint refuses a new check with no rules (EMPTY_CHECK), the same as the save.
/// A check with a rule, and an old step with no check at all, stay valid.
/// </summary>
public sealed class CommandConfigValidatorEmptyCheckTests
{
    private sealed class FakeSendAction : ICommandAction
    {
        public string ActionType => "send_message";

        public LocalizedText Category => new("pipeline.category.test_fixture");
        public LocalizedText Description => new("pipeline.test_fixture.description");
        public IReadOnlyList<PipelineActionFieldDescriptor> Fields =>
            [new("message", PipelineActionFieldKind.Text, Required: true)];

        public Task<ActionResult> ExecuteAsync(
            PipelineExecutionContext ctx,
            ActionDefinition action
        ) => Task.FromResult(ActionResult.Success());
    }

    private static CommandConfigValidator BuildValidator() =>
        new([new FakeSendAction()], new TemplateHelperValidator());

    private static PipelineGraphInput OneStep(string? conditionType, string? rulesJson)
    {
        Dictionary<string, object?> config = new()
        {
            ["message"] = JsonSerializer.SerializeToElement("hi"),
        };
        Dictionary<string, object?>? conditionParams = rulesJson switch
        {
            null => null,
            _ => new Dictionary<string, object?>
            {
                ["match"] = JsonSerializer.SerializeToElement("any"),
                ["rules"] = JsonDocument.Parse(rulesJson).RootElement.Clone(),
            },
        };

        return new PipelineGraphInput([
            new PipelineStepInput("send_message", config, conditionType, conditionParams),
        ]);
    }

    [Fact]
    public async Task A_check_with_no_rules_is_refused_with_EMPTY_CHECK()
    {
        PipelineValidationResult result = (
            await BuildValidator().ValidatePipelineAsync(OneStep("group", "[]"))
        ).Value;

        result.IsValid.Should().BeFalse();
        result.ErrorCode.Should().Be("EMPTY_CHECK");
    }

    [Fact]
    public async Task A_check_with_a_rule_is_valid()
    {
        PipelineValidationResult result = (
            await BuildValidator()
                .ValidatePipelineAsync(
                    OneStep("group", """[{"type":"user_role","min_role":"moderator"}]""")
                )
        ).Value;

        result.IsValid.Should().BeTrue(result.ErrorMessage);
    }

    [Fact]
    public async Task An_old_step_without_a_check_is_valid()
    {
        PipelineValidationResult result = (
            await BuildValidator().ValidatePipelineAsync(OneStep(null, null))
        ).Value;

        result.IsValid.Should().BeTrue(result.ErrorMessage);
    }
}
