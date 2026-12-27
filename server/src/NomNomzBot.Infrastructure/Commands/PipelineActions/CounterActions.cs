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
using NomNomzBot.Application.Commands.Services;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Domain.Platform.Interfaces;

namespace NomNomzBot.Infrastructure.Commands.PipelineActions;

/// <summary>
/// The channel that holds the counters of a run: the streamer's main channel, where <c>{count.&lt;key&gt;}</c>
/// reads them, also when the run started in Kick or YouTube chat.
/// </summary>
internal static class CounterChannel
{
    internal static Guid Of(IChannelRegistry channels, PipelineExecutionContext ctx) =>
        channels.Get(ctx.BroadcasterId)?.ConfigBroadcasterId ?? ctx.BroadcasterId;
}

/// <summary>
/// Pipeline action <c>set_counter</c> (commands-pipelines.md, G.4): upserts a per-channel named counter
/// to an absolute value. Params: <c>key</c> (slug), <c>value</c> (whole number). The value lands in
/// <c>{count.&lt;key&gt;}</c> for the rest of the run.
/// </summary>
public sealed class SetCounterAction(INamedCounterService counters, IChannelRegistry channels)
    : ICommandAction
{
    public string ActionType => "set_counter";

    public LocalizedText Category => new("pipeline.category.counters");

    public LocalizedText Description => new("pipeline.set_counter.description");
    public IReadOnlyList<PipelineActionFieldDescriptor> Fields =>
        [
            new(
                "key",
                PipelineActionFieldKind.CounterKey,
                Required: true,
                Description: new("pipeline.set_counter.key.help")
            ),
            new(
                "value",
                PipelineActionFieldKind.Number,
                Required: true,
                Description: new("pipeline.set_counter.value.help")
            ),
        ];

    public async Task<ActionResult> ExecuteAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action
    )
    {
        string? key = action.GetString("key");
        if (string.IsNullOrWhiteSpace(key))
            return ActionResult.Failure("set_counter requires a 'key'.");
        if (
            !long.TryParse(
                action.GetString("value"),
                NumberStyles.Integer,
                CultureInfo.InvariantCulture,
                out long value
            )
        )
            return ActionResult.Failure("set_counter 'value' must be a whole number.");

        Result set = await counters.SetAsync(
            CounterChannel.Of(channels, ctx),
            key,
            value,
            ctx.CancellationToken
        );
        if (set.IsFailure)
            return ActionResult.Failure(set.ErrorMessage ?? "set_counter failed.");

        string rendered = value.ToString(CultureInfo.InvariantCulture);
        ctx.Variables[$"count.{key.Trim().ToLowerInvariant()}"] = rendered;
        return ActionResult.Success(rendered);
    }
}

/// <summary>
/// Pipeline action <c>adjust_counter</c> (commands-pipelines.md, G.4): atomic increment of a per-channel
/// named counter (unset starts at the delta). Params: <c>key</c>, <c>delta</c> (default 1). The new
/// value lands in <c>{count.&lt;key&gt;}</c> for the rest of the run.
/// </summary>
public sealed class AdjustCounterAction(INamedCounterService counters, IChannelRegistry channels)
    : ICommandAction
{
    public string ActionType => "adjust_counter";

    public LocalizedText Category => new("pipeline.category.counters");

    public LocalizedText Description => new("pipeline.adjust_counter.description");
    public IReadOnlyList<PipelineActionFieldDescriptor> Fields =>
        [
            new(
                "key",
                PipelineActionFieldKind.CounterKey,
                Required: true,
                Description: new("pipeline.adjust_counter.key.help")
            ),
            new(
                "delta",
                PipelineActionFieldKind.Number,
                Description: new("pipeline.adjust_counter.delta.help")
            ),
        ];

    public async Task<ActionResult> ExecuteAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action
    )
    {
        string? key = action.GetString("key");
        if (string.IsNullOrWhiteSpace(key))
            return ActionResult.Failure("adjust_counter requires a 'key'.");

        string? rawDelta = action.GetString("delta");
        long delta = 1;
        if (
            !string.IsNullOrWhiteSpace(rawDelta)
            && !long.TryParse(
                rawDelta,
                NumberStyles.Integer,
                CultureInfo.InvariantCulture,
                out delta
            )
        )
            return ActionResult.Failure("adjust_counter 'delta' must be a whole number.");

        Result<long> adjusted = await counters.AdjustAsync(
            CounterChannel.Of(channels, ctx),
            key,
            delta,
            ctx.CancellationToken
        );
        if (adjusted.IsFailure)
            return ActionResult.Failure(adjusted.ErrorMessage ?? "adjust_counter failed.");

        string rendered = adjusted.Value.ToString(CultureInfo.InvariantCulture);
        ctx.Variables[$"count.{key.Trim().ToLowerInvariant()}"] = rendered;
        return ActionResult.Success(rendered);
    }
}
