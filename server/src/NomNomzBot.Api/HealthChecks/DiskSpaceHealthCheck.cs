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

using Microsoft.Extensions.Diagnostics.HealthChecks;
using NomNomzBot.Infrastructure.Platform;

namespace NomNomzBot.Api.HealthChecks;

/// <summary>
/// Free space on the disk that holds the bot's data folder. Under <see cref="WarnBelowGb"/> free, or at
/// <see cref="WarnAtUsedPercent"/> used (when the disk size is known), it reports Degraded. The percent rule
/// catches a big disk that fills slowly, such as a growing event journal, before the free-GB rule trips.
/// Only the operator can free host disk, so the signal reaches the admin console's system health
/// panel only, never a streamer. It is never tagged <c>ready</c>: a low disk warns, it does not take the
/// instance out of rotation.
/// </summary>
public sealed class DiskSpaceHealthCheck(Func<long> freeBytes, Func<long>? totalBytes = null)
    : IHealthCheck
{
    public const long WarnBelowGb = 10;
    public const long WarnAtUsedPercent = 80;
    private const long BytesPerGb = 1024L * 1024 * 1024;

    public DiskSpaceHealthCheck()
        : this(() => DataDrive().AvailableFreeSpace, () => DataDrive().TotalSize) { }

    private static DriveInfo DataDrive() => new(SelfHostDataPaths.BaseDirectory);

    public Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default
    )
    {
        long freeBytesNow;
        long? usedPercent = null;
        try
        {
            freeBytesNow = freeBytes();
            if (totalBytes is not null)
            {
                long total = totalBytes();
                usedPercent = total > 0 ? (total - freeBytesNow) * 100 / total : null;
            }
        }
        catch (Exception ex)
            when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return Task.FromResult(
                HealthCheckResult.Degraded($"Free disk space unreadable: {ex.Message}")
            );
        }

        long freeGb = freeBytesNow / BytesPerGb;
        Dictionary<string, object> data = new() { ["freeGb"] = freeGb };
        if (usedPercent is not null)
            data["usedPercent"] = usedPercent.Value;

        if (freeGb < WarnBelowGb)
            return Task.FromResult(
                HealthCheckResult.Degraded(
                    $"Only {freeGb} GB free on the data disk. Clear old images or logs before it fills.",
                    data: data
                )
            );

        if (usedPercent >= WarnAtUsedPercent)
            return Task.FromResult(
                HealthCheckResult.Degraded(
                    $"The data disk is {usedPercent}% used (warns at {WarnAtUsedPercent}%). Clear old images or logs before it fills.",
                    data: data
                )
            );

        return Task.FromResult(
            HealthCheckResult.Healthy($"{freeGb} GB free on the data disk.", data)
        );
    }
}
