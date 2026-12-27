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
using NomNomzBot.Application.Chat;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Domain.Chat.Events;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Moderation.Entities;
using NomNomzBot.Domain.Moderation.Events;
using NomNomzBot.Domain.Moderation.RaidDefence;
using NomNomzBot.Domain.Moderation.SpamDefense;
using NomNomzBot.Domain.Platform.Events;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Domain.Stream.Events;
using NomNomzBot.Infrastructure.Platform.Persistence;

namespace NomNomzBot.Infrastructure.Moderation.RaidDefence;

/// <inheritdoc cref="IRaidDefenceService" />
public sealed class RaidDefenceService(
    AppDbContext db,
    RaidDefenceActions actions,
    RaidObservationWindow windows,
    ISpamDefenseService spamDefense,
    IEventBus bus,
    TimeProvider time
) : IRaidDefenceService
{
    private const string ConfigDomain = "raid-waves";
    private const int SampleLength = 500;
    private static readonly TimeSpan BurstWindow = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan HostileRecheck = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan SettingsCache = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan KeepLines = TimeSpan.FromMinutes(15);

    public async Task OpenForRaidAsync(RaidEvent raid, CancellationToken ct = default)
    {
        RaidChannelWindow window = windows.For(raid.BroadcasterId);
        await window.Gate.WaitAsync(ct);
        try
        {
            RaidDefenceSettings settings = await SettingsAsync(window, raid.BroadcasterId, ct);
            if (!settings.Enabled)
                return;

            await EnsureWaveLoadedAsync(window, raid.BroadcasterId, ct);
            if (window.WaveId is not null)
                return;

            RaidWave wave = new()
            {
                BroadcasterId = raid.BroadcasterId,
                Provider = AuthEnums.Platform.Twitch,
                OpenedAt = raid.OccurredAt.UtcDateTime,
                Trigger = RaidWaveTriggers.Raid,
                State = RaidWaveStates.Watching,
            };
            db.RaidWaves.Add(wave);
            await db.SaveChangesAsync(ct);

            window.ForgetWave();
            window.WaveLoaded = true;
            window.WaveId = wave.Id;
            window.WaveOpenedAt = wave.OpenedAt;
            await PublishChangedAsync(raid.BroadcasterId, wave.Id, "created", ct);
        }
        finally
        {
            window.Gate.Release();
        }
    }

    public async Task ObserveChatAsync(
        ChatMessageReceivedEvent message,
        CancellationToken ct = default
    )
    {
        if (message.BroadcasterId == Guid.Empty || message.Provider != AuthEnums.Platform.Twitch)
            return;

        RaidChannelWindow window = windows.For(message.BroadcasterId);
        await window.Gate.WaitAsync(ct);
        try
        {
            RaidDefenceSettings settings = await SettingsAsync(window, message.BroadcasterId, ct);
            if (!settings.Enabled)
                return;

            await EnsureWaveLoadedAsync(window, message.BroadcasterId, ct);
            if (window.WaveId is null && !settings.BurstOpensWave)
                return;

            DateTime now = time.GetUtcNow().UtcDateTime;
            DateTime from = window.WaveOpenedAt ?? now - BurstWindow;
            bool known = await IsKnownAsync(window, message, from, ct);
            window.Lines.Add(
                new(now, new(message.UserId, message.UserLogin, message.Message, known))
            );
            window.Trim(now - KeepLines);
            if (known)
                return;

            IReadOnlyList<RaidMarkedStranger> marked = await JudgeAsync(window, from, now, ct);
            if (marked.Count > 0)
                await RecordAsync(window, message, marked, from, now, ct);
        }
        finally
        {
            window.Gate.Release();
        }
    }

    public async Task<Result<int>> ReleaseAllAsync(
        Guid broadcasterId,
        Guid waveId,
        string releasedBy,
        CancellationToken ct = default
    )
    {
        RaidChannelWindow window = windows.For(broadcasterId);
        await window.Gate.WaitAsync(ct);
        try
        {
            RaidWave? wave = await LoadWaveAsync(broadcasterId, waveId, ct);
            if (wave is null)
                return Result.Failure<int>("Wave not found.", "NOT_FOUND");

            int released = 0;
            foreach (RaidWaveMember member in wave.Members.Where(m => m.ReleasedAt is null))
                if (await ReleaseMemberAsync(broadcasterId, member, releasedBy, ct))
                    released++;

            bool allReleased = wave.Members.All(m => m.ReleasedAt is not null);
            if (allReleased)
            {
                wave.State = RaidWaveStates.Released;
                wave.DecidedBy = releasedBy;
                wave.ClosedAt = time.GetUtcNow().UtcDateTime;
                await StopBotShieldAsync(wave, broadcasterId, ct);
            }

            await db.SaveChangesAsync(ct);
            window.ForgetWave();
            await PublishChangedAsync(broadcasterId, wave.Id, "updated", ct);

            return allReleased switch
            {
                true => Result.Success(released),
                false => Result.Failure<int>(
                    "Twitch did not lift every restriction. Release again to retry.",
                    "SERVICE_UNAVAILABLE"
                ),
            };
        }
        finally
        {
            window.Gate.Release();
        }
    }

    public async Task<Result> ReleaseAsync(
        Guid broadcasterId,
        Guid waveId,
        string platformUserId,
        string releasedBy,
        CancellationToken ct = default
    )
    {
        RaidChannelWindow window = windows.For(broadcasterId);
        await window.Gate.WaitAsync(ct);
        try
        {
            RaidWave? wave = await LoadWaveAsync(broadcasterId, waveId, ct);
            RaidWaveMember? member = wave?.Members.FirstOrDefault(m =>
                m.PlatformUserId == platformUserId && m.ReleasedAt is null
            );
            if (member is null)
                return Result.Failure("Member not found.", "NOT_FOUND");

            bool lifted = await ReleaseMemberAsync(broadcasterId, member, releasedBy, ct);
            await db.SaveChangesAsync(ct);
            window.ForgetWave();
            await PublishChangedAsync(broadcasterId, waveId, "updated", ct);

            return lifted switch
            {
                true => Result.Success(),
                false => Result.Failure(
                    "Twitch did not lift the restriction.",
                    "SERVICE_UNAVAILABLE"
                ),
            };
        }
        finally
        {
            window.Gate.Release();
        }
    }

    public async Task<int> ReleaseLiftedAsync(
        Guid broadcasterId,
        string platformUserId,
        string lowTrustStatus,
        string releasedBy,
        CancellationToken ct = default
    )
    {
        string status = LowTrustStatuses.Normalize(lowTrustStatus);
        if (status == LowTrustStatuses.Restricted)
            return 0;

        // Monitoring lifts a restriction Twitch had accepted. For a stranger Twitch never restricted it is no
        // release: only a cleared flag is.
        bool cleared = status == LowTrustStatuses.None;
        RaidChannelWindow window = windows.For(broadcasterId);
        await window.Gate.WaitAsync(ct);
        try
        {
            List<RaidWaveMember> lifted = await db
                .RaidWaveMembers.Where(m =>
                    m.PlatformUserId == platformUserId
                    && m.ReleasedAt == null
                    && m.Wave!.BroadcasterId == broadcasterId
                    && (cleared || m.RestrictApplied)
                )
                .ToListAsync(ct);
            if (lifted.Count == 0)
                return 0;

            foreach (RaidWaveMember member in lifted)
                MarkReleased(member, releasedBy);
            await db.SaveChangesAsync(ct);

            foreach (Guid waveId in lifted.Select(m => m.WaveId).Distinct())
                await PublishChangedAsync(broadcasterId, waveId, "updated", ct);
            return lifted.Count;
        }
        finally
        {
            window.Gate.Release();
        }
    }

    public async Task<int> CloseQuietWavesAsync(CancellationToken ct = default)
    {
        DateTime now = time.GetUtcNow().UtcDateTime;
        List<RaidWave> open = await db
            .RaidWaves.IgnoreQueryFilters()
            .Where(w => w.State == RaidWaveStates.Watching || w.State == RaidWaveStates.Suspected)
            .ToListAsync(ct);

        int closed = 0;
        foreach (RaidWave wave in open)
        {
            RaidDefenceSettings settings = await ReadSettingsAsync(wave.BroadcasterId, ct);
            if (!IsQuiet(wave, settings, now))
                continue;

            wave.State = RaidWaveStates.Closed;
            wave.ClosedAt = now;
            await StopBotShieldAsync(wave, wave.BroadcasterId, ct);
            await db.SaveChangesAsync(ct);
            windows.For(wave.BroadcasterId).ForgetWave();
            await PublishChangedAsync(wave.BroadcasterId, wave.Id, "updated", ct);
            closed++;
        }

        return closed;
    }

    private static bool IsQuiet(RaidWave wave, RaidDefenceSettings settings, DateTime now) =>
        wave.State switch
        {
            RaidWaveStates.Suspected => now - (wave.LastMarkedAt ?? wave.OpenedAt)
                >= TimeSpan.FromMinutes(settings.QuietCloseMinutes),
            _ => now - wave.OpenedAt >= TimeSpan.FromMinutes(settings.WatchMinutes),
        };

    /// <summary>
    /// Stores the marked strangers and warns. Unless the channel is watch-only, it also silences them on every
    /// output, restricts them on Twitch and turns Shield Mode on.
    /// </summary>
    private async Task RecordAsync(
        RaidChannelWindow window,
        ChatMessageReceivedEvent message,
        IReadOnlyList<RaidMarkedStranger> marked,
        DateTime from,
        DateTime now,
        CancellationToken ct
    )
    {
        Guid broadcasterId = message.BroadcasterId;
        RaidWave? wave = null;
        if (window.WaveId is Guid id)
            wave = await LoadWaveAsync(broadcasterId, id, ct);

        HashSet<string> already = wave?.Members.Select(m => m.PlatformUserId).ToHashSet() ?? [];
        List<RaidMarkedStranger> fresh = marked.Where(m => already.Add(m.UserId)).ToList();
        if (fresh.Count == 0)
        {
            await KeepOpenWhileMarkedWriteAsync(wave, message.UserId, now, ct);
            return;
        }

        // Read again right before acting: a streamer who just chose watch-only must not wait for the cache.
        RaidDefenceSettings settings = await RefreshSettingsAsync(window, broadcasterId, now, ct);
        if (!settings.Enabled)
            return;

        bool becameSuspected = wave?.State != RaidWaveStates.Suspected;
        if (wave is null)
        {
            wave = new()
            {
                BroadcasterId = broadcasterId,
                Provider = AuthEnums.Platform.Twitch,
                OpenedAt = window.Lines.Where(l => l.At >= from).Min(l => l.At),
                Trigger = RaidWaveTriggers.Burst,
            };
            db.RaidWaves.Add(wave);
        }

        wave.State = RaidWaveStates.Suspected;
        wave.LastMarkedAt = now;

        List<RaidWaveMember> added = fresh.Select(m => ToMember(wave, m, now)).ToList();
        if (settings.WatchOnly)
            added.ForEach(m => MarkReleased(m, RaidWaveMember.WatchOnly));
        db.RaidWaveMembers.AddRange(added);

        // The silence is stored before Twitch is asked, so it holds even when the restrict call fails.
        await db.SaveChangesAsync(ct);
        window.WaveLoaded = true;
        window.WaveId = wave.Id;
        window.WaveOpenedAt = wave.OpenedAt;

        if (!settings.WatchOnly)
            foreach (RaidWaveMember member in added)
                member.RestrictApplied = await actions.RestrictAsync(
                    window,
                    broadcasterId,
                    wave.Id,
                    member.PlatformUserId,
                    ct
                );

        if (becameSuspected)
            await bus.PublishAsync(
                new RaidWaveSuspectedEvent
                {
                    BroadcasterId = broadcasterId,
                    WaveId = wave.Id,
                    Trigger = wave.Trigger,
                },
                ct
            );
        if (becameSuspected && settings is { ShieldAuto: true, WatchOnly: false })
            wave.ShieldStartedByBot = await actions.StartShieldAsync(
                window,
                broadcasterId,
                wave.Id,
                ct
            );

        await db.SaveChangesAsync(ct);
        await PublishChangedAsync(broadcasterId, wave.Id, "updated", ct);
    }

    // A line from anyone else must not move the quiet-close timer, or ordinary chat keeps Shield Mode on. A
    // stranger a person released is ordinary chat too.
    private async Task KeepOpenWhileMarkedWriteAsync(
        RaidWave? wave,
        string platformUserId,
        DateTime now,
        CancellationToken ct
    )
    {
        bool stillWriting =
            wave?.Members.Any(m =>
                m.PlatformUserId == platformUserId
                && (m.ReleasedAt is null || m.ReleasedBy == RaidWaveMember.WatchOnly)
            ) ?? false;
        if (wave is null || !stillWriting)
            return;

        wave.LastMarkedAt = now;
        await db.SaveChangesAsync(ct);
    }

    private static RaidWaveMember ToMember(
        RaidWave wave,
        RaidMarkedStranger marked,
        DateTime now
    ) =>
        new()
        {
            WaveId = wave.Id,
            PlatformUserId = marked.UserId,
            Login = marked.Login,
            Mark = marked.Mark,
            Sample =
                marked.Sample.Length > SampleLength ? marked.Sample[..SampleLength] : marked.Sample,
            SilencedAt = now,
        };

    private async Task<bool> ReleaseMemberAsync(
        Guid broadcasterId,
        RaidWaveMember member,
        string releasedBy,
        CancellationToken ct
    )
    {
        bool lifted =
            !member.RestrictApplied
            || await actions.LiftAsync(broadcasterId, member.PlatformUserId, ct);
        if (!lifted)
            return false;

        MarkReleased(member, releasedBy);
        return true;
    }

    private void MarkReleased(RaidWaveMember member, string releasedBy)
    {
        member.ReleasedAt = time.GetUtcNow().UtcDateTime;
        member.ReleasedBy = releasedBy;
    }

    private async Task StopBotShieldAsync(RaidWave wave, Guid broadcasterId, CancellationToken ct)
    {
        if (!wave.ShieldStartedByBot)
            return;

        if (await actions.StopShieldAsync(broadcasterId, ct))
            wave.ShieldStartedByBot = false;
    }

    private async Task<IReadOnlyList<RaidMarkedStranger>> JudgeAsync(
        RaidChannelWindow window,
        DateTime from,
        DateTime now,
        CancellationToken ct
    )
    {
        List<RaidObservation> slice = window
            .Lines.Where(l => l.At >= from)
            .Select(l => l.Line)
            .ToList();
        IReadOnlyList<RaidMarkedStranger> marked = RaidWaveJudge.Judge(slice, window.Hostile);
        if (marked.Count > 0 || window.WaveId is null || window.Hostile)
            return marked;

        if (now - window.HostileCheckedAt < HostileRecheck)
            return marked;

        window.HostileCheckedAt = now;
        window.Hostile = await RaiderIsHostileAsync(window, ct);
        return window.Hostile ? RaidWaveJudge.Judge(slice, true) : marked;
    }

    private Task<bool> RaiderIsHostileAsync(RaidChannelWindow window, CancellationToken ct) =>
        db.RaidAssessments.AnyAsync(
            a =>
                a.OccurredAt >= window.WaveOpenedAt!.Value.AddMinutes(-1)
                && a.Verdict == RaidVerdicts.Hostile
                && db.RaidWaves.Any(w =>
                    w.Id == window.WaveId && w.BroadcasterId == a.BroadcasterId
                ),
            ct
        );

    private async Task<bool> IsKnownAsync(
        RaidChannelWindow window,
        ChatMessageReceivedEvent message,
        DateTime before,
        CancellationToken ct
    )
    {
        if (window.Known.TryGetValue(message.UserId, out bool cached))
            return cached;

        bool known =
            message.IsBroadcaster
            || message.IsModerator
            || message.IsVip
            || message.IsSubscriber
            || await db
                .ChatMessages.IgnoreQueryFilters()
                .WrittenByPeople()
                .AnyAsync(
                    m =>
                        m.BroadcasterId == message.BroadcasterId
                        && m.UserId == message.UserId
                        && m.CreatedAt < before,
                    ct
                );
        window.Known[message.UserId] = known;
        return known;
    }

    private async Task EnsureWaveLoadedAsync(
        RaidChannelWindow window,
        Guid broadcasterId,
        CancellationToken ct
    )
    {
        if (window.WaveLoaded)
            return;

        RaidWave? wave = await db
            .RaidWaves.AsNoTracking()
            .Where(w =>
                w.BroadcasterId == broadcasterId
                && (w.State == RaidWaveStates.Watching || w.State == RaidWaveStates.Suspected)
            )
            .OrderByDescending(w => w.OpenedAt)
            .FirstOrDefaultAsync(ct);
        window.WaveLoaded = true;
        window.WaveId = wave?.Id;
        window.WaveOpenedAt = wave?.OpenedAt;
    }

    private Task<RaidWave?> LoadWaveAsync(Guid broadcasterId, Guid waveId, CancellationToken ct) =>
        db
            .RaidWaves.Include(w => w.Members)
            .FirstOrDefaultAsync(w => w.Id == waveId && w.BroadcasterId == broadcasterId, ct);

    private async Task<RaidDefenceSettings> SettingsAsync(
        RaidChannelWindow window,
        Guid broadcasterId,
        CancellationToken ct
    )
    {
        DateTime now = time.GetUtcNow().UtcDateTime;
        if (window.Settings is not null && now - window.SettingsLoadedAt < SettingsCache)
            return window.Settings;

        return await RefreshSettingsAsync(window, broadcasterId, now, ct);
    }

    private async Task<RaidDefenceSettings> RefreshSettingsAsync(
        RaidChannelWindow window,
        Guid broadcasterId,
        DateTime now,
        CancellationToken ct
    )
    {
        RaidDefenceSettings settings = await ReadSettingsAsync(broadcasterId, ct);
        window.Settings = settings;
        window.SettingsLoadedAt = now;
        return settings;
    }

    private async Task<RaidDefenceSettings> ReadSettingsAsync(
        Guid broadcasterId,
        CancellationToken ct
    )
    {
        SpamDefensePolicy policy =
            await db
                .SpamDefensePolicies.AsNoTracking()
                .FirstOrDefaultAsync(p => p.BroadcasterId == broadcasterId, ct)
            ?? new SpamDefensePolicy();
        SpamDefenseSettings spam = await spamDefense.GetSettingsAsync(broadcasterId, ct);
        bool watchOnly =
            spam.DryRun || await SpamObservationWindow.IsActiveAsync(db, time, broadcasterId, ct);
        return new(
            policy.RaidDefenceEnabled && spam.IsEnabled,
            watchOnly,
            policy.RaidDefenceShieldAuto,
            policy.RaidDefenceBurstOpensWave,
            policy.RaidDefenceWatchMinutes,
            policy.RaidDefenceQuietCloseMinutes
        );
    }

    private Task PublishChangedAsync(
        Guid broadcasterId,
        Guid waveId,
        string action,
        CancellationToken ct
    ) =>
        bus.PublishAsync(
            new ChannelConfigChangedEvent
            {
                BroadcasterId = broadcasterId,
                Domain = ConfigDomain,
                EntityId = waveId.ToString(),
                Action = action,
            },
            ct
        );
}
