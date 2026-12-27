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

using System.Globalization;
using NomNomzBot.Application.Abstractions.Localization;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Moderation.Dtos;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Domain.Moderation.SpamDefense;
using NomNomzBot.Infrastructure.Moderation.Lockdown;

namespace NomNomzBot.Infrastructure.Moderation.PipelineActions;

/// <summary>
/// Starts a lockdown: the chosen room settings are tightened for the channel's lockdown length and then put back.
/// <c>lockdown.minutes</c> holds how many minutes are left.
/// </summary>
public sealed class StartLockdownAction(IPipelineRoomService room, TimeProvider time)
    : ICommandAction
{
    private const string MinutesVariable = "lockdown.minutes";

    private static readonly string[] ControlNames =
    [
        .. TwitchLockdownAdapter.DrivenControls.Select(control => control.ToString()),
    ];

    public string ActionType => "start_lockdown";

    public IReadOnlyList<string> OutputVariables => [MinutesVariable];

    public LocalizedText Category => new("pipeline.category.moderation");

    public LocalizedText Description => new("pipeline.start_lockdown.description");

    public IReadOnlyList<PipelineActionFieldDescriptor> Fields =>
        [
            new(
                "reason",
                PipelineActionFieldKind.Text,
                Required: true,
                Templated: true,
                Description: new("pipeline.start_lockdown.reason.help")
            ),
            new(
                "controls",
                PipelineActionFieldKind.Enum,
                Required: true,
                Repeatable: true,
                Options: ControlNames,
                Description: new("pipeline.start_lockdown.controls.help"),
                MaxItems: ControlNames.Length
            ),
        ];

    public async Task<ActionResult> ExecuteAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action
    )
    {
        IReadOnlyList<string> chosen = action.GetStringList("controls");
        string? unknown = chosen.FirstOrDefault(name => !ControlNames.Contains(name));
        if (unknown is not null)
            return ModerationStep.Invalid(
                ActionType,
                $"'{unknown}' is not a room setting. Choose from {string.Join(", ", ControlNames)}"
            );

        List<LockdownControl> controls =
        [
            .. chosen.Select(name => Enum.Parse<LockdownControl>(name)).Distinct(),
        ];
        Result<LockdownWindowStatus> started = await room.StartLockdownAsync(
            ctx.BroadcasterId,
            action.GetString("reason") ?? string.Empty,
            controls,
            ctx.CancellationToken
        );
        if (started.IsFailure)
            return ModerationStep.Failed(ActionType, started);

        double left = (started.Value.ExpiresAt - time.GetUtcNow()).TotalMinutes;
        int minutes = (int)Math.Max(0, Math.Ceiling(left));
        ctx.Variables[MinutesVariable] = minutes.ToString(CultureInfo.InvariantCulture);
        return Report(started.Value, controls, minutes);
    }

    private ActionResult Report(
        LockdownWindowStatus window,
        List<LockdownControl> controls,
        int minutes
    )
    {
        // A setting that was tight already is not in Engaged either, so only a refused one counts as missed.
        List<LockdownControl> missed = [.. controls.Where(window.ApplyFailed.Contains)];
        string missedNames = LockdownStepWords.NamesOf(missed);
        if (missed.Count == controls.Count)
            return ActionResult.Failure(
                $"{ActionType}: Twitch took none of the chosen settings ({missedNames}), so chat is still open. "
                    + $"Alerts and other stream output stay quiet for {minutes} minutes, or until you end the lockdown",
                "LOCKDOWN_NOT_APPLIED"
            );

        return ActionResult.Success(
            missed.Count switch
            {
                0 => $"lockdown is on for {minutes} minutes",
                _ => $"lockdown is on for {minutes} minutes, without {missedNames}",
            }
        );
    }
}
