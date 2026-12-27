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

using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Chat.Services;
using NomNomzBot.Application.Commands.Services;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Security;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Application.Moderation.Dtos;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Domain.Chat.Events;
using NomNomzBot.Domain.Commands.ValueObjects;
using NomNomzBot.Domain.Identity;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Moderation.ChatFilters;
using NomNomzBot.Domain.Moderation.Entities;
using NomNomzBot.Domain.Moderation.Enums;
using NomNomzBot.Domain.Moderation.Events;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Platform;

namespace NomNomzBot.Infrastructure.Moderation.EventHandlers;

/// <summary>
/// Runs the streamer's custom chat filters (moderation.md J.6) against every incoming chat message, on every
/// platform the streamer has, and enforces the first one that matches on a non-exempt sender:
/// <list type="bullet">
///   <item><c>delete</c> — removes the message via Helix.</item>
///   <item><c>timeout</c> — times the sender out for the filter's configured duration.</item>
///   <item><c>escalate</c> — removes the message, then records one offense on the channel's escalation ladder
///   (§3.11) and applies the ladder's decision (warn / timeout / ban); with the ladder off it times the sender
///   out for the filter's configured duration.</item>
///   <item><c>hold</c> — removes the message via Helix and queues it for moderator review.</item>
///   <item><c>flag</c> — leaves the message in chat and queues it for moderator review.</item>
/// </list>
/// A Twitch message is enforced through Helix. A Kick or YouTube message is enforced on its own platform through
/// <see cref="IInboundOriginModerator"/> — never Helix — and the Twitch-keyed steps (the escalation ladder, the
/// AutoMod-style review queue) are skipped for it. The broadcaster and moderators are never filtered, as is any
/// sender at or above a filter's <see cref="ChatFilter.ExemptMinRoleLevel"/>. The bot's own lines never arrive
/// here: every ingest publishes them as <see cref="BotChatLineReceivedEvent"/>.
/// </summary>
public sealed class ChatFilterExecutionHandler(
    IApplicationDbContext db,
    ITwitchModerationApi moderation,
    IInboundOriginModerator originModerator,
    IModerationEscalationService escalation,
    IModerationQueueService queue,
    IUserService users,
    IOutboundSanctionAccessor sanctions,
    IEventBus bus,
    ICommandInvoker invoker,
    ILogger<ChatFilterExecutionHandler> logger,
    IChannelRegistry? channels = null,
    IModerationProjectionService? history = null
) : IEventHandler<ChatMessageReceivedEvent>, IOrderedEventHandler
{
    /// <summary>Runs before every handler that acts on the line, so they can read <c>WasFiltered</c>.</summary>
    public int Order => -100;

    private const string DeletedByFilter = "chat_filter";

    private const string TargetTriggerSource = "chat_filter";
    private const int DefaultTimeoutSeconds = 600;
    private const int QueueCategoryMaxLength = 50;

    // The action names carried by ChatFilterActionFailedEvent (and the ladder's own "warn"/"timeout"/"ban").
    private const string DeleteAction = "delete";
    private const string WarnAction = "warn";
    private const string TimeoutAction = "timeout";
    private const string BanAction = "ban";

    public async Task HandleAsync(
        ChatMessageReceivedEvent @event,
        CancellationToken cancellationToken = default
    )
    {
        // The channel's own saved filters are what authorise every enforcement below; without this the
        // transport refuses the timeout, which is the correct default for anything acting on its own.
        using IDisposable sanction = sanctions.Begin(
            OutboundSanction.ChannelConfiguration("chat_filter")
        );

        // The broadcaster and moderators are never auto-filtered.
        if (@event.IsBroadcaster || @event.IsModerator)
            return;

        Guid broadcasterId = @event.BroadcasterId;
        if (broadcasterId == Guid.Empty || string.IsNullOrEmpty(@event.Message))
            return;

        // The filters are the streamer's, set once; every action below stays in the chat of the message.
        Guid ownerChannelId = await ConfigOwner.ResolveAsync(
            channels,
            db,
            broadcasterId,
            cancellationToken
        );
        List<ChatFilter> filters = await db
            .ChatFilters.Where(filter => filter.BroadcasterId == ownerChannelId && filter.IsEnabled)
            .OrderBy(filter => filter.CreatedAt)
            .ToListAsync(cancellationToken);
        if (filters.Count == 0)
            return;

        int senderLevel = ChatRole
            .Resolve(
                @event.IsBroadcaster,
                @event.IsModerator,
                @event.IsVip,
                @event.IsSubscriber,
                @event.Badges
            )
            .ToLevelValue();

        foreach (ChatFilter filter in filters)
        {
            if (senderLevel >= filter.ExemptMinRoleLevel)
                continue; // this sender outranks the filter's exemption floor
            if (!Matches(filter, @event.Message))
                continue;

            logger.LogInformation(
                "Chat filter '{Filter}' ({Type}/{Action}) matched user {User} in channel {Channel}",
                filter.Name,
                filter.FilterType,
                filter.Action,
                @event.UserLogin,
                broadcasterId
            );

            bool enforced = await EnforceAsync(filter, @event, broadcasterId, cancellationToken);

            // A refused action is reported to the inbox, not counted as an enforcement.
            if (enforced)
            {
                filter.MatchCount++;
                await db.SaveChangesAsync(cancellationToken);
                if (history is not null)
                    await history.ApplyActionAsync(
                        broadcasterId,
                        @event.UserId,
                        ModerationHistoryEntryKinds.FilterHit,
                        @event.OccurredAt.UtcDateTime,
                        reason: $"Chat filter: {filter.Name}",
                        subjectProvider: @event.Provider,
                        ct: cancellationToken
                    );
            }

            await RunTargetAsync(filter, @event, broadcasterId, cancellationToken);
            return; // enforce only the first matching filter
        }
    }

    /// <summary>
    /// The line is gone from chat (S-MOD-ECHO-AFTER-FILTER): mark the event so later handlers skip it, and
    /// publish the deleted-line event so overlays drop the line now, without waiting for a platform echo.
    /// </summary>
    private async Task RetractRemovedLineAsync(
        ChatMessageReceivedEvent @event,
        CancellationToken ct
    )
    {
        @event.WasFiltered = true;
        await bus.PublishAsync(
            new ChatMessageDeletedEvent
            {
                BroadcasterId = @event.BroadcasterId,
                Provider = @event.Provider,
                MessageId = @event.MessageId,
                DeletedByUserId = DeletedByFilter,
                TargetUserId = @event.UserId,
            },
            ct
        );
    }

    /// <summary>
    /// Runs the filter's optional target after its moderation action, with the match variables. A filter with
    /// no target runs nothing. A failed target is logged and never undoes the moderation action.
    /// </summary>
    private async Task RunTargetAsync(
        ChatFilter filter,
        ChatMessageReceivedEvent @event,
        Guid broadcasterId,
        CancellationToken ct
    )
    {
        BindingTarget? target = filter.GetBindingTarget();
        if (target is null)
            return;

        InvocationContext context = new(
            UserId: @event.UserId,
            DisplayName: @event.UserDisplayName,
            Args: @event.Message,
            TriggerSource: TargetTriggerSource,
            Variables: new Dictionary<string, string>
            {
                ["user"] = @event.UserLogin,
                ["message"] = @event.Message,
                ["filter.name"] = filter.Name,
            }
        );

        try
        {
            Result<InvocationOutcome> outcome = await invoker.InvokeAsync(
                broadcasterId,
                target,
                context,
                ct
            );
            if (outcome.IsFailure)
                logger.LogWarning(
                    "Chat filter '{Filter}' could not run its target in channel {Channel}: {Error}",
                    filter.Name,
                    broadcasterId,
                    outcome.ErrorMessage
                );
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(
                ex,
                "Chat filter '{Filter}' target threw in channel {Channel}",
                filter.Name,
                broadcasterId
            );
        }
    }

    /// <summary>Runs the filter's action. Returns false when the platform refused any step of it.</summary>
    private async Task<bool> EnforceAsync(
        ChatFilter filter,
        ChatMessageReceivedEvent @event,
        Guid broadcasterId,
        CancellationToken ct
    )
    {
        string reason = $"Chat filter: {filter.Name}";
        switch (filter.Action)
        {
            case ChatFilterAction.Delete:
                return await DeleteMessageAsync(filter, @event, broadcasterId, ct);

            case ChatFilterAction.Timeout:
                return await TimeoutForFilterAsync(filter, @event, broadcasterId, reason, ct);

            case ChatFilterAction.Escalate:
                return await EscalateAsync(filter, @event, broadcasterId, reason, ct);

            case ChatFilterAction.Hold:
                bool held = await DeleteMessageAsync(filter, @event, broadcasterId, ct);
                await QueueForReviewAsync(filter, @event, broadcasterId, held, ct);
                return held;

            case ChatFilterAction.Flag:
                // Flag only queues for review, and the queue is Twitch-keyed: nothing was done for any other platform.
                if (!IsTwitch(@event))
                {
                    logger.LogWarning(
                        "Chat filter '{Filter}' flags only through the Twitch review queue; the {Provider} message {MessageId} was left alone",
                        filter.Name,
                        @event.Provider,
                        @event.MessageId
                    );
                    return false;
                }
                await QueueForReviewAsync(filter, @event, broadcasterId, removed: false, ct);
                return true;

            default:
                return true;
        }
    }

    /// <summary>
    /// Removes the line, and stops everything after it once it is gone. Every action that deletes comes through
    /// here, so a removed line never runs its command, also when the punishment after it is refused.
    /// </summary>
    private async Task<bool> DeleteMessageAsync(
        ChatFilter filter,
        ChatMessageReceivedEvent @event,
        Guid broadcasterId,
        CancellationToken ct
    )
    {
        bool deleted = await ReportIfRefusedAsync(
            IsTwitch(@event) switch
            {
                true => await moderation.DeleteChatMessageAsync(
                    broadcasterId,
                    @event.MessageId,
                    ct
                ),
                false => ToResult(
                    await originModerator.DeleteMessageAsync(
                        broadcasterId,
                        @event.Provider,
                        @event.MessageId,
                        ct
                    )
                ),
            },
            DeleteAction,
            filter,
            @event,
            broadcasterId,
            ct
        );
        if (deleted)
            await RetractRemovedLineAsync(@event, ct);
        return deleted;
    }

    private static bool IsTwitch(ChatMessageReceivedEvent @event) =>
        @event.Provider == AuthEnums.Platform.Twitch;

    /// <summary>A seam answer that is not Done reads exactly like a refused Helix call.</summary>
    private static Result ToResult(InboundModerationOutcome outcome) =>
        (outcome.Status == InboundModerationStatus.Done) switch
        {
            true => Result.Success(),
            false => Result.Failure(
                outcome.Reason,
                (outcome.Status == InboundModerationStatus.NotSupported) switch
                {
                    true => "PLATFORM_NOT_SUPPORTED",
                    false => "PLATFORM_ACTION_FAILED",
                }
            ),
        };

    private async Task<bool> ReportIfRefusedAsync(
        Result result,
        string action,
        ChatFilter filter,
        ChatMessageReceivedEvent @event,
        Guid broadcasterId,
        CancellationToken ct
    )
    {
        if (result.IsSuccess)
            return true;

        string error = result.ErrorMessage ?? "The platform refused the action.";
        logger.LogWarning(
            "Chat filter '{Filter}' could not {Action} for user {User} in channel {Channel}: {Error}",
            filter.Name,
            action,
            @event.UserLogin,
            broadcasterId,
            error
        );
        await bus.PublishAsync(
            new ChatFilterActionFailedEvent
            {
                BroadcasterId = broadcasterId,
                FilterId = filter.Id,
                FilterName = filter.Name,
                SubjectTwitchUserId = @event.UserId,
                SubjectUsername = @event.UserLogin,
                Action = action,
                Error = error,
            },
            ct
        );
        return false;
    }

    private async Task QueueForReviewAsync(
        ChatFilter filter,
        ChatMessageReceivedEvent @event,
        Guid broadcasterId,
        bool removed,
        CancellationToken ct
    )
    {
        // The review queue resolves held messages through Twitch, so a Kick or YouTube message never joins it.
        if (!IsTwitch(@event))
        {
            logger.LogDebug(
                "Chat filter '{Filter}' did not queue the {Provider} message {MessageId}: the review queue is Twitch-only",
                filter.Name,
                @event.Provider,
                @event.MessageId
            );
            return;
        }

        Result<Guid> queued = await queue.EnqueueHeldMessageAsync(
            broadcasterId,
            @event.MessageId,
            @event.UserId,
            @event.UserLogin,
            @event.Message,
            (filter.Name.Length <= QueueCategoryMaxLength) switch
            {
                true => filter.Name,
                false => filter.Name[..QueueCategoryMaxLength],
            },
            ct,
            ModerationQueueSource.ChatFilter,
            removedFromChat: removed
        );
        if (queued.IsFailure)
            logger.LogWarning(
                "Chat filter '{Filter}' could not queue the message {MessageId} for review: {Error}",
                filter.Name,
                @event.MessageId,
                queued.ErrorMessage
            );
    }

    /// <summary>
    /// The escalate path: the message is always removed first. Then the sender is resolved to their internal
    /// user id, one offense is recorded on the ladder, and the ladder's decision is applied. When the ladder is
    /// off (or cannot answer) the filter's own timeout is applied instead, so an escalate rule always acts.
    /// </summary>
    private async Task<bool> EscalateAsync(
        ChatFilter filter,
        ChatMessageReceivedEvent @event,
        Guid broadcasterId,
        string reason,
        CancellationToken ct
    )
    {
        bool deleted = await DeleteMessageAsync(filter, @event, broadcasterId, ct);

        // The ladder is keyed to Twitch accounts and its warn step is a Twitch action: another platform gets the
        // filter's own timeout through the seam.
        if (!IsTwitch(@event))
            return await TimeoutForFilterAsync(filter, @event, broadcasterId, reason, ct)
                && deleted;

        Result<UserDto> subject = await users.GetOrCreateAsync(
            @event.UserId,
            @event.UserLogin,
            @event.UserDisplayName,
            @event.Provider,
            ct
        );
        if (subject.IsFailure || !Guid.TryParse(subject.Value.Id, out Guid subjectUserId))
        {
            logger.LogWarning(
                "Chat filter escalate could not resolve user {User} to an internal id",
                @event.UserLogin
            );
            return await TimeoutForFilterAsync(filter, @event, broadcasterId, reason, ct)
                && deleted;
        }

        Result<EscalationDecision> decision = await escalation.ResolveAndRecordAsync(
            broadcasterId,
            subjectUserId,
            @event.UserId,
            ct
        );
        if (decision.IsFailure)
        {
            logger.LogDebug(
                "Escalation ladder declined to act for {User}: {Error}; using the filter's own timeout",
                @event.UserLogin,
                decision.ErrorMessage
            );
            return await TimeoutForFilterAsync(filter, @event, broadcasterId, reason, ct)
                && deleted;
        }

        bool applied;
        switch (decision.Value.Action)
        {
            case WarnAction:
                applied = await ReportIfRefusedAsync(
                    await moderation.WarnChatUserAsync(broadcasterId, @event.UserId, reason, ct),
                    WarnAction,
                    filter,
                    @event,
                    broadcasterId,
                    ct
                );
                break;
            case TimeoutAction:
                applied = await ReportIfRefusedAsync(
                    await moderation.TimeoutUserAsync(
                        broadcasterId,
                        @event.UserId,
                        decision.Value.TimeoutSeconds ?? DefaultTimeoutSeconds,
                        reason,
                        ct
                    ),
                    TimeoutAction,
                    filter,
                    @event,
                    broadcasterId,
                    ct
                );
                break;
            case BanAction:
                applied = await ReportIfRefusedAsync(
                    await moderation.BanUnlessProtectedAsync(
                        db,
                        broadcasterId,
                        @event.UserId,
                        reason,
                        ct
                    ),
                    BanAction,
                    filter,
                    @event,
                    broadcasterId,
                    ct
                );
                break;
            default:
                logger.LogWarning(
                    "Escalation ladder returned an unknown action '{Action}'",
                    decision.Value.Action
                );
                applied = true;
                break;
        }

        return applied && deleted;
    }

    private async Task<bool> TimeoutForFilterAsync(
        ChatFilter filter,
        ChatMessageReceivedEvent @event,
        Guid broadcasterId,
        string reason,
        CancellationToken ct
    )
    {
        int seconds = filter.TimeoutSeconds ?? DefaultTimeoutSeconds;
        Result result = IsTwitch(@event) switch
        {
            true => await moderation.TimeoutUserAsync(
                broadcasterId,
                @event.UserId,
                seconds,
                reason,
                ct
            ),
            false => ToResult(
                await originModerator.TimeoutUserAsync(
                    broadcasterId,
                    @event.Provider,
                    @event.UserId,
                    seconds,
                    reason,
                    ct
                )
            ),
        };
        return await ReportIfRefusedAsync(result, TimeoutAction, filter, @event, broadcasterId, ct);
    }

    private static bool Matches(ChatFilter filter, string message) =>
        filter.FilterType switch
        {
            ChatFilterType.Regex => MatchesRegex(filter, message),
            ChatFilterType.Blocklist => MatchesBlocklist(filter, message),
            ChatFilterType.LinkPolicy => LinkPolicy
                .FromStoredJson(filter.LinkPolicyJson)
                .IsTrippedBy(message),
            _ => false,
        };

    private static bool MatchesRegex(ChatFilter filter, string message)
    {
        if (string.IsNullOrEmpty(filter.Pattern))
            return false;
        try
        {
            RegexOptions options = filter.IsCaseSensitive switch
            {
                true => RegexOptions.None,
                false => RegexOptions.IgnoreCase,
            };
            return ChatFilterService.RegexMatchesMessage(filter.Pattern, options, message);
        }
        catch (ArgumentException)
        {
            return false; // a malformed pattern never matches (validated at create time)
        }
        catch (RegexMatchTimeoutException)
        {
            return false;
        }
    }

    private static bool MatchesBlocklist(ChatFilter filter, string message)
    {
        List<string>? terms = DeserializeTerms(filter.TermsJson);
        if (terms is not { Count: > 0 })
            return false;

        StringComparison comparison = filter.IsCaseSensitive switch
        {
            true => StringComparison.Ordinal,
            false => StringComparison.OrdinalIgnoreCase,
        };
        return ChatFilterService.BlocklistMatchesMessage(terms, comparison, message);
    }

    private static List<string>? DeserializeTerms(string? termsJson)
    {
        if (string.IsNullOrEmpty(termsJson))
            return null;
        try
        {
            return JsonSerializer.Deserialize<List<string>>(termsJson);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
