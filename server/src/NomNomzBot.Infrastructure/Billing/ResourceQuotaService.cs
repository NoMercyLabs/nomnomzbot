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
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Billing;
using NomNomzBot.Application.DTOs.Billing;
using NomNomzBot.Domain.Billing;

namespace NomNomzBot.Infrastructure.Billing;

/// <summary>
/// Resolves a limit lever from <see cref="LimitedResourceRegistry"/> and evaluates it (S-BUDGETS-a). NEAR_FREE
/// keys are checked against the registry's own safety baseline — the same value for every tenant, self-host
/// included, so a self-host deployment is never crippled below the abuse floor but also never sold headroom on
/// a free-to-serve resource. COST_DRIVING keys delegate to <see cref="IBillingTierService"/>, which already
/// resolves self-host to unlimited.
/// </summary>
public sealed class ResourceQuotaService(
    IBillingTierService tiers,
    IUsageMeteringService metering,
    IApplicationDbContext db,
    TimeProvider clock
) : IResourceQuotaService
{
    public async Task<Result<QuotaCheckDto>> CheckAsync(
        Guid broadcasterId,
        string limitKey,
        long resultingCount,
        CancellationToken ct = default
    )
    {
        if (!LimitedResourceRegistry.TryGet(limitKey, out LimitedResourceDescriptor descriptor))
            return Result.Failure<QuotaCheckDto>(
                $"'{limitKey}' is not a declared limited resource.",
                "NOT_FOUND"
            );

        // A per-tenant override (S-ADMIN-3) wins over BOTH the NEAR_FREE safety baseline and the
        // tier-resolved COST_DRIVING limit — it is the one operator-granted exception for this tenant alone,
        // never a way to reconfigure a tier. An expired or absent row falls through to normal resolution.
        Dictionary<string, long> overrides = await LiveLimitOverrides.LoadAsync(
            db,
            broadcasterId,
            clock.GetUtcNow().UtcDateTime,
            ct
        );

        long limit =
            overrides.TryGetValue(limitKey, out long overrideLimit) ? overrideLimit
            : descriptor.Class == ResourceClass.NearFree ? descriptor.SafetyBaseline
            : (await tiers.GetLimitAsync(broadcasterId, limitKey, ct)).Value;

        bool allowed = limit == -1 || resultingCount <= limit;
        long remaining = limit == -1 ? -1 : Math.Max(0, limit - resultingCount);

        return Result.Success(
            new QuotaCheckDto(allowed, limitKey, resultingCount, limit, remaining)
        );
    }

    public Task<Result<long>> GetCurrentCountAsync(
        Guid broadcasterId,
        string limitKey,
        CancellationToken ct = default
    ) =>
        limitKey switch
        {
            "custom_commands" => CountAsync(
                db.Commands.Where(c => c.BroadcasterId == broadcasterId),
                ct
            ),
            "timers" => CountAsync(db.Timers.Where(t => t.BroadcasterId == broadcasterId), ct),
            // event_responses deliberately absent (S-EVENTRESPONSE-NO-CREATE): not a declared limited
            // resource any more — rows are a fixed, seeded catalogue, never user-created.
            // Live gauges — SUM of the SizeBytes of currently-live (non-soft-deleted) rows, computed fresh on
            // every call. This is a real read of actual stored bytes, not an estimate and not an accumulated
            // counter, so a delete lowers it immediately.
            "sound_clip_storage_bytes" => SumBytesAsync(
                db.SoundClips.Where(c => c.BroadcasterId == broadcasterId).Select(c => c.SizeBytes),
                ct
            ),
            "channel_asset_storage_bytes" => SumBytesAsync(
                db.ChannelAssets.Where(a => a.BroadcasterId == broadcasterId)
                    .Select(a => a.SizeBytes),
                ct
            ),
            "response_variations_per_trigger" => MostVariationsAsync(broadcasterId, ct),
            _ => Task.FromResult(
                Result.Failure<long>(
                    $"'{limitKey}' has no single broadcaster-wide current-count source.",
                    "NOT_SUPPORTED"
                )
            ),
        };

    private static async Task<Result<long>> CountAsync<T>(
        IQueryable<T> query,
        CancellationToken ct
    ) => Result.Success((long)await query.CountAsync(ct));

    private static async Task<Result<long>> SumBytesAsync(
        IQueryable<long> sizeBytes,
        CancellationToken ct
    ) => Result.Success(await sizeBytes.SumAsync(ct));

    // The cap is per trigger, so the trigger nearest to it is the one to show. The lists are JSON columns, so
    // they are counted here and not in the database.
    private async Task<Result<long>> MostVariationsAsync(Guid broadcasterId, CancellationToken ct)
    {
        List<List<string>?> commandLists = await db
            .Commands.Where(c => c.BroadcasterId == broadcasterId)
            .Select(c => c.TemplateResponses)
            .ToListAsync(ct);
        List<List<string>> timerLists = await db
            .Timers.Where(t => t.BroadcasterId == broadcasterId)
            .Select(t => t.Messages)
            .ToListAsync(ct);

        return Result.Success(
            commandLists
                .Concat(timerLists)
                .Select(variations => (long)(variations?.Count ?? 0))
                .DefaultIfEmpty(0)
                .Max()
        );
    }

    public async Task<Result<IReadOnlyList<ResourceUsageDto>>> GetUsageReportAsync(
        Guid broadcasterId,
        CancellationToken ct = default
    )
    {
        Result<EntitlementDto> entitlement = await tiers.GetEntitlementAsync(broadcasterId, ct);
        if (entitlement.IsFailure)
            return Result.Failure<IReadOnlyList<ResourceUsageDto>>(
                entitlement.ErrorMessage,
                entitlement.ErrorCode
            );

        // A NEAR_FREE key never reaches the tier service, so its override is applied here, exactly as CheckAsync
        // enforces it; a COST_DRIVING key's override already arrives through the tier service's limits.
        Dictionary<string, long> overrides = await LiveLimitOverrides.LoadAsync(
            db,
            broadcasterId,
            clock.GetUtcNow().UtcDateTime,
            ct
        );

        List<ResourceUsageDto> report = [];
        foreach (LimitedResourceDescriptor descriptor in LimitedResourceRegistry.Resources)
        {
            if (descriptor.Class == ResourceClass.NearFree)
            {
                Result<long> countResult = await GetCurrentCountAsync(
                    broadcasterId,
                    descriptor.LimitKey,
                    ct
                );
                if (countResult.IsFailure)
                    continue; // no channel-wide aggregate for this key (e.g. per-trigger variation cap)
                report.Add(
                    new ResourceUsageDto(
                        descriptor.LimitKey,
                        descriptor.Class,
                        descriptor.DisplayName,
                        countResult.Value,
                        overrides.GetValueOrDefault(descriptor.LimitKey, descriptor.SafetyBaseline),
                        descriptor.SafetyBaseline
                    )
                );
            }
            else
            {
                // COST_DRIVING resources come in two shapes: an event-accumulated period counter (TTS
                // characters, sandbox ms — read from UsageRecord via IUsageMeteringService) or a live gauge
                // (stored bytes — a fresh SUM query, since a delete must lower usage immediately, not just stop
                // accumulating it). Try the live-gauge seam first; only a key with no gauge source falls back
                // to the period counter, and a key metered by neither truthfully reports zero.
                Result<long> gauge = await GetCurrentCountAsync(
                    broadcasterId,
                    descriptor.LimitKey,
                    ct
                );
                long limit = (
                    await tiers.GetLimitAsync(broadcasterId, descriptor.LimitKey, ct)
                ).Value;

                if (gauge.IsSuccess)
                {
                    report.Add(
                        new ResourceUsageDto(
                            descriptor.LimitKey,
                            descriptor.Class,
                            descriptor.DisplayName,
                            gauge.Value,
                            limit,
                            SafetyBaseline: 0
                        )
                    );
                }
                else if (descriptor.CountedPerMonth)
                {
                    // The check that refuses the next use, so the instance owner reads "no limit" here too.
                    QuotaCheckDto usage = (
                        await metering.CheckAsync(broadcasterId, descriptor.LimitKey, 0, ct)
                    ).Value;
                    report.Add(
                        new ResourceUsageDto(
                            descriptor.LimitKey,
                            descriptor.Class,
                            descriptor.DisplayName,
                            usage.Used,
                            usage.Limit,
                            SafetyBaseline: 0
                        )
                    );
                }
                else
                {
                    // A cap on one message (tts_max_characters): nothing adds up, so there is no use to count.
                    // The dashboard shows only its limit.
                    report.Add(
                        new ResourceUsageDto(
                            descriptor.LimitKey,
                            descriptor.Class,
                            descriptor.DisplayName,
                            CurrentCount: 0,
                            limit,
                            SafetyBaseline: 0
                        )
                    );
                }
            }
        }

        return Result.Success<IReadOnlyList<ResourceUsageDto>>(report);
    }
}
