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

using Microsoft.Extensions.Logging;
using NomNomzBot.Application.Abstractions.Localization;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Raids;

namespace NomNomzBot.Infrastructure.Stream.PipelineActions;

/// <summary>
/// Waits for whatever time remains until the Twitch raid started by a prior <c>start_raid</c> step
/// actually auto-fires (that step stamps <c>raid.fires_at_utc_ticks</c> into
/// <see cref="PipelineExecutionContext.Variables"/> the instant the raid call returns).
///
/// This exists because a chain of fixed <c>wait</c> steps only adds up correctly if nothing between
/// <c>start_raid</c> and here ever runs slow — an OBS scene switch or a chat send that takes an extra
/// second silently pushes the whole countdown late relative to Twitch's own 90s server-side timer. This
/// step re-anchors to the ACTUAL deadline instead of trusting the accumulated total, absorbing whatever
/// drift built up in between (matches the legacy bot's own <c>twitchFireAt</c> wall-clock wait).
///
/// A no-op (immediate success) when no prior <c>start_raid</c> ran in this execution, or when the
/// deadline has already passed. A failure only when the raid of this run was cancelled, before or during the
/// wait: nobody left, so the steps after it must not run.
/// Capped at <see cref="StartRaidAction.TwitchRaidWindowSeconds"/> so a corrupt/stale variable can never
/// hang the pipeline.
///
/// Usage example:
///   { "type": "wait_until_raid_fires" }
/// </summary>
public sealed class WaitUntilRaidFiresAction : ICommandAction
{
    public string ActionType => "wait_until_raid_fires";

    public LocalizedText Category => new("pipeline.category.stream");

    public LocalizedText Description => new("pipeline.wait_until_raid_fires.description");

    public IReadOnlyList<PipelineActionFieldDescriptor> Fields => [];

    private readonly ILogger<WaitUntilRaidFiresAction> _logger;
    private readonly IOutgoingRaidStreamGate _raidGate;

    public WaitUntilRaidFiresAction(
        ILogger<WaitUntilRaidFiresAction> logger,
        IOutgoingRaidStreamGate raidGate
    )
    {
        _logger = logger;
        _raidGate = raidGate;
    }

    public async Task<ActionResult> ExecuteAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action
    )
    {
        ActionResult? cancelled = RaidOfThisRun.FailIfCancelled(_raidGate, ctx);
        if (cancelled is not null)
            return cancelled;

        // Info level, deliberately — the flat chat-command path (!raid) never persists per-step
        // timing anywhere (confirmed 2026-09-02: PipelineExecutions stays empty for it), so this is
        // the ONLY record of whether this step actually engaged and by how much. Two prior
        // recalibrations of TwitchRaidWindowSeconds (90->103->116) each landed with zero visibly
        // measurable evidence either way — never again without a timestamped log line.
        TimeSpan? wait = ComputeWait(ctx.Variables, DateTime.UtcNow);

        if (wait is null)
        {
            _logger.LogInformation(
                "wait_until_raid_fires: no raid.fires_at_utc_ticks recorded in this execution — no-op"
            );
            return ActionResult.Success(
                "no start_raid deadline recorded in this run — nothing to wait for"
            );
        }

        if (wait.Value <= TimeSpan.Zero)
        {
            _logger.LogInformation(
                "wait_until_raid_fires: deadline already passed at execution time — no-op"
            );
            return ActionResult.Success("raid deadline already passed — nothing left to wait for");
        }

        _logger.LogInformation(
            "wait_until_raid_fires: waiting {WaitSeconds}s to reach the recorded deadline",
            wait.Value.TotalSeconds
        );
        cancelled = await RaidOfThisRun.WaitAsync(_raidGate, ctx, wait.Value);
        if (cancelled is not null)
            return cancelled;

        _logger.LogInformation("wait_until_raid_fires: done waiting, deadline reached");
        return ActionResult.Success("waited out the remaining time to the raid's auto-fire");
    }

    /// <summary>
    /// Pure clock math, split out so the capping/negative/missing-variable behavior is directly
    /// testable without a unit test having to actually sleep through a bogus far-future deadline.
    /// <c>null</c> means "no deadline recorded" (missing/unparsable variable); otherwise the exact
    /// duration to wait, clamped to <see cref="StartRaidAction.MaxRaidWindowSeconds"/> — the ceiling
    /// on the tunable <c>raid_window_seconds</c> parameter itself, so a legitimately large tuned
    /// value is never clamped by a safety cap meant only to catch a corrupt/stale variable — and
    /// never negative.
    /// </summary>
    internal static TimeSpan? ComputeWait(
        IReadOnlyDictionary<string, string> variables,
        DateTime utcNow
    )
    {
        if (
            !variables.TryGetValue("raid.fires_at_utc_ticks", out string? rawTicks)
            || !long.TryParse(rawTicks, out long ticks)
        )
            return null;

        DateTime firesAt = new(ticks, DateTimeKind.Utc);
        TimeSpan remaining = firesAt - utcNow;

        if (remaining <= TimeSpan.Zero)
            return TimeSpan.Zero;

        TimeSpan cap = TimeSpan.FromSeconds(StartRaidAction.MaxRaidWindowSeconds);
        return remaining > cap ? cap : remaining;
    }
}
