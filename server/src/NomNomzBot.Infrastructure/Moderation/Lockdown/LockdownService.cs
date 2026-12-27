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
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using NomNomzBot.Application.Abstractions.Caching;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Security;
using NomNomzBot.Application.Moderation.Dtos;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Domain.Moderation.Entities;
using NomNomzBot.Domain.Moderation.Events;
using NomNomzBot.Domain.Moderation.SpamDefense;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Platform;

namespace NomNomzBot.Infrastructure.Moderation.Lockdown;

/// <summary>
/// Runs lockdown windows (spam-defense.md §L5.1). The window row is saved BEFORE any control is
/// tightened, carrying every prior value, so a crash between "tightened" and "recorded" can never leave a
/// room tightened with nobody who knows what to put back. <c>RestoredAt</c> is stamped only after the
/// platform confirmed every control was put back.
/// </summary>
public sealed class LockdownService : ILockdownService
{
    private static readonly JsonSerializerOptions Json = new()
    {
        Converters = { new JsonStringEnumConverter() },
    };

    private static readonly Dictionary<string, PlatformLockdownCapabilities> KnownPlatforms = new[]
    {
        PlatformLockdownCapabilities.Twitch,
        PlatformLockdownCapabilities.Kick,
        PlatformLockdownCapabilities.YouTube,
        PlatformLockdownCapabilities.X,
    }.ToDictionary(c => c.Platform);

    private readonly IApplicationDbContext _db;
    private readonly ISpamDefenseService _spam;
    private readonly IReadOnlyList<IPlatformLockdownAdapter> _adapters;
    private readonly TimeProvider _time;
    private readonly IEventBus _events;
    private readonly ILogger<LockdownService> _logger;
    private readonly ICacheService _cache;
    private readonly ILockdownStreamNotifier? _stream;
    private readonly IOutboundSanctionAccessor? _sanctions;

    // Gated actions a viewer does for themselves: they never count as the streamer at work.
    private static readonly string[] ViewerActionPrefixes = ["music:request:", "economy:"];

    // Bounds how long a read that raced a change can stay stale.
    private static readonly TimeSpan SpansLifetime = TimeSpan.FromSeconds(30);

    private sealed record WindowSpan(
        string Platform,
        string Trigger,
        DateTime StartedAt,
        DateTime ExpiresAt
    );

    public LockdownService(
        IApplicationDbContext db,
        ISpamDefenseService spam,
        IEnumerable<IPlatformLockdownAdapter> adapters,
        TimeProvider time,
        IEventBus events,
        ICacheService cache,
        ILogger<LockdownService> logger,
        ILockdownStreamNotifier? stream = null,
        IOutboundSanctionAccessor? sanctions = null
    )
    {
        _stream = stream;
        _sanctions = sanctions;
        _cache = cache;
        _db = db;
        _spam = spam;
        _adapters = adapters.ToList();
        _time = time;
        _events = events;
        _logger = logger;
    }

    public async Task<IReadOnlyList<LockdownWindowStatus>> GetActiveAsync(
        Guid broadcasterId,
        CancellationToken ct = default
    )
    {
        List<LockdownWindowRecord> open = await _db
            .LockdownWindows.IgnoreQueryFilters()
            .Where(w =>
                w.BroadcasterId == broadcasterId && w.RestoredAt == null && w.DeletedAt == null
            )
            .OrderBy(w => w.StartedAt)
            .ToListAsync(ct);
        return open.Select(ToStatus).ToList();
    }

    public Task<bool> IsOutputSilencedAsync(
        Guid broadcasterId,
        LockdownOutput output,
        CancellationToken ct = default
    ) =>
        IsStreamerAtWork() switch
        {
            true => Task.FromResult(false),
            false => WasOutputSilencedAsync(broadcasterId, output, _time.GetUtcNow(), ct),
        };

    // A dashboard request or a Stream Deck run names the person behind it; chat and platform events do not.
    private bool IsStreamerAtWork() =>
        _sanctions?.Current is { ActorUserId: not null } sanction
        && !ViewerActionPrefixes.Any(prefix =>
            sanction.Detail.StartsWith(prefix, StringComparison.Ordinal)
        );

    // A page that cannot be reached must never keep the room itself open, or tightened.
    private async Task TellStreamAsync(Guid broadcasterId, Func<ILockdownStreamNotifier, Task> tell)
    {
        if (_stream is null)
            return;

        try
        {
            await tell(_stream);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(
                ex,
                "Lockdown could not reach the open overlays of {BroadcasterId}",
                broadcasterId
            );
        }
    }

    public async Task<bool> WasOutputSilencedAsync(
        Guid broadcasterId,
        LockdownOutput output,
        DateTimeOffset at,
        CancellationToken ct = default
    )
    {
        try
        {
            List<WindowSpan> spans = await SpansAsync(broadcasterId, ct);
            return spans.Any(span =>
                AsUtc(span.StartedAt) <= at && ToWindow(span).Silences(output, at)
            );
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(
                ex,
                "Lockdown check failed for {BroadcasterId}; {Output} stays on",
                broadcasterId,
                output
            );
            return false;
        }
    }

    // Asked for every chat line, so the channel's windows (usually none) are cached. A window that ends by
    // hand has its ExpiresAt moved to that moment, so start and expiry say all there is.
    private async Task<List<WindowSpan>> SpansAsync(Guid broadcasterId, CancellationToken ct)
    {
        string key = SpansKey(broadcasterId);
        List<WindowSpan>? cached = await _cache.GetAsync<List<WindowSpan>>(key, ct);
        if (cached is not null)
            return cached;

        // A lockdown on a linked chat holds the one stream all chats of the streamer share.
        List<Guid> channels = await ConfigOwner.ChannelsOnStreamAsync(_db, broadcasterId, ct);
        List<WindowSpan> spans = await _db
            .LockdownWindows.IgnoreQueryFilters()
            .Where(w => channels.Contains(w.BroadcasterId) && w.DeletedAt == null)
            .Select(w => new WindowSpan(w.Platform, w.Trigger, w.StartedAt, w.ExpiresAt))
            .ToListAsync(ct);
        await _cache.SetAsync(key, spans, SpansLifetime, ct);
        return spans;
    }

    // Every change to a window clears the entry of each channel on the stream; Redis is shared, so blue and
    // green both see it at once.
    private async Task ForgetSpansAsync(Guid broadcasterId, CancellationToken ct)
    {
        try
        {
            foreach (
                Guid channel in await ConfigOwner.ChannelsOnStreamAsync(_db, broadcasterId, ct)
            )
                await _cache.RemoveAsync(SpansKey(channel), ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(
                ex,
                "Lockdown cache could not be cleared for {BroadcasterId}",
                broadcasterId
            );
        }
    }

    private static string SpansKey(Guid broadcasterId) => $"lockdown:windows:{broadcasterId:N}";

    public async Task<Result<LockdownWindowStatus>> EngageAsync(
        Guid broadcasterId,
        string platform,
        string trigger,
        IReadOnlyCollection<LockdownControl> requested,
        CancellationToken ct = default
    )
    {
        string key = platform.Trim().ToLowerInvariant();
        if (!KnownPlatforms.TryGetValue(key, out PlatformLockdownCapabilities? known))
            return Result.Failure<LockdownWindowStatus>(
                $"Unknown platform '{platform}'.",
                "VALIDATION_FAILED"
            );

        SpamDefenseSettings policy = await _spam.GetSettingsAsync(broadcasterId, ct);
        DateTime now = _time.GetUtcNow().UtcDateTime;
        IPlatformLockdownAdapter? adapter = _adapters.FirstOrDefault(a => a.Platform == key);

        List<LockdownWindowRecord> open = await _db
            .LockdownWindows.IgnoreQueryFilters()
            .Where(w =>
                w.BroadcasterId == broadcasterId
                && w.Platform == key
                && w.RestoredAt == null
                && w.DeletedAt == null
            )
            .ToListAsync(ct);

        // A window that ran out (or was ended) but never got fully restored still holds the TRUE prior
        // values. Reading the room now would record the tightened values as "before", so put it back first.
        foreach (LockdownWindowRecord stale in open.Where(w => !IsActive(w, now)))
            await RestoreWindowAsync(stale, adapter, now, ct);
        if (open.Any(w => w.RestoredAt is null && !IsActive(w, now)))
            return Result.Failure<LockdownWindowStatus>(
                "An earlier lockdown window could not be fully restored yet.",
                "LOCKDOWN_RESTORE_PENDING"
            );

        LockdownWindowRecord? active = open.FirstOrDefault(w => IsActive(w, now));
        if (active is not null)
            return Result.Success(await ExtendAsync(active, policy, now, ct));

        return Result.Success(
            await OpenWindowAsync(
                broadcasterId,
                key,
                trigger,
                requested,
                known,
                adapter,
                policy,
                now,
                ct
            )
        );
    }

    public async Task<Result<LockdownWindowStatus>> EndAsync(
        Guid broadcasterId,
        string platform,
        CancellationToken ct = default
    )
    {
        string key = platform.Trim().ToLowerInvariant();
        DateTime now = _time.GetUtcNow().UtcDateTime;

        LockdownWindowRecord? window = await FindActiveAsync(broadcasterId, key, now, ct);
        if (window is null)
            return NoActiveWindow();

        window.EndedAt = now;
        window.ExpiresAt = now;
        await RestoreWindowAsync(window, _adapters.FirstOrDefault(a => a.Platform == key), now, ct);
        return Result.Success(ToStatus(window));
    }

    public async Task<Result<LockdownWindowStatus>> AddTimeAsync(
        Guid broadcasterId,
        string platform,
        CancellationToken ct = default
    )
    {
        string key = platform.Trim().ToLowerInvariant();
        DateTime now = _time.GetUtcNow().UtcDateTime;

        LockdownWindowRecord? window = await FindActiveAsync(broadcasterId, key, now, ct);
        if (window is null)
            return NoActiveWindow();

        SpamDefenseSettings policy = await _spam.GetSettingsAsync(broadcasterId, ct);
        DateTime proposed = window.ExpiresAt.AddMinutes(policy.LockdownMinutes);
        if (!await MoveEndAsync(window, proposed, policy, ct))
            return Result.Failure<LockdownWindowStatus>(
                "This lockdown already lasts as long as the spam settings allow.",
                "LOCKDOWN_AT_MAXIMUM"
            );

        return Result.Success(ToStatus(window));
    }

    private Task<LockdownWindowRecord?> FindActiveAsync(
        Guid broadcasterId,
        string platform,
        DateTime now,
        CancellationToken ct
    ) =>
        _db
            .LockdownWindows.IgnoreQueryFilters()
            .Where(w =>
                w.BroadcasterId == broadcasterId
                && w.Platform == platform
                && w.RestoredAt == null
                && w.EndedAt == null
                && w.ExpiresAt > now
                && w.DeletedAt == null
            )
            .FirstOrDefaultAsync(ct);

    private static Result<LockdownWindowStatus> NoActiveWindow() =>
        Result.Failure<LockdownWindowStatus>("No lockdown window is active here.", "NOT_FOUND");

    public async Task<int> RestoreDueAsync(CancellationToken ct = default)
    {
        DateTime now = _time.GetUtcNow().UtcDateTime;
        List<LockdownWindowRecord> due = await _db
            .LockdownWindows.IgnoreQueryFilters()
            .Where(w =>
                w.RestoredAt == null
                && w.DeletedAt == null
                && (w.EndedAt != null || w.ExpiresAt <= now)
            )
            .ToListAsync(ct);

        int restored = 0;
        foreach (LockdownWindowRecord window in due)
        {
            await RestoreWindowAsync(
                window,
                _adapters.FirstOrDefault(a => a.Platform == window.Platform),
                now,
                ct
            );
            if (window.RestoredAt is not null)
                restored++;
        }

        return restored;
    }

    private async Task<LockdownWindowStatus> ExtendAsync(
        LockdownWindowRecord window,
        SpamDefenseSettings policy,
        DateTime now,
        CancellationToken ct
    )
    {
        if (policy.LockdownAutoExtend)
            await MoveEndAsync(window, now.AddMinutes(policy.LockdownMinutes), policy, ct);

        return ToStatus(window);
    }

    // Moves the end of a running window, never past the ceiling and never closer. False when nothing moved.
    private async Task<bool> MoveEndAsync(
        LockdownWindowRecord window,
        DateTime proposed,
        SpamDefenseSettings policy,
        CancellationToken ct
    )
    {
        DateTime ceiling = window.StartedAt.AddMinutes(policy.LockdownMaxMinutes);
        DateTime next = proposed < ceiling ? proposed : ceiling;
        if (next <= window.ExpiresAt)
            return false;

        window.ExpiresAt = next;
        await _db.SaveChangesAsync(ct);
        await ForgetSpansAsync(window.BroadcasterId, ct);
        await _events.PublishAsync(
            new LockdownExtendedEvent
            {
                BroadcasterId = window.BroadcasterId,
                OccurredAt = _time.GetUtcNow(),
                WindowId = window.Id,
                Platform = window.Platform,
                ExpiresAt = AsUtc(window.ExpiresAt),
            },
            ct
        );
        return true;
    }

    private async Task<LockdownWindowStatus> OpenWindowAsync(
        Guid broadcasterId,
        string key,
        string trigger,
        IReadOnlyCollection<LockdownControl> requested,
        PlatformLockdownCapabilities known,
        IPlatformLockdownAdapter? adapter,
        SpamDefenseSettings policy,
        DateTime now,
        CancellationToken ct
    )
    {
        HashSet<LockdownControl> drivable = (adapter is null) switch
        {
            true => [],
            false => known.Supported.Where(adapter.Drives.Contains).ToHashSet(),
        };
        PlatformLockdownCapabilities capabilities = new(key, drivable);
        List<LockdownControl> wanted = requested.Distinct().ToList();

        List<LockdownControl> applyFailed = [];
        Dictionary<LockdownControl, string> current = [];
        HashSet<LockdownControl> toEngage = [];
        IReadOnlyDictionary<LockdownControl, Result<ControlReading>> readings = await ReadAsync(
            broadcasterId,
            adapter,
            wanted.Where(capabilities.Supports).ToList(),
            ct
        );
        foreach (LockdownControl control in wanted.Where(capabilities.Supports))
        {
            if (
                !readings.TryGetValue(control, out Result<ControlReading>? reading)
                || reading.IsFailure
            )
                applyFailed.Add(control);
            else if (!reading.Value.AlreadyLocked)
            {
                current[control] = reading.Value.PreviousValue;
                toEngage.Add(control);
            }
        }

        LockdownPlan plan = LockdownWindow.Plan(
            capabilities,
            wanted.Where(c => !capabilities.Supports(c) || toEngage.Contains(c)).ToList(),
            current
        );

        int minutes = Math.Min(policy.LockdownMinutes, policy.LockdownMaxMinutes);
        LockdownWindowRecord window = new()
        {
            BroadcasterId = broadcasterId,
            Platform = key,
            Trigger = trigger,
            StartedAt = now,
            ExpiresAt = now.AddMinutes(minutes),
            EngagedControlsJson = Serialize(plan.Engaged),
            UnavailableControlsJson = Serialize(plan.Unavailable),
            ApplyFailedControlsJson = Serialize(applyFailed),
        };
        _db.LockdownWindows.Add(window);
        await _db.SaveChangesAsync(ct);
        // Before the room is tightened: the stream goes quiet first, whatever the platform takes.
        await ForgetSpansAsync(broadcasterId, ct);
        await TellStreamAsync(broadcasterId, stream => stream.ClearAsync(broadcasterId, ct));

        List<EngagedControl> applied = [];
        foreach (EngagedControl engaged in plan.Engaged)
        {
            Result locked = await TryAsync(() =>
                adapter!.LockAsync(broadcasterId, engaged.Control, ct)
            );
            if (locked.IsSuccess)
                applied.Add(engaged);
            else
            {
                applyFailed.Add(engaged.Control);
                _logger.LogWarning(
                    "Lockdown could not tighten {Control} on {Platform} for {BroadcasterId}: {Error}",
                    engaged.Control,
                    key,
                    broadcasterId,
                    locked.ErrorMessage
                );
            }
        }

        window.EngagedControlsJson = Serialize(applied);
        window.ApplyFailedControlsJson = Serialize(applyFailed);
        await _db.SaveChangesAsync(ct);

        LockdownWindowStatus status = ToStatus(window);
        await _events.PublishAsync(
            new LockdownEngagedEvent
            {
                BroadcasterId = broadcasterId,
                OccurredAt = _time.GetUtcNow(),
                WindowId = status.Id,
                Platform = status.Platform,
                Trigger = status.Trigger,
                StartedAt = status.StartedAt,
                ExpiresAt = status.ExpiresAt,
                Engaged = status.Engaged,
                Unavailable = status.Unavailable,
                ApplyFailed = status.ApplyFailed,
            },
            ct
        );
        return status;
    }

    private async Task<IReadOnlyDictionary<LockdownControl, Result<ControlReading>>> ReadAsync(
        Guid broadcasterId,
        IPlatformLockdownAdapter? adapter,
        IReadOnlyCollection<LockdownControl> controls,
        CancellationToken ct
    )
    {
        if (adapter is null || controls.Count == 0)
            return new Dictionary<LockdownControl, Result<ControlReading>>();

        try
        {
            return await adapter.ReadAsync(broadcasterId, controls, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(
                ex,
                "Lockdown could not read {Platform} room settings",
                adapter.Platform
            );
            return new Dictionary<LockdownControl, Result<ControlReading>>();
        }
    }

    /// <summary>
    /// Put the window's controls back. A retry only touches the controls the last attempt left behind:
    /// the ones already restored may since have been changed by a moderator, and a retry must not undo that.
    /// </summary>
    private async Task RestoreWindowAsync(
        LockdownWindowRecord window,
        IPlatformLockdownAdapter? adapter,
        DateTime now,
        CancellationToken ct
    )
    {
        List<EngagedControl> engaged = Deserialize<EngagedControl>(window.EngagedControlsJson);
        List<LockdownControl> leftBehind = Deserialize<LockdownControl>(
            window.RestorationFailedControlsJson
        );
        List<EngagedControl> toRestore = (leftBehind.Count > 0) switch
        {
            true => engaged.Where(e => leftBehind.Contains(e.Control)).ToList(),
            false => engaged,
        };

        // Before the platform calls, and at the first try only: a retry has already given the output back.
        if (leftBehind.Count == 0)
            await GiveOutputBackAsync(window, ct);

        List<LockdownControl> failed = [];
        foreach (EngagedControl control in toRestore)
        {
            Result restored = (adapter is null) switch
            {
                true => Result.Failure("No adapter for this platform.", "NOT_SUPPORTED"),
                false => await TryAsync(() =>
                    adapter.RestoreAsync(window.BroadcasterId, control, ct)
                ),
            };
            if (restored.IsFailure)
            {
                failed.Add(control.Control);
                _logger.LogWarning(
                    "Lockdown could not restore {Control} on {Platform} for {BroadcasterId}: {Error}",
                    control.Control,
                    window.Platform,
                    window.BroadcasterId,
                    restored.ErrorMessage
                );
            }
        }

        window.RestorationFailedControlsJson = Serialize(failed);
        if (failed.Count == 0)
            window.RestoredAt = now;
        await _db.SaveChangesAsync(ct);

        if (failed.Count == 0)
            await _events.PublishAsync(
                new LockdownRestoredEvent
                {
                    BroadcasterId = window.BroadcasterId,
                    OccurredAt = _time.GetUtcNow(),
                    WindowId = window.Id,
                    Platform = window.Platform,
                    RestoredAt = AsUtc(now),
                    Restored = toRestore.Select(e => e.Control).ToList(),
                },
                ct
            );
        else if (!failed.ToHashSet().SetEquals(leftBehind))
            await _events.PublishAsync(
                new LockdownRestoreFailedEvent
                {
                    BroadcasterId = window.BroadcasterId,
                    OccurredAt = _time.GetUtcNow(),
                    WindowId = window.Id,
                    Platform = window.Platform,
                    Failed = failed,
                },
                ct
            );
    }

    // Saves the end of the window first, because the output check reads it. A window on another platform can
    // still hold the stream.
    private async Task GiveOutputBackAsync(LockdownWindowRecord window, CancellationToken ct)
    {
        await _db.SaveChangesAsync(ct);
        await ForgetSpansAsync(window.BroadcasterId, ct);
        bool isStillHeld = await WasOutputSilencedAsync(
            window.BroadcasterId,
            LockdownOutput.Widgets,
            _time.GetUtcNow(),
            ct
        );
        if (isStillHeld)
            return;

        await TellStreamAsync(
            window.BroadcasterId,
            stream => stream.RefreshAsync(window.BroadcasterId, ct)
        );
    }

    private async Task<Result> TryAsync(Func<Task<Result>> call)
    {
        try
        {
            return await call();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return Result.Failure(ex.Message, "UPSTREAM_ERROR");
        }
    }

    private static bool IsActive(LockdownWindowRecord window, DateTime now) =>
        window.EndedAt is null && window.ExpiresAt > now;

    private static string Serialize<T>(IEnumerable<T> items) =>
        JsonSerializer.Serialize(items.ToList(), Json);

    private static List<T> Deserialize<T>(string json) =>
        JsonSerializer.Deserialize<List<T>>(json, Json) ?? [];

    private static LockdownWindow ToWindow(WindowSpan span) =>
        new(
            span.Platform,
            span.Trigger,
            AsUtc(span.StartedAt),
            AsUtc(span.ExpiresAt) - AsUtc(span.StartedAt)
        );

    private static LockdownWindowStatus ToStatus(LockdownWindowRecord window) =>
        new(
            window.Id,
            window.Platform,
            window.Trigger,
            AsUtc(window.StartedAt),
            AsUtc(window.ExpiresAt),
            window.EndedAt is null ? null : AsUtc(window.EndedAt.Value),
            window.RestoredAt is null ? null : AsUtc(window.RestoredAt.Value),
            Deserialize<EngagedControl>(window.EngagedControlsJson).Select(e => e.Control).ToList(),
            Deserialize<LockdownControl>(window.UnavailableControlsJson),
            Deserialize<LockdownControl>(window.ApplyFailedControlsJson),
            Deserialize<LockdownControl>(window.RestorationFailedControlsJson)
        );

    private static DateTimeOffset AsUtc(DateTime value) =>
        new(DateTime.SpecifyKind(value, DateTimeKind.Utc));
}
