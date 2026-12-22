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
using NomNomzBot.Application.Contracts.Twitch.WebApi;
using NomNomzBot.Application.Notifications.Services;
using NomNomzBot.Domain.Chat.Entities;

namespace NomNomzBot.Infrastructure.Twitch.WebApi;

/// <inheritdoc />
public sealed class TwitchWebCapabilityHealthStore(
    IApplicationDbContext db,
    IActionRequiredChangeNotifier inbox,
    TimeProvider clock
) : ITwitchWebCapabilityHealth
{
    public static readonly TimeSpan FirstRecheck = TimeSpan.FromMinutes(15);
    public static readonly TimeSpan LongestRecheck = TimeSpan.FromHours(1);

    // A new token is the only fix for these two; a read-only probe can never prove them gone.
    private static readonly HashSet<string> NoTimedRecheck = new(StringComparer.Ordinal)
    {
        TwitchWebBrokenReasons.SignInEnded,
        TwitchWebBrokenReasons.BrowserCheck,
    };

    public async Task<IReadOnlyList<TwitchWebCapabilityDto>> ListAsync(
        Guid broadcasterId,
        CancellationToken cancellationToken = default
    )
    {
        Dictionary<string, TwitchWebCapabilityState> rows = await db
            .TwitchWebCapabilityStates.AsNoTracking()
            .Where(row => row.BroadcasterId == broadcasterId)
            .ToDictionaryAsync(row => row.Capability, StringComparer.Ordinal, cancellationToken);

        return [.. TwitchWebCapabilities.All.Select(capability => ToDto(capability, rows))];
    }

    public async Task RecordWorkingAsync(
        Guid broadcasterId,
        string capability,
        CancellationToken cancellationToken = default
    )
    {
        TwitchWebCapabilityState row = await RowAsync(broadcasterId, capability, cancellationToken);
        bool changed = row.State != TwitchWebHealthStates.Working;

        row.State = TwitchWebHealthStates.Working;
        row.Reason = null;
        row.NextCheckAt = null;
        row.FailedChecks = 0;
        if (changed)
            row.ChangedAt = clock.GetUtcNow().UtcDateTime;

        await SaveAsync(broadcasterId, changed, cancellationToken);
    }

    public async Task RecordBrokenAsync(
        Guid broadcasterId,
        string capability,
        string reason,
        CancellationToken cancellationToken = default
    )
    {
        TwitchWebCapabilityState row = await RowAsync(broadcasterId, capability, cancellationToken);
        DateTime now = clock.GetUtcNow().UtcDateTime;
        bool wasBroken = row.State == TwitchWebHealthStates.Broken;
        bool changed = !wasBroken || row.Reason != reason;

        row.FailedChecks = wasBroken switch
        {
            true => row.FailedChecks + 1,
            false => 1,
        };
        row.State = TwitchWebHealthStates.Broken;
        row.Reason = reason;
        row.NextCheckAt = NoTimedRecheck.Contains(reason) switch
        {
            true => null,
            false => now + Backoff(row.FailedChecks),
        };
        if (changed)
            row.ChangedAt = now;

        await SaveAsync(broadcasterId, changed, cancellationToken);
    }

    public async Task ResetAsync(Guid broadcasterId, CancellationToken cancellationToken = default)
    {
        List<TwitchWebCapabilityState> rows = await db
            .TwitchWebCapabilityStates.Where(row => row.BroadcasterId == broadcasterId)
            .ToListAsync(cancellationToken);
        db.TwitchWebCapabilityStates.RemoveRange(rows);

        await SaveAsync(broadcasterId, rows.Count > 0, cancellationToken);
    }

    public async Task<IReadOnlyList<TwitchWebDueCheck>> ListDueChecksAsync(
        CancellationToken cancellationToken = default
    )
    {
        DateTime now = clock.GetUtcNow().UtcDateTime;
        return await db
            .TwitchWebCapabilityStates.AsNoTracking()
            .Where(row => row.State == TwitchWebHealthStates.Broken && row.NextCheckAt <= now)
            .Select(row => new TwitchWebDueCheck(row.BroadcasterId, row.Capability))
            .ToListAsync(cancellationToken);
    }

    /// <summary>15 minutes after the first failure, doubling per failure, at most an hour.</summary>
    public static TimeSpan Backoff(int failedChecks)
    {
        TimeSpan wait = FirstRecheck * Math.Pow(2, Math.Min(failedChecks - 1, 3));
        return wait < LongestRecheck ? wait : LongestRecheck;
    }

    private static TwitchWebCapabilityDto ToDto(
        string capability,
        Dictionary<string, TwitchWebCapabilityState> rows
    )
    {
        if (!rows.TryGetValue(capability, out TwitchWebCapabilityState? row))
            return new(capability, TwitchWebHealthStates.Unknown, Reason: null, ChangedAt: null);

        return new(capability, row.State, row.Reason, row.ChangedAt);
    }

    private async Task<TwitchWebCapabilityState> RowAsync(
        Guid broadcasterId,
        string capability,
        CancellationToken cancellationToken
    )
    {
        TwitchWebCapabilityState? row = await db.TwitchWebCapabilityStates.FirstOrDefaultAsync(
            existing =>
                existing.BroadcasterId == broadcasterId && existing.Capability == capability,
            cancellationToken
        );
        if (row is not null)
            return row;

        row = new()
        {
            BroadcasterId = broadcasterId,
            Capability = capability,
            State = TwitchWebHealthStates.Unknown,
        };
        db.TwitchWebCapabilityStates.Add(row);
        return row;
    }

    private async Task SaveAsync(
        Guid broadcasterId,
        bool changed,
        CancellationToken cancellationToken
    )
    {
        await db.SaveChangesAsync(cancellationToken);
        if (changed)
            inbox.NotifyChanged(broadcasterId);
    }
}
