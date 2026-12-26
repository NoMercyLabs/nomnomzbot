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
using Microsoft.Extensions.Logging;
using NomNomzBot.Domain.Identity;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Infrastructure.Billing;
using NomNomzBot.Infrastructure.Platform.Persistence;

namespace NomNomzBot.Infrastructure.Identity;

/// <summary>
/// Removes for good every channel whose restore window is over: one channel per transaction, only rows of
/// that channel, and never a channel that was brought back. See <see cref="ChannelPurgeTables"/>.
/// </summary>
internal sealed class ChannelPurgeService(
    AppDbContext db,
    ChannelFiles files,
    TimeProvider timeProvider,
    ILogger<ChannelPurgeService> logger
)
{
    // A channel with years of chat takes longer than the default 30 seconds of one statement.
    private static readonly TimeSpan StatementTimeout = TimeSpan.FromMinutes(10);

    private sealed record DueChannel(Guid Id, string Provider, string ExternalChannelId);

    /// <summary>Purges every due channel and returns how many are gone. A failure leaves that channel whole.</summary>
    public async Task<int> PurgeDueAsync(CancellationToken ct)
    {
        db.Database.SetCommandTimeout(StatementTimeout);
        DateTime cutoff = ChannelDeletionPolicy.DeletedBefore(Now);
        List<DueChannel> due = await db
            .Channels.IgnoreQueryFilters()
            .Where(channel => channel.DeletedAt <= cutoff)
            .OrderBy(channel => channel.DeletedAt)
            .Select(channel => new DueChannel(
                channel.Id,
                channel.Provider,
                channel.ExternalChannelId
            ))
            .ToListAsync(ct);

        int purged = 0;
        foreach (DueChannel channel in due)
            if (await TryPurgeAsync(channel, cutoff, ct))
                purged++;
        await DeleteFilesAsync(ct);
        return purged;
    }

    private DateTime Now => timeProvider.GetUtcNow().UtcDateTime;

    private async Task<bool> TryPurgeAsync(
        DueChannel channel,
        DateTime cutoff,
        CancellationToken ct
    )
    {
        string table = ChannelPurgeTables.Channels;
        try
        {
            string? outcome = await db.ExecuteInTransactionAsync(
                async token =>
                {
                    db.ChangeTracker.Clear();
                    if (!await ClaimAsync(channel.Id, cutoff, token))
                        return null;
                    if (
                        await db.RunningPaidPlans()
                            .AnyAsync(plan => plan.BroadcasterId == channel.Id, token)
                    )
                        return ChannelPurgeAudit.PaidPlanRunning;

                    IReadOnlyList<ChannelPurgeStep> steps = ChannelPurgeTables.InDeleteOrder(
                        db.Model
                    );
                    string? twitchId = await TwitchIdOfAsync(channel.Id, token);
                    ChannelPurgeRows rows = new(db, steps, channel.Id, twitchId);
                    Dictionary<string, int> removed = [];
                    List<Guid> erased = await KeptPlatformIds.WaitingForAsync(
                        db,
                        channel.Id,
                        token
                    );
                    foreach (ChannelPurgeStep step in steps)
                    {
                        table = step.Table.Table;
                        int count = await rows.DeleteAsync(step, token);
                        if (count > 0)
                            removed[table] = count;
                    }
                    table = "UserIdentities";
                    await KeptPlatformIds.ReleaseAsync(db, erased, Now, token);
                    await WriteAuditAsync(channel, ChannelPurgeAudit.Completed, removed, token);
                    return ChannelPurgeAudit.Completed;
                },
                ct,
                shouldCommit: result => result != ChannelPurgeAudit.PaidPlanRunning
            );
            if (outcome == ChannelPurgeAudit.PaidPlanRunning)
                await RefuseForPaidPlanAsync(channel, ct);
            return outcome == ChannelPurgeAudit.Completed;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(
                ex,
                "Deleted channel {ChannelId} is not purged: {Table} failed. Nothing of it was removed; the next run tries again.",
                channel.Id,
                table
            );
            db.ChangeTracker.Clear();
            await WriteAuditAsync(channel, ChannelPurgeAudit.Failed, new() { [table] = 0 }, ct);
            return false;
        }
    }

    // Without the row nobody finds the plan at Stripe again, and it keeps charging.
    private async Task RefuseForPaidPlanAsync(DueChannel channel, CancellationToken ct)
    {
        logger.LogError(
            "Deleted channel {ChannelId} is not purged: its paid plan still runs. Cancel the plan in Stripe; the next run tries again.",
            channel.Id
        );
        await WriteAuditAsync(channel, ChannelPurgeAudit.PaidPlanRunning, [], ct);
    }

    // The write locks the row until the transaction ends. A restore that came first leaves nothing to claim;
    // a restore that comes later finds no row.
    private async Task<bool> ClaimAsync(Guid channelId, DateTime cutoff, CancellationToken ct) =>
        await db
            .Channels.IgnoreQueryFilters()
            .Where(channel => channel.Id == channelId && channel.DeletedAt <= cutoff)
            .ExecuteUpdateAsync(row => row.SetProperty(channel => channel.Enabled, false), ct) == 1;

    // Read after the claim: a sign-in can free the Twitch id for a fresh channel until then.
    private Task<string?> TwitchIdOfAsync(Guid channelId, CancellationToken ct) =>
        db
            .Channels.IgnoreQueryFilters()
            .Where(channel => channel.Id == channelId)
            .Select(channel => channel.TwitchChannelId)
            .SingleAsync(ct);

    private async Task WriteAuditAsync(
        DueChannel channel,
        string outcome,
        Dictionary<string, int> rowsPerTable,
        CancellationToken ct
    )
    {
        db.ComplianceAuditLogs.Add(
            new()
            {
                RequestType = ChannelPurgeAudit.RequestType,
                SubjectIdHash = ChannelPurgeAudit.HashOf(
                    channel.Provider,
                    channel.ExternalChannelId
                ),
                BroadcasterId = channel.Id,
                RequestedBy = "system",
                TablesAffected = [.. rowsPerTable.Select(entry => $"{entry.Key}: {entry.Value}")],
                RowsAffected = rowsPerTable.Values.Sum(),
                Outcome = outcome,
                CompletedAt = Now,
                CreatedAt = Now,
            }
        );
        await db.SaveChangesAsync(ct);
    }

    // Every purged channel is looked at again, so a file that was in use goes on a later run.
    private async Task DeleteFilesAsync(CancellationToken ct)
    {
        foreach (ComplianceAuditLog purge in await db.CompletedPurges().ToListAsync(ct))
        {
            try
            {
                files.Delete(purge.BroadcasterId!.Value);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                logger.LogError(
                    ex,
                    "The files of purged channel {ChannelId} are still on disk; the next run tries again.",
                    purge.BroadcasterId
                );
            }
        }
    }
}
