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
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Chat.Services;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Raids;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Domain.Stream.Events;
using NomNomzBot.Infrastructure.Identity;

namespace NomNomzBot.Infrastructure.Stream.PipelineActions;

/// <summary>
/// Pipeline action that starts a Twitch raid via Helix POST /raids on the broadcaster's token
/// (<c>channel:manage:raids</c>).
///
/// Parameters:
///   target        — Twitch login/channel name **or numeric user id** to raid (required; a leading @ is
///                   tolerated — resolved both from a raw literal and from a "{variable}" substitution like
///                   shoutout, e.g. "{args.1}" seeded from "!raid @someone"). A login is resolved to its id
///                   via Helix Get Users.
///   delay_seconds — Optional wait AFTER the raid has fired, clamped to 0–90 (a hype-building beat before the
///                   next pipeline step — e.g. a shoutout/announcement — runs). Honored as an INTERNAL wait
///                   under the pipeline's cancellation token, not via the engine's wait step, so one block
///                   carries the whole "raid, pause, announce" beat without a separate wait action. The raid
///                   call itself is never delayed — it fires as soon as the target resolves and is confirmed
///                   live, so the raid is real by the time any chained shoutout/announcement step runs.
///                   When the raid is cancelled during the wait, the step fails at once, so the steps after
///                   it (a "raid live" message, a stream stop) do not run.
///
/// Typed failures: missing/unknown target, a failed (as opposed to empty) Twitch lookup, a target that isn't
/// currently live, missing scope (routed into the progressive re-grant flow — the scope pre-check that
/// produces this failure already raises <c>TwitchHelixReauthRequiredEvent</c>, so a dashboard re-grant
/// prompt follows automatically), and any other Helix refusal. An "already raiding" conflict (Twitch 409 —
/// the broadcaster already has a raid in flight) is tolerated as success rather than failing the step, since
/// the desired end state (a raid to a target is under way) already holds.
///
/// On a successfully started (or already-in-flight) raid, publishes <see cref="RaidSentEvent"/> so overlay
/// alerts, Discord notifications and the event journal see a chat-initiated raid the same as an EventSub one.
///
/// Usage example:
///   { "type": "start_raid", "target": "{args.1}", "delay_seconds": 10 }
/// </summary>
public sealed class StartRaidAction : ICommandAction
{
    private const int MaxDelaySeconds = 90;

    /// <summary>Bounds for the tunable <c>raid_window_seconds</c> parameter — shared with
    /// <see cref="WaitUntilRaidFiresAction"/>'s safety cap so a legitimately large tuned value is
    /// never clamped by a ceiling meant only to catch a corrupt/stale run.</summary>
    internal const int MaxRaidWindowSeconds = 300;
    internal const int MinRaidWindowSeconds = 30;

    /// <summary>Default Twitch server-side raid window — the raid auto-fires this many seconds
    /// after <c>POST /raids</c> returns, and there is no API to commit it earlier or query the
    /// real value. Three live recalibrations on 2026-09-02 (90 -> 103 -> 116), each confirmed still
    /// too short by the SAME reported margin, established this can't be nailed down by guessing
    /// from the code side — it needs to be tunable by the person who can actually watch a raid
    /// complete, without a code-commit-CI-deploy cycle each time. The <c>raid_window_seconds</c>
    /// action parameter (see <see cref="Fields"/>) now carries the effective value; this constant
    /// is only the seeded default and the safety ceiling <see cref="WaitUntilRaidFiresAction"/>
    /// clamps to when a run somehow carries no override.</summary>
    internal const int TwitchRaidWindowSeconds = 116;

    private readonly ITwitchRaidsApi _raids;
    private readonly ITwitchUsersApi _users;
    private readonly ITwitchStreamsApi _streams;
    private readonly IEventBus _eventBus;
    private readonly ILogger<StartRaidAction> _logger;
    private readonly IMentionTargetResolver _mentionTargets;
    private readonly IOutgoingRaidStreamGate _raidGate;
    private readonly IApplicationDbContext _db;

    internal const string NoTwitchAccountText =
        "A raid needs a Twitch account, and I don't know one for this person.";

    public string ActionType => "start_raid";

    public IReadOnlyList<string> OutputVariables => ["raid.fires_at_utc_ticks"];

    public LocalizedText Category => new("pipeline.category.stream");

    public LocalizedText Description => new("pipeline.start_raid.description");

    public IReadOnlyList<PipelineActionFieldDescriptor> Fields =>
        [
            new(
                "target",
                PipelineActionFieldKind.TwitchUser,
                Required: true,
                Description: new("pipeline.start_raid.target.help")
            ),
            new(
                "delay_seconds",
                PipelineActionFieldKind.Number,
                Description: new("pipeline.start_raid.delay_seconds.help")
            ),
            new(
                "raid_window_seconds",
                PipelineActionFieldKind.Number,
                Description: new("pipeline.start_raid.raid_window_seconds.help")
            ),
        ];

    public StartRaidAction(
        ITwitchRaidsApi raids,
        ITwitchUsersApi users,
        ITwitchStreamsApi streams,
        IEventBus eventBus,
        ILogger<StartRaidAction> logger,
        IMentionTargetResolver mentionTargets,
        IOutgoingRaidStreamGate raidGate,
        IApplicationDbContext db
    )
    {
        _db = db;
        _raidGate = raidGate;
        _mentionTargets = mentionTargets;
        _raids = raids;
        _users = users;
        _streams = streams;
        _eventBus = eventBus;
        _logger = logger;
    }

    public async Task<ActionResult> ExecuteAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action
    )
    {
        string? rawTarget = action.GetString("target") ?? string.Empty;

        // Resolve {variable} references inside the target param (same convention as shoutout's user_id) —
        // e.g. "{args.1}" seeded from "!raid @someone" carries the "@" straight through into the variable.
        if (rawTarget.StartsWith('{') && rawTarget.EndsWith('}'))
        {
            string key = rawTarget[1..^1];
            ctx.Variables.TryGetValue(key, out rawTarget!);
        }

        // A raid cannot be taken back, so a Kick or YouTube person is only raided on their known Twitch account.
        if (!string.IsNullOrWhiteSpace(rawTarget))
        {
            rawTarget = await _db.TwitchAccountOfFieldAsync(
                ctx,
                action.GetString("target") ?? string.Empty,
                rawTarget,
                trustUnknownName: true
            );
            if (rawTarget is null)
            {
                ctx.FailureReply = NoTwitchAccountText;
                return ActionResult.Failure(NoTwitchAccountText);
            }
        }

        rawTarget = await _mentionTargets.ResolveLoginAsync(rawTarget, ctx.CancellationToken);
        if (string.IsNullOrWhiteSpace(rawTarget))
            return ActionResult.Failure("start_raid action requires a non-empty 'target'");

        // A raid command names a channel; Helix wants the numeric id — resolve a login. A failed lookup
        // (Helix/transport error) is a different problem than a lookup that succeeded but found nobody —
        // the former needs the caller to retry/investigate Twitch, the latter needs a different target name.
        string targetId = rawTarget;
        string targetDisplayName = rawTarget;
        if (!targetId.All(char.IsAsciiDigit))
        {
            Result<IReadOnlyList<TwitchUser>> lookup = await _users.GetUsersByLoginsAsync(
                [targetId.ToLowerInvariant()],
                ctx.CancellationToken
            );
            if (lookup.IsFailure)
                return ActionResult.Failure(
                    $"start_raid could not look up '{rawTarget}' on Twitch: {lookup.ErrorMessage}"
                );

            TwitchUser? resolved = lookup.Value.FirstOrDefault();
            if (resolved is null)
                return ActionResult.Failure(
                    $"start_raid target '{rawTarget}' was not found on Twitch"
                );
            targetId = resolved.Id;
            targetDisplayName = resolved.DisplayName;
        }

        // A live pre-check: raiding an offline channel is a wasted raid (Twitch drops viewers onto an
        // offline channel page with nothing to watch). Best-effort — a failed live check never blocks the
        // raid outright, only a confirmed-offline target does.
        Result<TwitchPage<TwitchStream>> liveCheck = await _streams.GetStreamsAsync(
            new(UserIds: [targetId]),
            new(PageSize: 1),
            ctx.CancellationToken
        );
        if (liveCheck is { IsSuccess: true, Value.Items.Count: 0 })
            return ActionResult.Failure(
                $"start_raid target '{rawTarget}' is not currently live — raid not started"
            );

        // The raid fires immediately once the target is resolved and confirmed live — never delayed. A
        // chained shoutout/announcement step must see a real, already-started raid, not a still-pending one.
        Result<TwitchRaid> raid = await _raids.StartRaidAsync(
            ctx.BroadcasterId,
            targetId,
            ctx.CancellationToken
        );

        // "Already raiding" (Twitch 409 — a raid to this or another target is already in flight) is not a
        // failure: the desired end state — a raid under way — already holds, so the step tolerates it.
        bool alreadyRaiding = raid is { IsFailure: true, ErrorCode: TwitchErrorCodes.Conflict };

        if (raid.IsFailure && !alreadyRaiding)
        {
            if (raid.ErrorCode == TwitchErrorCodes.MissingScope)
            {
                // The scope pre-check inside TwitchRaidsApi already raised TwitchHelixReauthRequiredEvent
                // (Reason = missing_scope), which the identity module turns into a recorded gap + a dashboard
                // re-grant prompt — this step must not report a bare, unactionable Twitch error string.
                _logger.LogInformation(
                    "start_raid to {TargetId} needs a re-grant of channel:manage:raids",
                    targetId
                );
                return ActionResult.Failure(
                    "start_raid needs the raid permission re-granted — check the dashboard's connection status to re-authorize"
                );
            }

            return ActionResult.Failure(
                raid.ErrorMessage ?? $"Twitch raid API failed for {rawTarget}"
            );
        }

        // Recorded here and not only by the event below: the event returns after its slowest handler, and a
        // cancel in that time must still find the raid of this run.
        RaidOfThisRun.Remember(
            ctx,
            _raidGate.RaidStarted(ctx.BroadcasterId, new(targetId, targetDisplayName))
        );

        await _eventBus.PublishAsync(
            new RaidSentEvent
            {
                BroadcasterId = ctx.BroadcasterId,
                ToUserId = targetId,
                ToDisplayName = targetDisplayName,
            },
            ctx.CancellationToken
        );

        // Twitch's server-side raid timer starts THIS instant and cannot be committed early or
        // queried — it auto-fires after `raid_window_seconds` (tunable per-channel; see the
        // TwitchRaidWindowSeconds doc comment for why this is a parameter and not a constant).
        // Recording the deadline here lets a later `wait_until_raid_fires` step correct for any
        // drift accumulated by OBS calls, chat sends, etc. between here and there, instead of the
        // rest of the flow trusting a blind sum of fixed waits to land on time.
        int raidWindowSeconds = Math.Clamp(
            action.GetInt("raid_window_seconds", TwitchRaidWindowSeconds),
            MinRaidWindowSeconds,
            MaxRaidWindowSeconds
        );
        ctx.Variables["raid.fires_at_utc_ticks"] = DateTime
            .UtcNow.AddSeconds(raidWindowSeconds)
            .Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture);

        int delaySeconds = Math.Clamp(action.GetInt("delay_seconds"), 0, MaxDelaySeconds);
        if (delaySeconds > 0)
        {
            _logger.LogDebug(
                "start_raid to {TargetId} fired — waiting {Delay}s before the next step",
                targetId,
                delaySeconds
            );
            ActionResult? cancelled = await RaidOfThisRun.WaitAsync(
                _raidGate,
                ctx,
                TimeSpan.FromSeconds(delaySeconds)
            );
            if (cancelled is not null)
                return cancelled;
        }

        return ActionResult.Success(
            alreadyRaiding switch
            {
                true => $"raid already in progress to {rawTarget} — tolerated",
                false => $"raid started to {rawTarget}",
            }
        );
    }
}
