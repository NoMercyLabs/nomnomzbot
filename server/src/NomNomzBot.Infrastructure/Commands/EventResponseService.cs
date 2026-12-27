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

using Microsoft.EntityFrameworkCore;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Abstractions.Templating;
using NomNomzBot.Application.Commands.Dtos;
using NomNomzBot.Application.Commands.Services;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Domain.Commands.Entities;
using NomNomzBot.Domain.Commands.Enums;
using NomNomzBot.Domain.Commands.ValueObjects;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Platform.Events;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Content.Commands;

namespace NomNomzBot.Infrastructure.Commands;

public class EventResponseService : IEventResponseService
{
    private readonly IApplicationDbContext _db;
    private readonly IEventBus _eventBus;
    private readonly ITemplateHelperValidator _templateHelperValidator;

    public EventResponseService(
        IApplicationDbContext db,
        IEventBus eventBus,
        ITemplateHelperValidator templateHelperValidator
    )
    {
        _db = db;
        _eventBus = eventBus;
        _templateHelperValidator = templateHelperValidator;
    }

    public async Task<Result<PagedList<EventResponseListItem>>> ListAsync(
        string broadcasterId,
        PaginationParams pagination,
        CancellationToken cancellationToken = default
    )
    {
        if (!Guid.TryParse(broadcasterId, out Guid broadcaster))
            return Result.Failure<PagedList<EventResponseListItem>>(
                $"Invalid channel ID '{broadcasterId}'.",
                "VALIDATION_FAILED"
            );

        // A GET performs NO writes (S048b): the catalog top-up seed used to run here as a side effect of
        // reading — moved to EventResponseDefaultsSeeder (a real lifecycle point: full-startup ISeeder pass
        // + immediate seed-on-onboarding), so this method only ever reads.
        IQueryable<EventResponse> query = _db.EventResponses.Where(e =>
            e.BroadcasterId == broadcaster
        );
        int total = await query.CountAsync(cancellationToken);

        List<EventResponse> rows = await query
            .OrderBy(e => e.EventType)
            .Skip((pagination.Page - 1) * pagination.PageSize)
            .Take(pagination.PageSize)
            .ToListAsync(cancellationToken);
        Dictionary<string, PlatformEventResponseDefault> defaults = await PlatformDefaultsForAsync(
            rows,
            cancellationToken
        );
        string tone = await PersonalityAsync(broadcaster, cancellationToken);
        List<EventResponseListItem> items =
        [
            .. rows.Select(e =>
            {
                EventResponseDto effective = ToDto(
                    e,
                    defaults.GetValueOrDefault(e.EventType),
                    tone
                );
                return new EventResponseListItem(
                    e.Id,
                    e.EventType,
                    effective.IsEnabled,
                    effective.ResponseType,
                    e.UpdatedAt,
                    effective.FollowsPlatformDefault,
                    effective.FollowsPlatformDefault || effective.ToneLines.Count > 0
                );
            }),
        ];

        return Result.Success(
            new PagedList<EventResponseListItem>(items, pagination.Page, pagination.PageSize, total)
        );
    }

    public async Task<Result<EventResponseDto>> GetByEventTypeAsync(
        string broadcasterId,
        string eventType,
        CancellationToken cancellationToken = default
    )
    {
        if (!Guid.TryParse(broadcasterId, out Guid broadcaster))
            return Result.Failure<EventResponseDto>(
                $"Invalid channel ID '{broadcasterId}'.",
                "VALIDATION_FAILED"
            );

        EventResponse? entity = await _db.EventResponses.FirstOrDefaultAsync(
            e => e.BroadcasterId == broadcaster && e.EventType == eventType,
            cancellationToken
        );

        if (entity is null)
            return Errors.NotFound<EventResponseDto>("EventResponse", eventType);

        Dictionary<string, PlatformEventResponseDefault> defaults = await PlatformDefaultsForAsync(
            [entity],
            cancellationToken
        );
        string tone = await PersonalityAsync(broadcaster, cancellationToken);
        return Result.Success(ToDto(entity, defaults.GetValueOrDefault(entity.EventType), tone));
    }

    public async Task<Result<EventResponseDto>> UpsertAsync(
        string broadcasterId,
        string eventType,
        UpdateEventResponseDto request,
        CancellationToken cancellationToken = default
    )
    {
        if (!Guid.TryParse(broadcasterId, out Guid broadcaster))
            return Result.Failure<EventResponseDto>(
                $"Invalid channel ID '{broadcasterId}'.",
                "VALIDATION_FAILED"
            );

        if (request.PipelineId.HasValue)
        {
            Result pipelineOk = await _db.EnsurePipelineInChannelAsync(
                broadcaster,
                request.PipelineId.Value,
                cancellationToken
            );
            if (pipelineOk.IsFailure)
                return pipelineOk.ToTyped<EventResponseDto>();
        }

        Result targetOk = await BindingTargetBinder.ValidateAsync(
            _db,
            broadcaster,
            request.Target,
            cancellationToken
        );
        if (targetOk.IsFailure)
            return targetOk.ToTyped<EventResponseDto>();

        Result deliveryOk = request.ReplyDelivery.Check();
        if (deliveryOk.IsFailure)
            return deliveryOk.ToTyped<EventResponseDto>();

        // Rows are a fixed, seeded catalogue (EventResponseDefaultsSeeder seeds one disabled row per
        // catalog event type for every channel) — never user-created and never soft-deleted, so this is a
        // plain tenant-filtered lookup; there is no restore path and no per-channel enable cap
        // (S-EVENTRESPONSE-NO-CREATE removed the decorative NEAR_FREE limit on this resource).
        EventResponse? entity = await _db.EventResponses.FirstOrDefaultAsync(
            e => e.BroadcasterId == broadcaster && e.EventType == eventType,
            cancellationToken
        );

        // S042 save-time guard: a new message may use only what this event fills. A message saved earlier
        // never blocks an unrelated edit, and nothing is persisted when it is refused.
        if (request.Message is not null && request.Message != entity?.Message)
        {
            Result helperOk = _templateHelperValidator.ValidateForEvent(
                request.Message,
                eventType,
                []
            );
            if (helperOk.IsFailure)
                return helperOk.ToTyped<EventResponseDto>();
        }

        bool isNew = entity is null;
        if (entity is null)
        {
            entity = new()
            {
                BroadcasterId = broadcaster,
                EventType = eventType,
                ResponseType = request.ResponseType ?? "chat_message",
                IsEnabled = request.IsEnabled ?? true,
                Message = request.Message,
                PipelineId = request.PipelineId == Guid.Empty ? null : request.PipelineId,
                MetadataJson = request.Metadata ?? new Dictionary<string, string>(),
                SpeakWithTts = request.SpeakWithTts ?? false,
                ReplyDelivery = ReplyDelivery.ForStorage(request.ReplyDelivery),
            };
            if (request.Target is not null)
            {
                BindingTargetBinder.ApplyTo(entity, request.Target, null);
                if (request.ResponseType is null)
                    entity.ResponseType = "pipeline";
            }
            _db.EventResponses.Add(entity);
        }
        else
        {
            // The first save of its own takes the row off the platform default: start from what the channel
            // was actually getting, so fields the request leaves out keep the behaviour it already had.
            if (entity.FollowsPlatformDefault)
                await AdoptPlatformDefaultAsync(entity, cancellationToken);
            if (request.IsEnabled.HasValue)
                entity.IsEnabled = request.IsEnabled.Value;
            if (request.ResponseType is not null)
                entity.ResponseType = request.ResponseType;
            if (request.Message is not null)
                entity.Message = request.Message;
            // Absent leaves the binding unchanged; Guid.Empty clears it; a real id binds that pipeline (the
            // sentinel convention RewardService uses — a null pipelineId is dropped by the client's
            // explicitNulls=false serializer, so "clear" rides the empty sentinel, not a null).
            // An explicit target wins over the legacy pipeline field. The legacy field goes through
            // SetBindingTarget so a row that held a command or action is a pipeline row again.
            if (request.Target is not null)
            {
                BindingTargetBinder.ApplyTo(entity, request.Target, entity.PipelineId);
                if (request.ResponseType is null)
                    entity.ResponseType = "pipeline";
            }
            else if (request.PipelineId.HasValue)
                entity.SetBindingTarget(
                    (request.PipelineId.Value == Guid.Empty) switch
                    {
                        true => null,
                        false => new(
                            BindingTargetKind.Pipeline,
                            request.PipelineId.Value.ToString()
                        ),
                    }
                );
            if (request.Metadata is not null)
                entity.MetadataJson = request.Metadata;
            if (request.SpeakWithTts.HasValue)
                entity.SpeakWithTts = request.SpeakWithTts.Value;
            if (request.ReplyDelivery is not null)
                entity.ReplyDelivery = ReplyDelivery.ForStorage(request.ReplyDelivery);
        }
        entity.FollowsPlatformDefault = false;
        // A saved copy of the shown Informative default is no text of its own: the row keeps speaking its tone.
        if (entity.ResponseType == "chat_message")
            entity.Message = EventResponseToneCatalog.OwnText(eventType, entity.Message);

        await _db.SaveChangesAsync(cancellationToken);
        await _eventBus.PublishAsync(
            new ChannelConfigChangedEvent
            {
                BroadcasterId = broadcaster,
                Domain = "event-responses",
                EntityId = entity.Id.ToString(),
                Action = isNew ? "created" : "updated",
            },
            cancellationToken
        );

        // Saved, so the row follows nothing; with no text it speaks the lines of the channel's own tone.
        return Result.Success(
            ToDto(entity, null, await PersonalityAsync(broadcaster, cancellationToken))
        );
    }

    public async Task<Result> ResetToDefaultAsync(
        string broadcasterId,
        string eventType,
        bool confirmed = false,
        CancellationToken cancellationToken = default
    )
    {
        if (!Guid.TryParse(broadcasterId, out Guid broadcaster))
            return Result.Failure($"Invalid channel ID '{broadcasterId}'.", "VALIDATION_FAILED");

        EventResponse? entity = await _db.EventResponses.FirstOrDefaultAsync(
            e => e.BroadcasterId == broadcaster && e.EventType == eventType,
            cancellationToken
        );

        if (entity is null)
            return Result.Failure($"EventResponse for '{eventType}' was not found.", "NOT_FOUND");

        // A reset wipes the binding. On 2026-10-17 a batch of resets cleared the follow response's pipeline
        // and broke follow TTS live, so a bound response is only reset when the caller says it is intended.
        BindingTarget? bound = entity.GetBindingTarget();
        if (bound is not null && !confirmed)
        {
            string lost = await DescribeBindingAsync(bound, broadcaster, cancellationToken);
            return Result.Failure(
                $"Resetting '{eventType}' would clear its {lost}. Send confirm=true to reset it anyway.",
                "CONFIRMATION_REQUIRED"
            );
        }

        // Honest reset (S-EVENTRESPONSE-NO-CREATE): this row is a permanent catalogue entry, never a
        // user-created/deletable one, so this operation never removes it — it puts the row back to the
        // same shape the seeders give a fresh channel. Renamed from
        // the old DeleteAsync, which used to Remove() the row; that made "Delete" a silent, one-way loss
        // once ListAsync stopped top-up-seeding on read (S048b) — the row simply vanished from the
        // dashboard instead of coming back, contradicting the "reset to default" label the UI already used.
        entity.Message = null;
        entity.MetadataJson = new Dictionary<string, string>();
        entity.SpeakWithTts = false;
        entity.ReplyDelivery = null;
        if (SuppliedEventFlow.For(eventType) is { } flow)
        {
            // A new channel starts this event with the supplied flow. Bound here, not at the next start.
            Pipeline supplied = await flow.BindAsync(_db, entity, cancellationToken);
            supplied.IsEnabled = true;
            entity.FollowsPlatformDefault = false;
        }
        else
        {
            entity.IsEnabled = false;
            entity.ResponseType = "chat_message";
            entity.SetBindingTarget(null);
            entity.FollowsPlatformDefault = true;
        }

        await _db.SaveChangesAsync(cancellationToken);
        await _eventBus.PublishAsync(
            new ChannelConfigChangedEvent
            {
                BroadcasterId = broadcaster,
                Domain = "event-responses",
                EntityId = entity.Id.ToString(),
                Action = "reset",
            },
            cancellationToken
        );

        return Result.Success();
    }

    private async Task<string> DescribeBindingAsync(
        BindingTarget bound,
        Guid broadcaster,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(bound.Id, out Guid targetId))
            return (bound.Kind == BindingTargetKind.Action) switch
            {
                true => $"action '{bound.ActionType}'",
                false => $"{bound.Kind.ToString().ToLowerInvariant()} binding",
            };

        string? name = bound.Kind switch
        {
            BindingTargetKind.Pipeline => await _db
                .Pipelines.AsNoTracking()
                .Where(p => p.BroadcasterId == broadcaster && p.Id == targetId)
                .Select(p => p.Name)
                .FirstOrDefaultAsync(ct),
            BindingTargetKind.Command => await _db
                .Commands.AsNoTracking()
                .Where(c => c.BroadcasterId == broadcaster && c.Id == targetId)
                .Select(c => c.Name)
                .FirstOrDefaultAsync(ct),
            _ => null,
        };

        return bound.Kind switch
        {
            BindingTargetKind.Pipeline => $"pipeline '{name ?? targetId.ToString()}'",
            BindingTargetKind.Command => $"command '!{name ?? targetId.ToString()}'",
            _ => $"{bound.Kind.ToString().ToLowerInvariant()} binding",
        };
    }

    private async Task<Dictionary<string, PlatformEventResponseDefault>> PlatformDefaultsForAsync(
        IReadOnlyCollection<EventResponse> rows,
        CancellationToken ct
    )
    {
        List<string> following =
        [
            .. rows.Where(r => r.FollowsPlatformDefault).Select(r => r.EventType),
        ];
        if (following.Count == 0)
            return new(StringComparer.Ordinal);
        return await _db
            .PlatformEventResponseDefaults.Where(d => following.Contains(d.EventType))
            .ToDictionaryAsync(d => d.EventType, StringComparer.Ordinal, ct);
    }

    private async Task<string> PersonalityAsync(Guid broadcaster, CancellationToken ct) =>
        PersonalityTone.Normalize(
            await _db
                .Channels.AsNoTracking()
                .Where(c => c.Id == broadcaster)
                .Select(c => c.Personality)
                .FirstOrDefaultAsync(ct)
        );

    private async Task AdoptPlatformDefaultAsync(EventResponse entity, CancellationToken ct)
    {
        PlatformEventResponseDefault? platform =
            await _db.PlatformEventResponseDefaults.FirstOrDefaultAsync(
                d => d.EventType == entity.EventType,
                ct
            );
        if (platform is null)
            return;
        entity.IsEnabled = platform.IsEnabled;
        entity.ResponseType = "chat_message";
        // Start from what the channel was actually saying: the admin's text, else no text, so every tone line still speaks.
        entity.Message = platform.Message;
        entity.SpeakWithTts = platform.SpeakWithTts;
    }

    /// <summary>
    /// The response as the runtime performs it: a row that follows the platform default reports the platform
    /// default enabled flag and the lines it speaks from in the channel's tone (or, with no platform row,
    /// nothing — disabled), and only the admin's text as its message. A chat row of its own with no text reports the tone lines it picks from, and keeps
    /// its message empty so a save never freezes one line into it.
    /// </summary>
    private static EventResponseDto ToDto(
        EventResponse e,
        PlatformEventResponseDefault? platform,
        string tone
    )
    {
        bool follows = e.FollowsPlatformDefault;
        IReadOnlyList<string> toneLines = follows switch
        {
            true => (platform is null) switch
            {
                true => [],
                false => EventResponseToneCatalog.FollowingLines(
                    platform.Message,
                    tone,
                    e.EventType
                ),
            },
            false => OwnToneLines(e, tone),
        };
        return new(
            e.Id,
            e.EventType,
            follows ? platform?.IsEnabled ?? false : e.IsEnabled,
            follows ? "chat_message" : e.ResponseType,
            follows ? platform?.Message : e.Message,
            follows ? null : e.PipelineId,
            e.MetadataJson,
            e.CreatedAt,
            e.UpdatedAt,
            follows,
            follows ? platform?.SpeakWithTts ?? false : e.SpeakWithTts,
            toneLines,
            follows ? null : e.GetBindingTarget()
        )
        {
            ReplyDelivery = follows ? null : e.ReplyDelivery,
        };
    }

    private static IReadOnlyList<string> OwnToneLines(EventResponse e, string tone) =>
        (
            e.ResponseType == "chat_message"
            && EventResponseToneCatalog.OwnText(e.EventType, e.Message) is null
        ) switch
        {
            true => EventResponseToneCatalog.Get(tone, e.EventType),
            false => [],
        };
}
