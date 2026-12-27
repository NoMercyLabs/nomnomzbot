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

using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Domain.Chat.Events;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Moderation.Events;
using NomNomzBot.Domain.Platform.Interfaces;

namespace NomNomzBot.Infrastructure.Moderation.EventHandlers;

/// <summary>
/// Feed the J.4/J.5 projections (moderation.md §3.8) from the moderation facts the bus already carries —
/// EventSub-translated, so EVERY Twitch-side action counts, not only bot-issued ones. Heat deltas per §3.8:
/// ban +40, timeout +15, AutoMod +5; warns shape the rollup only. (The filter-hit and validated-report
/// deltas wire in the same way once their events exist.)
/// An action the bot took on its own carries no moderator name, so the history reads it as automatic.
/// </summary>
public sealed class UserBannedProjectionHandler(
    IModerationProjectionService projections,
    IBotModerationMarks marks
) : IEventHandler<UserBannedEvent>
{
    public Task HandleAsync(UserBannedEvent @event, CancellationToken ct = default) =>
        projections.ApplyActionAsync(
            @event.BroadcasterId,
            @event.TargetUserId,
            "ban",
            @event.OccurredAt.UtcDateTime,
            @event.ModeratorUserId,
            marks.PersonName(
                @event.Provider,
                @event.TargetUserId,
                BotModerationActions.Ban,
                @event.ModeratorDisplayName
            ),
            @event.Reason,
            subjectProvider: @event.Provider,
            ct: ct
        );
}

/// <summary>The timeout leg (+15 heat).</summary>
public sealed class UserTimedOutProjectionHandler(
    IModerationProjectionService projections,
    IBotModerationMarks marks
) : IEventHandler<UserTimedOutEvent>
{
    public Task HandleAsync(UserTimedOutEvent @event, CancellationToken ct = default) =>
        projections.ApplyActionAsync(
            @event.BroadcasterId,
            @event.TargetUserId,
            "timeout",
            @event.OccurredAt.UtcDateTime,
            @event.ModeratorUserId,
            marks.PersonName(
                @event.Provider,
                @event.TargetUserId,
                BotModerationActions.Timeout,
                @event.ModeratorDisplayName
            ),
            @event.Reason,
            @event.DurationSeconds,
            @event.Provider,
            ct
        );
}

/// <summary>The unban leg — rollup bookkeeping only (LastAction), no heat.</summary>
public sealed class UserUnbannedProjectionHandler(
    IModerationProjectionService projections,
    IBotModerationMarks marks
) : IEventHandler<UserUnbannedEvent>
{
    public Task HandleAsync(UserUnbannedEvent @event, CancellationToken ct = default) =>
        projections.ApplyActionAsync(
            @event.BroadcasterId,
            @event.TargetUserId,
            "unban",
            @event.OccurredAt.UtcDateTime,
            @event.ModeratorUserId,
            marks.PersonName(
                AuthEnums.Platform.Twitch,
                @event.TargetUserId,
                BotModerationActions.Unban,
                @event.ModeratorDisplayName
            ),
            ct: ct
        );
}

/// <summary>The warn leg — counts in the rollup, no heat delta (§3.8 lists none for warnings).</summary>
public sealed class WarningSentProjectionHandler(
    IModerationProjectionService projections,
    IBotModerationMarks marks
) : IEventHandler<WarningSentEvent>
{
    public Task HandleAsync(WarningSentEvent @event, CancellationToken ct = default) =>
        projections.ApplyActionAsync(
            @event.BroadcasterId,
            @event.UserId,
            "warn",
            @event.OccurredAt.UtcDateTime,
            @event.ModeratorId,
            marks.PersonName(
                AuthEnums.Platform.Twitch,
                @event.UserId,
                BotModerationActions.Warn,
                @event.ModeratorDisplayName
            ),
            @event.Reason,
            ct: ct
        );
}

/// <summary>A deleted line, from any platform. The event names no person.</summary>
public sealed class ChatDeletionProjectionHandler(IModerationProjectionService projections)
    : IEventHandler<ChatMessageDeletedEvent>
{
    public Task HandleAsync(ChatMessageDeletedEvent @event, CancellationToken ct = default) =>
        projections.ApplyDeletionAsync(
            @event.BroadcasterId,
            @event.MessageId,
            @event.OccurredAt.UtcDateTime,
            ct: ct
        );
}

/// <summary>The moderator notice of a deleted line: the one source that names who deleted it on Twitch.</summary>
public sealed class ModeratorDeletionProjectionHandler(
    IModerationProjectionService projections,
    IBotModerationMarks marks
) : IEventHandler<ModerationActionTakenEvent>
{
    private const string DeleteActionType = "delete";

    public Task HandleAsync(ModerationActionTakenEvent @event, CancellationToken ct = default)
    {
        if (@event.ActionType != DeleteActionType || string.IsNullOrEmpty(@event.MessageId))
            return Task.CompletedTask;

        string? name = marks.PersonName(
            AuthEnums.Platform.Twitch,
            @event.MessageId,
            BotModerationActions.Delete,
            @event.ModeratorDisplayName
        );
        return projections.ApplyDeletionAsync(
            @event.BroadcasterId,
            @event.MessageId,
            @event.OccurredAt.UtcDateTime,
            @event.ModeratorId,
            string.IsNullOrEmpty(name) switch
            {
                true => null,
                false => name,
            },
            ct
        );
    }
}

/// <summary>The acknowledge leg — the warned viewer accepted the warning; marks it on the log, no heat, no count.</summary>
public sealed class WarningAcknowledgedProjectionHandler(IModerationProjectionService projections)
    : IEventHandler<WarningAcknowledgedEvent>
{
    public Task HandleAsync(WarningAcknowledgedEvent @event, CancellationToken ct = default) =>
        projections.AcknowledgeWarningAsync(
            @event.BroadcasterId,
            @event.UserId,
            @event.OccurredAt.UtcDateTime,
            ct: ct
        );
}

/// <summary>
/// The AutoMod leg (+5 heat) — a moderator denied a message AutoMod held for this user
/// (<c>automod.message.update</c> with status <c>denied</c>; approved and expired verdicts add no heat).
/// </summary>
public sealed class AutoModDeniedProjectionHandler(IModerationProjectionService projections)
    : IEventHandler<AutoModMessageUpdatedEvent>
{
    private const string DeniedStatus = "denied";

    public Task HandleAsync(AutoModMessageUpdatedEvent @event, CancellationToken ct = default) =>
        string.Equals(@event.Status, DeniedStatus, StringComparison.OrdinalIgnoreCase) switch
        {
            true => projections.ApplyActionAsync(
                @event.BroadcasterId,
                @event.UserId,
                "automod_denied",
                @event.OccurredAt.UtcDateTime,
                @event.ModeratorId,
                @event.ModeratorDisplayName,
                ct: ct
            ),
            false => Task.CompletedTask,
        };
}
