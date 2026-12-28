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

using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Engagement.Dtos;
using NomNomzBot.Application.Engagement.Services;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Commands.PipelineActions;

namespace NomNomzBot.Infrastructure.Engagement.PipelineActions;

/// <summary>
/// Pipeline action <c>switch_greetings</c>: switches one kind of greeting on or off and keeps the other settings.
/// Usage example: { "type": "switch_greetings", "greeting": "first_time", "state": "off" }
/// </summary>
public sealed class SwitchGreetingsAction(IChannelRegistry channels, IEngagementService engagement)
    : SwitchActionBase(channels)
{
    private const string FirstTime = "first_time";
    private const string Returning = "returning";
    private const string WatchStreak = "watch_streak";

    public override string ActionType => "switch_greetings";
    protected override string Noun => "greeting";
    protected override string TargetField => "greeting";
    protected override PipelineActionFieldKind TargetKind => PipelineActionFieldKind.Enum;
    protected override IReadOnlyList<string> TargetOptions => [FirstTime, Returning, WatchStreak];

    protected override async Task<Result<SwitchReading>> ReadAsync(
        Guid channel,
        string target,
        CancellationToken ct
    )
    {
        Result<EngagementConfigDto> config = await engagement.GetConfigAsync(channel, ct);
        if (config.IsFailure)
            return config.ToTyped<SwitchReading>();

        return target switch
        {
            FirstTime => Found("first message", config.Value.FirstTimeChatterEnabled),
            Returning => Found("returning viewer", config.Value.ReturningChatterEnabled),
            WatchStreak => Found("watch streak", config.Value.WatchStreakEnabled),
            _ => Missing(),
        };
    }

    // A save replaces every setting, so the ones that stay go along.
    protected override async Task<Result> WriteAsync(
        Guid channel,
        string target,
        bool on,
        CancellationToken ct
    )
    {
        Result<EngagementConfigDto> config = await engagement.GetConfigAsync(channel, ct);
        if (config.IsFailure)
            return config;

        EngagementConfigDto now = config.Value;
        return await engagement.UpdateConfigAsync(
            channel,
            new(
                target == FirstTime ? on : now.FirstTimeChatterEnabled,
                target == Returning ? on : now.ReturningChatterEnabled,
                target == WatchStreak ? on : now.WatchStreakEnabled,
                now.StreakMilestones,
                now.GreetCooldownSeconds
            ),
            ct
        );
    }

    private static Result<SwitchReading> Found(string name, bool isOn) =>
        Result.Success(new SwitchReading(name, isOn));
}
