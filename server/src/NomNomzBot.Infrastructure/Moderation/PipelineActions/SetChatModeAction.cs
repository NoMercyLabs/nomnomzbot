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
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Moderation.Services;

namespace NomNomzBot.Infrastructure.Moderation.PipelineActions;

/// <summary>
/// Turns one chat mode on or off: slow, followers-only, subscribers-only or emotes-only. The other modes keep
/// their setting. Twitch only.
/// </summary>
public sealed class SetChatModeAction(IPipelineRoomService room) : ICommandAction
{
    // The ranges Twitch takes in Update Chat Settings.
    private const int MinSlowSeconds = 3;
    private const int MaxSlowSeconds = 120;
    private const int MaxFollowMinutes = 129_600;

    private static readonly string[] Modes = ["slow", "followers", "subscribers", "emotes"];

    public string ActionType => "set_chat_mode";

    public LocalizedText Category => new("pipeline.category.moderation");

    public LocalizedText Description => new("pipeline.set_chat_mode.description");

    public IReadOnlyList<PipelineActionFieldDescriptor> Fields =>
        [
            new(
                "mode",
                PipelineActionFieldKind.Enum,
                Required: true,
                Options: Modes,
                Description: new("pipeline.set_chat_mode.mode.help")
            ),
            new(
                "state",
                PipelineActionFieldKind.Enum,
                Required: true,
                Options: ModerationStep.States,
                Description: new("pipeline.set_chat_mode.state.help")
            ),
            new(
                "slow_seconds",
                PipelineActionFieldKind.Number,
                Templated: true,
                Description: new("pipeline.set_chat_mode.slow_seconds.help")
            ),
            new(
                "follow_minutes",
                PipelineActionFieldKind.Number,
                Templated: true,
                Description: new("pipeline.set_chat_mode.follow_minutes.help")
            ),
        ];

    public async Task<ActionResult> ExecuteAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action
    )
    {
        if (ModerationStep.ReadState(action) is not bool on)
            return ModerationStep.Invalid(ActionType, "choose on or off");

        string? mode = ModerationStep.ReadChoice(action, "mode");
        UpdateChatSettingsRequest? change = ChangeOf(mode, on, action);
        if (change is null)
            return ModerationStep.Invalid(
                ActionType,
                $"choose a chat mode: {string.Join(", ", Modes)}"
            );

        Result changed = await room.SetChatModeAsync(
            ctx.BroadcasterId,
            change,
            ctx.CancellationToken
        );
        return changed.IsSuccess switch
        {
            true => ActionResult.Success($"chat mode {mode} is {(on ? "on" : "off")}"),
            false => ModerationStep.Failed(ActionType, changed),
        };
    }

    // Only the chosen mode is filled in: Twitch leaves every setting that is not sent as it was.
    private static UpdateChatSettingsRequest? ChangeOf(
        string? mode,
        bool on,
        ActionDefinition action
    ) =>
        (mode, on) switch
        {
            ("slow", true) => new(
                SlowMode: true,
                SlowModeWaitTime: Within(
                    action.GetDouble("slow_seconds"),
                    MinSlowSeconds,
                    MaxSlowSeconds
                )
            ),
            ("slow", false) => new(SlowMode: false),
            ("followers", true) => new(
                FollowerMode: true,
                FollowerModeDuration: Within(
                    action.GetDouble("follow_minutes"),
                    0,
                    MaxFollowMinutes
                )
            ),
            ("followers", false) => new(FollowerMode: false),
            ("subscribers", _) => new(SubscriberMode: on),
            ("emotes", _) => new(EmoteMode: on),
            _ => null,
        };

    // Null when no number is given: then Twitch uses its own default.
    private static int? Within(double? number, int min, int max) =>
        number switch
        {
            double given => (int)Math.Clamp(given, min, max),
            null => null,
        };
}
