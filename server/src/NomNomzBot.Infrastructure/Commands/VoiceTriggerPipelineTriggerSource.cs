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
using Microsoft.Extensions.Logging;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Domain.Commands.Events;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Platform.Eventing;

namespace NomNomzBot.Infrastructure.Commands;

/// <summary>
/// Fires the streamer's bound response or pipeline when a voice trigger fires (trigger kind
/// <c>voice.trigger_fired</c>). Exposes <c>{voice.word}</c>, <c>{voice.count}</c> and <c>{voice.sticker}</c>.
/// The overlay sticker widget keeps its own handler (<c>VoiceTriggerWidgetEventHandler</c>).
/// </summary>
public sealed class VoiceTriggerPipelineTriggerSource
    : TwitchAlertHandlerBase<VoiceTriggerFiredEvent>,
        IEventHandler<VoiceTriggerFiredEvent>
{
    protected override string EventTypeKey => "voice.trigger_fired";

    public VoiceTriggerPipelineTriggerSource(
        IServiceScopeFactory s,
        IPipelineEngine p,
        ILogger<VoiceTriggerPipelineTriggerSource> l
    )
        : base(s, p, l) { }

    protected override string? GetUserId(VoiceTriggerFiredEvent e) => null;

    protected override string? GetUserDisplayName(VoiceTriggerFiredEvent e) => null;

    protected override Dictionary<string, string> BuildVariables(VoiceTriggerFiredEvent e) =>
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["voice.word"] = e.Word,
            ["voice.count"] = e.NewCount.ToString(),
            ["voice.sticker"] = e.StickerImageUrl ?? string.Empty,
        };

    protected override VoiceTriggerFiredEvent SampleEvent(DateTimeOffset now) =>
        new()
        {
            VoiceTriggerId = Guid.Parse("00000000-0000-0000-0000-0000000a0003"),
            Word = "hello",
            NewCount = 3,
        };

    public Task HandleAsync(VoiceTriggerFiredEvent @event, CancellationToken ct = default) =>
        HandleCoreAsync(@event, ct);
}
