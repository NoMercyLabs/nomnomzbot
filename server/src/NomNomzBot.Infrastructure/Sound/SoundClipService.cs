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
using NomNomzBot.Application.Commands.Services;
using NomNomzBot.Application.Common.Consequences;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Billing;
using NomNomzBot.Application.DTOs.Billing;
using NomNomzBot.Application.Sound.Services;
using NomNomzBot.Application.Widgets.Services;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Platform;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Domain.Sound.Entities;
using NomNomzBot.Domain.Widgets.Entities;
using NomNomzBot.Infrastructure.Commands;
using NomNomzBot.Infrastructure.Platform;
using NomNomzBot.Infrastructure.Sound.Audio;
using NomNomzBot.Infrastructure.Sound.PipelineActions;

namespace NomNomzBot.Infrastructure.Sound;

internal sealed class SoundClipService : ISoundClipService
{
    private const int MaxClipsPerChannel = 100;
    private const int MaxCooldownSeconds = 86_400; // one day (mirrors ChatTriggerService)
    private const int MaxSampleNames = 5;

    private readonly IApplicationDbContext _db;
    private readonly ISoundClipStore _store;
    private readonly ISoundClipOverlayNotifier _overlay;
    private readonly IChannelRegistry _registry;
    private readonly IResourceQuotaService _quota;
    private readonly IPipelineStepReferenceScanner _stepReferences;
    private readonly IOverlayPresenceRegistry _presence;
    private readonly IChannelAudioMixService _mix;

    public SoundClipService(
        IApplicationDbContext db,
        ISoundClipStore store,
        ISoundClipOverlayNotifier overlay,
        IChannelRegistry registry,
        IResourceQuotaService quota,
        IPipelineStepReferenceScanner stepReferences,
        IOverlayPresenceRegistry presence,
        IChannelAudioMixService mix
    )
    {
        _mix = mix;
        _db = db;
        _store = store;
        _overlay = overlay;
        _registry = registry;
        _quota = quota;
        _stepReferences = stepReferences;
        _presence = presence;
    }

    public async Task<Result<PagedList<SoundClipDto>>> ListAsync(
        Guid broadcasterId,
        PaginationParams pagination,
        CancellationToken ct = default
    )
    {
        List<SoundClipDto> items = await _db
            .SoundClips.Where(c => c.BroadcasterId == broadcasterId)
            .OrderBy(c => c.Name)
            .Skip((pagination.Page - 1) * pagination.PageSize)
            .Take(pagination.PageSize)
            .Select(c => ToDto(c))
            .ToListAsync(ct);

        int total = await _db.SoundClips.CountAsync(c => c.BroadcasterId == broadcasterId, ct);

        return Result<PagedList<SoundClipDto>>.Success(
            new(items, pagination.Page, pagination.PageSize, total)
        );
    }

    public async Task<Result<SoundClipDto>> GetAsync(
        Guid broadcasterId,
        Guid id,
        CancellationToken ct = default
    )
    {
        SoundClip? clip = await _db.SoundClips.FirstOrDefaultAsync(
            c => c.BroadcasterId == broadcasterId && c.Id == id,
            ct
        );

        return (clip is null) switch
        {
            true => Result<SoundClipDto>.Failure("Sound clip not found.", "NOT_FOUND"),
            false => Result<SoundClipDto>.Success(ToDto(clip)),
        };
    }

    public async Task<Result<SoundClipDto>> UploadAsync(
        Guid broadcasterId,
        Guid actorUserId,
        UploadSoundClipRequest request,
        CancellationToken ct = default
    )
    {
        // Format, size and duration — the same rules a platform audio file passed, run again here.
        Result<ValidatedAudio> validated = await SoundClipAudioRules.ValidateAsync(
            request.Content,
            ct
        );
        if (validated.IsFailure)
            return validated.WithValue<SoundClipDto>(null!);
        await using ValidatedAudio audio = validated.Value;
        MemoryStream ms = audio.Content;
        string sniffedMime = audio.MimeType;

        // Validate clip count per channel.
        int clipCount = await _db.SoundClips.CountAsync(c => c.BroadcasterId == broadcasterId, ct);
        if (clipCount >= MaxClipsPerChannel)
            return Result<SoundClipDto>.Failure(
                $"Channel has reached the {MaxClipsPerChannel} clip limit.",
                "LIMIT_REACHED"
            );

        // Per-channel storage budget — tier-scaled, resolved through the SAME seam
        // (IResourceQuotaService → LimitedResourceRegistry) that GET billing/usage reports from,
        // so the ceiling shown to the user is the ceiling that refuses them.
        long usedBytes = (
            await _quota.GetCurrentCountAsync(broadcasterId, "sound_clip_storage_bytes", ct)
        ).Value;
        Result<QuotaCheckDto> budgetCheck = await _quota.CheckAsync(
            broadcasterId,
            "sound_clip_storage_bytes",
            usedBytes + ms.Length,
            ct
        );
        if (!budgetCheck.IsSuccess)
            return Result<SoundClipDto>.Failure(budgetCheck.ErrorMessage, budgetCheck.ErrorCode);
        if (!budgetCheck.Value.Allowed)
            return Result<SoundClipDto>.Failure(
                string.Format(
                    System.Globalization.CultureInfo.InvariantCulture,
                    "This upload would use {0:F1} MB of your {1:F0} MB sound clip storage limit.",
                    (usedBytes + ms.Length) / 1024.0 / 1024.0,
                    budgetCheck.Value.Limit / 1024.0 / 1024.0
                ),
                "CHANNEL_BUDGET_EXCEEDED"
            );

        // Validate name uniqueness.
        bool nameExists = await _db.SoundClips.AnyAsync(
            c => c.BroadcasterId == broadcasterId && c.Name == request.Name,
            ct
        );
        if (nameExists)
            return Result<SoundClipDto>.Failure(
                $"A clip named '{request.Name}' already exists in this channel.",
                "DUPLICATE_NAME"
            );

        Result<string?> triggerResult = await NormalizeTriggerWordAsync(
            broadcasterId,
            request.TriggerWord,
            excludeClipId: null,
            ct
        );
        if (!triggerResult.IsSuccess)
            return Result<SoundClipDto>.Failure(
                triggerResult.ErrorMessage,
                triggerResult.ErrorCode
            );

        Result<string> storeResult = await _store.PutAsync(
            broadcasterId,
            request.FileName,
            ms,
            sniffedMime,
            ct
        );
        if (!storeResult.IsSuccess)
            return Result<SoundClipDto>.Failure(storeResult.ErrorMessage, storeResult.ErrorCode);

        // Refused, not clamped: Math.Max(0, x) accepted any integer, so an unknown rung became the nearest
        // legal-looking one — on a sound clip that means anyone can fire it.
        int? createLevel = PermissionLevelNames.ToLevelValue(request.MinPermissionLevel);
        if (createLevel is null)
            return Errors
                .ValidationFailed(PermissionLevelNames.UnknownMessage(request.MinPermissionLevel))
                .ToTyped<SoundClipDto>();

        SoundClip clip = new()
        {
            Id = Guid.NewGuid(),
            BroadcasterId = broadcasterId,
            Name = request.Name,
            DisplayName = request.DisplayName,
            StorageKey = storeResult.Value,
            MimeType = sniffedMime,
            DurationMs = audio.DurationMs,
            SizeBytes = ms.Length,
            DefaultVolume = Math.Clamp(request.DefaultVolume, 0, 100),
            IsEnabled = true,
            CooldownSeconds = Math.Clamp(request.CooldownSeconds, 0, MaxCooldownSeconds),
            MinPermissionLevel = createLevel.Value,
            TriggerWord = triggerResult.Value,
            CreatedByUserId = actorUserId,
        };

        _db.SoundClips.Add(clip);
        await _db.SaveChangesAsync(ct);
        await _registry.InvalidateSoundTriggersAsync(broadcasterId, ct);

        return Result<SoundClipDto>.Success(ToDto(clip));
    }

    public async Task<Result<SoundClipDto>> UpdateAsync(
        Guid broadcasterId,
        Guid id,
        Guid actorUserId,
        UpdateSoundClipRequest request,
        CancellationToken ct = default
    )
    {
        SoundClip? clip = await _db.SoundClips.FirstOrDefaultAsync(
            c => c.BroadcasterId == broadcasterId && c.Id == id,
            ct
        );

        if (clip is null)
            return Result<SoundClipDto>.Failure("Sound clip not found.", "NOT_FOUND");

        Result<string?> triggerResult = await NormalizeTriggerWordAsync(
            broadcasterId,
            request.TriggerWord,
            excludeClipId: id,
            ct
        );
        if (!triggerResult.IsSuccess)
            return Result<SoundClipDto>.Failure(
                triggerResult.ErrorMessage,
                triggerResult.ErrorCode
            );

        clip.DisplayName = request.DisplayName;
        clip.DefaultVolume = Math.Clamp(request.DefaultVolume, 0, 100);
        clip.IsEnabled = request.IsEnabled;
        clip.CooldownSeconds = Math.Clamp(request.CooldownSeconds, 0, MaxCooldownSeconds);
        int? updateLevel = PermissionLevelNames.ToLevelValue(request.MinPermissionLevel);
        if (updateLevel is null)
            return Errors
                .ValidationFailed(PermissionLevelNames.UnknownMessage(request.MinPermissionLevel))
                .ToTyped<SoundClipDto>();
        clip.MinPermissionLevel = updateLevel.Value;
        clip.TriggerWord = triggerResult.Value;

        await _db.SaveChangesAsync(ct);
        await _registry.InvalidateSoundTriggersAsync(broadcasterId, ct);
        return Result<SoundClipDto>.Success(ToDto(clip));
    }

    public async Task<Result> DeleteAsync(
        Guid broadcasterId,
        Guid id,
        Guid actorUserId,
        CancellationToken ct = default
    )
    {
        SoundClip? clip = await _db.SoundClips.FirstOrDefaultAsync(
            c => c.BroadcasterId == broadcasterId && c.Id == id,
            ct
        );

        if (clip is null)
            return Result.Failure("Sound clip not found.", "NOT_FOUND");

        string storageKey = clip.StorageKey;

        // Soft-delete the row first; then remove the blob.
        clip.DeletedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);
        await _registry.InvalidateSoundTriggersAsync(broadcasterId, ct);

        await _store.DeleteAsync(storageKey, ct);
        return Result.Success();
    }

    /// <summary>
    /// Counts what breaks if this clip goes. There is no FK to follow: <c>play_sound</c> stores the clip's id
    /// OR its name slug, in a pipeline step or on a trigger that runs it directly, and a widget stores it in
    /// its <c>soundClipId</c> setting. All three are scanned with both tokens.
    /// </summary>
    public async Task<Result<BlastRadiusDto>> GetDeleteBlastRadiusAsync(
        Guid broadcasterId,
        Guid id,
        CancellationToken ct = default
    )
    {
        SoundClip? clip = await _db.SoundClips.FirstOrDefaultAsync(
            c => c.BroadcasterId == broadcasterId && c.Id == id,
            ct
        );
        if (clip is null)
            return Result<BlastRadiusDto>.Failure("Sound clip not found.", "NOT_FOUND");

        string[] tokens = [clip.Id.ToString(), clip.Name];
        Result<PipelineStepReferenceScan> scan = await _stepReferences.ScanAsync(
            broadcasterId,
            ["clip"],
            tokens,
            ct: ct
        );
        if (scan.IsFailure)
            return Result<BlastRadiusDto>.Failure(
                scan.ErrorMessage ?? "The reference scan failed.",
                scan.ErrorCode ?? "SCAN_FAILED"
            );

        Result<DirectActionScan> direct = await _stepReferences.ScanDirectActionsAsync(
            broadcasterId,
            PlaySoundAction.ActionName,
            ["clip"],
            tokens,
            ct
        );
        if (direct.IsFailure)
            return Result<BlastRadiusDto>.Failure(
                direct.ErrorMessage ?? "The reference scan failed.",
                direct.ErrorCode ?? "SCAN_FAILED"
            );

        List<Widget> widgets = await _db
            .Widgets.AsNoTracking()
            .Where(w => w.BroadcasterId == broadcasterId)
            .ToListAsync(ct);
        List<string> widgetNames =
        [
            .. widgets
                .Where(w =>
                    // A stored "soundClipId": null loads as a null value.
                    tokens.Contains(
                        w.Settings.GetValueOrDefault("soundClipId")?.ToString(),
                        StringComparer.OrdinalIgnoreCase
                    )
                )
                .Select(w => w.Name)
                .Order(StringComparer.OrdinalIgnoreCase),
        ];

        List<BlastRadiusCategoryDto> categories = [];
        if (widgetNames.Count > 0)
            categories.Add(
                new BlastRadiusCategoryDto(
                    BlastRadiusCategoryKeys.Widgets,
                    widgetNames.Count,
                    [.. widgetNames.Take(MaxSampleNames)]
                )
            );
        categories.AddRange(
            direct
                .Value.Usages.GroupBy(usage => BindingSurfaces.CategoryKeyOf(usage.Surface))
                .Select(group => new BlastRadiusCategoryDto(
                    group.Key,
                    group.Count(),
                    [
                        .. group
                            .Select(usage => usage.Name)
                            .Order(StringComparer.OrdinalIgnoreCase)
                            .Take(MaxSampleNames),
                    ]
                ))
        );
        if (scan.Value.MatchCount > 0)
            categories.Add(
                new BlastRadiusCategoryDto(
                    BlastRadiusCategoryKeys.PipelineSteps,
                    scan.Value.MatchCount,
                    scan.Value.PipelineNames
                )
            );

        return Result<BlastRadiusDto>.Success(
            new BlastRadiusDto(categories, scan.Value.IsMinimum || direct.Value.IsMinimum)
        );
    }

    public async Task<Result<SoundPlaybackDto>> ResolveForPlaybackAsync(
        Guid broadcasterId,
        string clipRef,
        int? volumeOverride,
        CancellationToken ct = default
    )
    {
        // A linked chat plays the clips of the main channel, at the main channel's volume.
        Guid configChannelId = await ConfigOwner.ResolveAsync(_db, broadcasterId, ct);
        SoundClip? clip = OwnedIdCodec.TryDecode(clipRef, out Guid clipId) switch
        {
            true => await _db.SoundClips.FirstOrDefaultAsync(
                c => c.BroadcasterId == configChannelId && c.Id == clipId && c.IsEnabled,
                ct
            ),
            false => await _db.SoundClips.FirstOrDefaultAsync(
                c => c.BroadcasterId == configChannelId && c.Name == clipRef && c.IsEnabled,
                ct
            ),
        };

        if (clip is null)
            return Result<SoundPlaybackDto>.Failure(
                $"Sound clip '{clipRef}' not found or disabled.",
                "NOT_FOUND"
            );

        Result<string> urlResult = await _store.GetPlaybackUrlAsync(clip.StorageKey, ct);
        if (!urlResult.IsSuccess)
            return Result<SoundPlaybackDto>.Failure(urlResult.ErrorMessage, urlResult.ErrorCode);

        Result<ChannelAudioMixDto> mixResult = await _mix.GetAsync(configChannelId, ct);
        if (!mixResult.IsSuccess)
            return Result<SoundPlaybackDto>.Failure(mixResult.ErrorMessage, mixResult.ErrorCode);

        int baseVolume = volumeOverride.HasValue switch
        {
            true => Math.Clamp(volumeOverride.Value, 0, 100),
            false => clip.DefaultVolume,
        };
        int volume = mixResult.Value.ApplyToClipVolume(baseVolume);

        return Result<SoundPlaybackDto>.Success(
            new(clip.Id, urlResult.Value, volume, clip.DurationMs)
        );
    }

    public async Task<Result> PreviewAsync(
        Guid broadcasterId,
        Guid id,
        CancellationToken ct = default
    )
    {
        Result<SoundPlaybackDto> resolveResult = await ResolveForPlaybackAsync(
            broadcasterId,
            id.ToString(),
            null,
            ct
        );
        if (!resolveResult.IsSuccess)
            return Result.Failure(resolveResult.ErrorMessage, resolveResult.ErrorCode);

        await _overlay.PlaySoundAsync(broadcasterId, resolveResult.Value, ct);
        return Result.Success();
    }

    public Task<Result> StopAsync(Guid broadcasterId, CancellationToken ct = default)
    {
        // Overlay-only output needs a presence check: a stop pushed to nobody must not read as success.
        if (!_presence.IsOverlayConnected(broadcasterId))
            return Task.FromResult(
                Result.Failure(
                    "No overlay is connected on this channel — there is nothing to stop.",
                    "NOT_ATTACHED"
                )
            );

        return StopAttachedAsync(broadcasterId, ct);
    }

    private async Task<Result> StopAttachedAsync(Guid broadcasterId, CancellationToken ct)
    {
        await _overlay.StopSoundAsync(broadcasterId, handle: null, all: true, ct);
        return Result.Success();
    }

    /// <summary>
    /// Normalizes a requested soundboard trigger word to its stored form (trimmed, lower-cased, blank → null) and
    /// enforces the write-time rules: a single bare token (no whitespace), at most 50 chars, and unique per channel
    /// (excluding the clip being updated). Returns the normalized value on success — <c>null</c> means "no chat
    /// trigger", which is always valid.
    /// </summary>
    private async Task<Result<string?>> NormalizeTriggerWordAsync(
        Guid broadcasterId,
        string? triggerWord,
        Guid? excludeClipId,
        CancellationToken ct
    )
    {
        if (string.IsNullOrWhiteSpace(triggerWord))
            return Result<string?>.Success(null);

        string normalized = triggerWord.Trim().ToLowerInvariant();
        if (normalized.Any(char.IsWhiteSpace))
            return Result<string?>.Failure(
                "A soundboard trigger word must be a single word with no spaces.",
                "VALIDATION_FAILED"
            );
        if (normalized.Length > 50)
            return Result<string?>.Failure(
                "A soundboard trigger word cannot exceed 50 characters.",
                "VALIDATION_FAILED"
            );

        bool clash = await _db.SoundClips.AnyAsync(
            c =>
                c.BroadcasterId == broadcasterId
                && c.TriggerWord == normalized
                && (excludeClipId == null || c.Id != excludeClipId),
            ct
        );
        if (clash)
            return Result<string?>.Failure(
                $"The trigger word '{normalized}' is already used by another clip in this channel.",
                "DUPLICATE_TRIGGER"
            );

        return Result<string?>.Success(normalized);
    }

    private static SoundClipDto ToDto(SoundClip c) =>
        new(
            c.Id,
            c.Name,
            c.DisplayName,
            c.MimeType,
            c.DurationMs,
            c.SizeBytes,
            c.DefaultVolume,
            c.IsEnabled,
            c.CooldownSeconds,
            PermissionLevelNames.ToName(c.MinPermissionLevel),
            c.TriggerWord,
            c.CreatedAt,
            // The stream endpoint is a catch-all route ({*storageKey}) that takes the raw key, so pass it through
            // un-escaped. Anonymous + range-enabled, so an <audio> element on the dashboard can play it directly.
            $"/api/v1/sound-clips/stream/{c.StorageKey}"
        );
}
