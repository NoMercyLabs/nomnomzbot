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

using NomNomzBot.Application.Abstractions.Localization;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Platform.Pipeline;

namespace NomNomzBot.Infrastructure.Commands.PipelineActions;

/// <summary>What a switch step found: the name a streamer knows it by, and whether it is on now.</summary>
public sealed record SwitchReading(string Name, bool IsOn);

/// <summary>
/// The shared part of every step that switches one thing of the channel on or off. Parameters: the thing itself
/// (a picker) and <c>state</c> (<c>on</c>, <c>off</c> or <c>toggle</c>). A switch that is right already writes
/// nothing. Writes <c>{switch.name}</c> and <c>{switch.state}</c> for later steps. The settings changed are those
/// of the main channel, also when the run started in a linked Kick or YouTube chat.
/// </summary>
/// <param name="channels">Finds the main channel of the run.</param>
public abstract class SwitchActionBase(IChannelRegistry channels) : ICommandAction
{
    private const string NameVariable = "switch.name";
    private const string StateVariable = "switch.state";
    private const string On = "on";
    private const string Off = "off";
    private const string Toggle = "toggle";

    private static readonly string[] States = [On, Off, Toggle];

    public abstract string ActionType { get; }

    // Properties and not constructor arguments: the script typings read the fields of a step that was never built.

    /// <summary>What the step switches, in the words of its messages ("timer").</summary>
    protected abstract string Noun { get; }

    /// <summary>The parameter that names the thing to switch.</summary>
    protected abstract string TargetField { get; }

    /// <summary>The picker of that parameter.</summary>
    protected abstract PipelineActionFieldKind TargetKind { get; }

    /// <summary>The choices, when the thing to switch is one of a fixed list.</summary>
    protected virtual IReadOnlyList<string>? TargetOptions => null;

    public LocalizedText Category => new("pipeline.category.switches");

    public LocalizedText Description => new($"pipeline.{ActionType}.description");

    public IReadOnlyList<string> OutputVariables => [NameVariable, StateVariable];

    public IReadOnlyList<PipelineActionFieldDescriptor> Fields =>
        [
            new(
                TargetField,
                TargetKind,
                Required: true,
                Options: TargetOptions,
                Description: new($"pipeline.{ActionType}.{TargetField}.help")
            ),
            new(
                "state",
                PipelineActionFieldKind.Enum,
                Required: true,
                Options: States,
                Description: new($"pipeline.{ActionType}.state.help")
            ),
        ];

    public async Task<ActionResult> ExecuteAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action
    )
    {
        string target = (action.GetString(TargetField) ?? string.Empty).Trim();
        if (target.Length == 0)
            return ActionResult.Failure($"This step has no {Noun} yet. Choose one in the step.");

        string state = (action.GetString("state") ?? string.Empty).Trim().ToLowerInvariant();
        if (!States.Contains(state))
            return ActionResult.Failure(
                $"This step does not say what to do with the {Noun}. Choose on, off or toggle in the step."
            );

        Guid channel = PipelineConfigChannel.Of(channels, ctx);
        Result<SwitchReading> found = await ReadAsync(channel, target, ctx.CancellationToken);
        if (found.IsFailure)
            return Failed(found);

        SwitchReading current = found.Value;
        bool wanted = state switch
        {
            On => true,
            Off => false,
            _ => !current.IsOn,
        };
        if (wanted != current.IsOn)
        {
            Result written = await WriteAsync(channel, target, wanted, ctx.CancellationToken);
            if (written.IsFailure)
                return Failed(written);
        }

        string now = wanted ? On : Off;
        ctx.Variables[NameVariable] = current.Name;
        ctx.Variables[StateVariable] = now;
        return ActionResult.Success($"{Noun} '{current.Name}' is {now}");
    }

    /// <summary>Finds the thing to switch in <paramref name="channel"/>.</summary>
    protected abstract Task<Result<SwitchReading>> ReadAsync(
        Guid channel,
        string target,
        CancellationToken ct
    );

    /// <summary>Switches it, through the service the dashboard uses.</summary>
    protected abstract Task<Result> WriteAsync(
        Guid channel,
        string target,
        bool on,
        CancellationToken ct
    );

    /// <summary>The answer for a saved choice that is no longer there.</summary>
    protected static Result<SwitchReading> Missing() =>
        Result.Failure<SwitchReading>("Not found.", "NOT_FOUND");

    private ActionResult Failed(Result result) =>
        result.ErrorCode switch
        {
            "NOT_FOUND" => ActionResult.Failure(
                $"The {Noun} of this step no longer exists. Choose another one in the step.",
                result.ErrorCode
            ),
            _ => ActionResult.Failure(
                result.ErrorMessage ?? $"The {Noun} could not be switched.",
                result.ErrorCode
            ),
        };
}
