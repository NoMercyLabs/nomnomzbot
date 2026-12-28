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

using Microsoft.Extensions.DependencyInjection;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Commands.Dtos;
using NomNomzBot.Application.Commands.Services;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Platform.Dtos;
using NomNomzBot.Application.Platform.Services;
using NomNomzBot.Domain.Platform;
using NomNomzBot.Domain.Platform.Interfaces;

namespace NomNomzBot.Infrastructure.Commands.PipelineActions;

/// <summary>
/// Pipeline action <c>switch_timer</c>: switches one timer on or off.
/// Usage example: { "type": "switch_timer", "timer": "&lt;timer id&gt;", "state": "off" }
/// </summary>
public sealed class SwitchTimerAction(IChannelRegistry channels, ITimerManagementService timers)
    : SwitchActionBase(channels)
{
    public override string ActionType => "switch_timer";
    protected override string Noun => "timer";
    protected override string TargetField => "timer";
    protected override PipelineActionFieldKind TargetKind => PipelineActionFieldKind.Timer;

    protected override async Task<Result<SwitchReading>> ReadAsync(
        Guid channel,
        string target,
        CancellationToken ct
    )
    {
        if (!OwnedIdCodec.TryDecode(target, out Guid id))
            return Missing();

        Result<TimerDto> timer = await timers.GetAsync(channel.ToString(), id, ct);
        return timer.IsSuccess switch
        {
            true => Result.Success(new SwitchReading(timer.Value.Name, timer.Value.IsEnabled)),
            false => timer.ToTyped<SwitchReading>(),
        };
    }

    protected override async Task<Result> WriteAsync(
        Guid channel,
        string target,
        bool on,
        CancellationToken ct
    ) =>
        await timers.UpdateAsync(
            channel.ToString(),
            OwnedIdCodec.TryDecode(target, out Guid id) ? id : Guid.Empty,
            new UpdateTimerDto { IsEnabled = on },
            ct
        );
}

/// <summary>
/// Pipeline action <c>switch_command</c>: switches one of the channel's own commands on or off. A command that a
/// timer, reward or trigger still uses cannot be switched off, as on the dashboard.
/// Usage example: { "type": "switch_command", "command": "hug", "state": "toggle" }
/// </summary>
public sealed class SwitchCommandAction(IChannelRegistry channels, ICommandService commands)
    : SwitchActionBase(channels)
{
    public override string ActionType => "switch_command";
    protected override string Noun => "command";
    protected override string TargetField => "command";
    protected override PipelineActionFieldKind TargetKind => PipelineActionFieldKind.CommandName;

    protected override async Task<Result<SwitchReading>> ReadAsync(
        Guid channel,
        string target,
        CancellationToken ct
    )
    {
        Result<CommandDto> command = await commands.GetAsync(channel.ToString(), target, ct);
        return command.IsSuccess switch
        {
            true => Result.Success(new SwitchReading(command.Value.Name, command.Value.IsEnabled)),
            false => command.ToTyped<SwitchReading>(),
        };
    }

    protected override async Task<Result> WriteAsync(
        Guid channel,
        string target,
        bool on,
        CancellationToken ct
    ) =>
        await commands.UpdateAsync(
            channel.ToString(),
            target,
            new UpdateCommandDto { IsEnabled = on },
            ct
        );
}

/// <summary>
/// Pipeline action <c>switch_chat_trigger</c>: switches one chat trigger on or off.
/// Usage example: { "type": "switch_chat_trigger", "trigger": "&lt;trigger id&gt;", "state": "on" }
/// </summary>
public sealed class SwitchChatTriggerAction(IChannelRegistry channels, IChatTriggerService triggers)
    : SwitchActionBase(channels)
{
    public override string ActionType => "switch_chat_trigger";
    protected override string Noun => "chat trigger";
    protected override string TargetField => "trigger";
    protected override PipelineActionFieldKind TargetKind => PipelineActionFieldKind.ChatTrigger;

    protected override async Task<Result<SwitchReading>> ReadAsync(
        Guid channel,
        string target,
        CancellationToken ct
    )
    {
        if (!OwnedIdCodec.TryDecode(target, out Guid id))
            return Missing();

        Result<IReadOnlyList<ChatTriggerDto>> all = await triggers.ListAsync(
            channel.ToString(),
            ct
        );
        if (all.IsFailure)
            return all.ToTyped<SwitchReading>();

        ChatTriggerDto? found = all.Value.FirstOrDefault(trigger => trigger.Id == id);
        if (found is null)
            return Missing();

        return Result.Success(new SwitchReading(found.Pattern, found.IsEnabled));
    }

    protected override async Task<Result> WriteAsync(
        Guid channel,
        string target,
        bool on,
        CancellationToken ct
    ) =>
        await triggers.UpdateAsync(
            channel.ToString(),
            OwnedIdCodec.TryDecode(target, out Guid id) ? id : Guid.Empty,
            new UpdateChatTriggerRequest { IsEnabled = on },
            ct
        );
}

/// <summary>
/// Pipeline action <c>switch_voice_trigger</c>: switches one voice trigger on or off.
/// Usage example: { "type": "switch_voice_trigger", "voice_trigger": "&lt;voice trigger id&gt;", "state": "on" }
/// </summary>
public sealed class SwitchVoiceTriggerAction(
    IChannelRegistry channels,
    IVoiceTriggerService triggers
) : SwitchActionBase(channels)
{
    public override string ActionType => "switch_voice_trigger";
    protected override string Noun => "voice trigger";
    protected override string TargetField => "voice_trigger";
    protected override PipelineActionFieldKind TargetKind => PipelineActionFieldKind.VoiceTrigger;

    protected override async Task<Result<SwitchReading>> ReadAsync(
        Guid channel,
        string target,
        CancellationToken ct
    )
    {
        if (!OwnedIdCodec.TryDecode(target, out Guid id))
            return Missing();

        Result<IReadOnlyList<VoiceTriggerDto>> all = await triggers.ListAsync(
            channel.ToString(),
            ct
        );
        if (all.IsFailure)
            return all.ToTyped<SwitchReading>();

        VoiceTriggerDto? found = all.Value.FirstOrDefault(trigger => trigger.Id == id);
        if (found is null)
            return Missing();

        return Result.Success(new SwitchReading(found.Word, found.IsEnabled));
    }

    protected override async Task<Result> WriteAsync(
        Guid channel,
        string target,
        bool on,
        CancellationToken ct
    ) =>
        await triggers.UpdateAsync(
            channel.ToString(),
            OwnedIdCodec.TryDecode(target, out Guid id) ? id : Guid.Empty,
            new UpdateVoiceTriggerRequest { IsEnabled = on },
            ct
        );
}

/// <summary>
/// Pipeline action <c>switch_builtin</c>: switches one built-in command on or off. A built-in that is always on
/// stays on, and one that something still uses cannot be switched off, as on the dashboard.
/// Usage example: { "type": "switch_builtin", "builtin": "sr", "state": "off" }
/// </summary>
public sealed class SwitchBuiltinAction(IChannelRegistry channels, IServiceProvider services)
    : SwitchActionBase(channels)
{
    // Found when the step runs: the built-ins themselves are made from every ICommandAction, this one included.
    private IBuiltinCommandService Builtins =>
        services.GetRequiredService<IBuiltinCommandService>();

    public override string ActionType => "switch_builtin";
    protected override string Noun => "built-in command";
    protected override string TargetField => "builtin";
    protected override PipelineActionFieldKind TargetKind => PipelineActionFieldKind.BuiltinCommand;

    protected override async Task<Result<SwitchReading>> ReadAsync(
        Guid channel,
        string target,
        CancellationToken ct
    )
    {
        Result<BuiltinCommandDto> builtin = await Builtins.GetAsync(channel.ToString(), target, ct);
        return builtin.IsSuccess switch
        {
            true => Result.Success(new SwitchReading(builtin.Value.Name, builtin.Value.IsEnabled)),
            false => builtin.ToTyped<SwitchReading>(),
        };
    }

    protected override Task<Result> WriteAsync(
        Guid channel,
        string target,
        bool on,
        CancellationToken ct
    ) => Builtins.SetEnabledAsync(channel.ToString(), target, on, ct);
}

/// <summary>
/// Pipeline action <c>switch_feature</c>: switches one optional part of the bot (an emote set, link previews,
/// custom code) on or off. A part the plan of the channel does not hold cannot be switched on.
/// Usage example: { "type": "switch_feature", "feature": "use_link_preview", "state": "on" }
/// </summary>
public sealed class SwitchFeatureAction(IChannelRegistry channels, IFeatureService features)
    : SwitchActionBase(channels)
{
    public override string ActionType => "switch_feature";
    protected override string Noun => "feature";
    protected override string TargetField => "feature";
    protected override PipelineActionFieldKind TargetKind => PipelineActionFieldKind.Feature;

    protected override async Task<Result<SwitchReading>> ReadAsync(
        Guid channel,
        string target,
        CancellationToken ct
    )
    {
        Result<List<FeatureStatusDto>> all = await features.GetFeaturesAsync(
            channel.ToString(),
            ct
        );
        if (all.IsFailure)
            return all.ToTyped<SwitchReading>();

        FeatureStatusDto? found = all.Value.Find(feature => feature.FeatureKey == target);
        if (found is null)
            return Missing();

        return Result.Success(new SwitchReading(found.Label, found.IsEnabled));
    }

    protected override async Task<Result> WriteAsync(
        Guid channel,
        string target,
        bool on,
        CancellationToken ct
    ) => await features.SetFeatureAsync(channel.ToString(), target, on, ct);
}
