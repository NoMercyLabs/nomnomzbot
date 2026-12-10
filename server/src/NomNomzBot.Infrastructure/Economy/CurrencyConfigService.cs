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
using Newtonsoft.Json;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.DTOs.Economy;
using NomNomzBot.Application.Economy.Services;
using NomNomzBot.Domain.Economy.Entities;
using NomNomzBot.Domain.Economy.Enums;
using NomNomzBot.Domain.Platform.Events;
using NomNomzBot.Domain.Platform.Interfaces;

namespace NomNomzBot.Infrastructure.Economy;

/// <summary>
/// Currency definition + earning rules (economy.md §3.1). Pure CRUD with validation — no ledger effect.
/// </summary>
public sealed class CurrencyConfigService(
    IApplicationDbContext db,
    TimeProvider clock,
    IEventBus eventBus
) : ICurrencyConfigService
{
    public async Task<Result<CurrencyConfigDto>> GetConfigAsync(
        Guid broadcasterId,
        CancellationToken ct = default
    )
    {
        CurrencyConfig? config = await db.CurrencyConfigs.FirstOrDefaultAsync(
            c => c.BroadcasterId == broadcasterId,
            ct
        );
        // A channel with no saved row reads the defaults; nothing is written until the first upsert.
        return Result.Success(
            ToDto(config ?? new() { BroadcasterId = broadcasterId, Id = Guid.Empty })
        );
    }

    public async Task<Result<CurrencyConfigDto>> UpsertConfigAsync(
        Guid broadcasterId,
        UpsertCurrencyConfigRequest request,
        CancellationToken ct = default
    )
    {
        if (string.IsNullOrWhiteSpace(request.CurrencyName))
            return Result.Failure<CurrencyConfigDto>(
                "Currency name is required.",
                "VALIDATION_FAILED"
            );
        if (request.StartingBalance < 0)
            return Result.Failure<CurrencyConfigDto>(
                "Starting balance cannot be negative.",
                "VALIDATION_FAILED"
            );
        if (request.DecimalPlaces is < 0 or > CurrencyConfigDefaults.MaxDecimalPlaces)
            return Result.Failure<CurrencyConfigDto>(
                $"Decimal places must be between 0 and {CurrencyConfigDefaults.MaxDecimalPlaces}.",
                "VALIDATION_FAILED"
            );
        if (request.MaxBalance is { } max && max < request.StartingBalance)
            return Result.Failure<CurrencyConfigDto>(
                "Max balance must be at least the starting balance.",
                "VALIDATION_FAILED"
            );

        CurrencyConfig? config = await db.CurrencyConfigs.FirstOrDefaultAsync(
            c => c.BroadcasterId == broadcasterId,
            ct
        );
        bool isNew = config is null;
        if (config is null)
        {
            config = new() { BroadcasterId = broadcasterId };
            db.CurrencyConfigs.Add(config);
        }
        config.CurrencyName = request.CurrencyName;
        config.CurrencyNamePlural = request.CurrencyNamePlural;
        config.IconUrl = request.IconUrl;
        config.IsEnabled = request.IsEnabled;
        config.StartingBalance = request.StartingBalance;
        config.MaxBalance = request.MaxBalance;
        config.DecimalPlaces = request.DecimalPlaces;
        await db.SaveChangesAsync(ct);
        await eventBus.PublishAsync(
            new ChannelConfigChangedEvent
            {
                BroadcasterId = broadcasterId,
                Domain = "economy-config",
                EntityId = config.Id.ToString(),
                Action = isNew ? "created" : "updated",
            },
            ct
        );

        return Result.Success(ToDto(config));
    }

    public async Task<Result<IReadOnlyList<EarningRuleDto>>> ListEarningRulesAsync(
        Guid broadcasterId,
        CancellationToken ct = default
    )
    {
        List<EarningRule> rules = await db
            .EarningRules.Where(r => r.BroadcasterId == broadcasterId && r.DeletedAt == null)
            .OrderBy(r => r.Source)
            .ToListAsync(ct);
        return Result.Success<IReadOnlyList<EarningRuleDto>>([.. rules.Select(ToDto)]);
    }

    public async Task<Result<EarningRuleDto>> UpsertEarningRuleAsync(
        Guid broadcasterId,
        UpsertEarningRuleRequest request,
        CancellationToken ct = default
    )
    {
        if (!Enum.TryParse(request.Source, ignoreCase: true, out EarningSource source))
            return Result.Failure<EarningRuleDto>(
                $"Unknown earning source '{request.Source}'.",
                "VALIDATION_FAILED"
            );
        if (request.Rate < 0 || request.PerWindowCap < 0 || request.PerStreamCap < 0)
            return Result.Failure<EarningRuleDto>(
                "Rate and caps cannot be negative.",
                "VALIDATION_FAILED"
            );

        EarningRule? rule = await db.EarningRules.FirstOrDefaultAsync(
            r => r.BroadcasterId == broadcasterId && r.Source == source && r.DeletedAt == null,
            ct
        );
        bool isNew = rule is null;
        if (rule is null)
        {
            rule = new() { BroadcasterId = broadcasterId, Source = source };
            db.EarningRules.Add(rule);
        }
        rule.IsEnabled = request.IsEnabled;
        rule.Rate = request.Rate;
        rule.UnitWindowSeconds = request.UnitWindowSeconds;
        rule.PerWindowCap = request.PerWindowCap;
        rule.PerStreamCap = request.PerStreamCap;
        rule.MinRoleLevel = request.MinRoleLevel;
        rule.BonusConfigJson = (request.BonusConfig is null) switch
        {
            true => null,
            false => JsonConvert.SerializeObject(request.BonusConfig),
        };
        await db.SaveChangesAsync(ct);
        await eventBus.PublishAsync(
            new ChannelConfigChangedEvent
            {
                BroadcasterId = broadcasterId,
                Domain = "earning-rules",
                EntityId = rule.Id.ToString(),
                Action = isNew ? "created" : "updated",
            },
            ct
        );

        return Result.Success(ToDto(rule));
    }

    public async Task<Result> DeleteEarningRuleAsync(
        Guid broadcasterId,
        Guid ruleId,
        CancellationToken ct = default
    )
    {
        EarningRule? rule = await db.EarningRules.FirstOrDefaultAsync(
            r => r.BroadcasterId == broadcasterId && r.Id == ruleId && r.DeletedAt == null,
            ct
        );
        if (rule is null)
            return Result.Failure("Earning rule not found.", "NOT_FOUND");

        rule.DeletedAt = clock.GetUtcNow().UtcDateTime;
        await db.SaveChangesAsync(ct);
        await eventBus.PublishAsync(
            new ChannelConfigChangedEvent
            {
                BroadcasterId = broadcasterId,
                Domain = "earning-rules",
                EntityId = rule.Id.ToString(),
                Action = "deleted",
            },
            ct
        );
        return Result.Success();
    }

    private static CurrencyConfigDto ToDto(CurrencyConfig c) =>
        new(
            c.Id,
            c.BroadcasterId,
            c.CurrencyName,
            c.CurrencyNamePlural,
            c.IconUrl,
            c.IsEnabled,
            c.StartingBalance,
            c.MaxBalance,
            c.DecimalPlaces,
            c.CreatedAt,
            c.UpdatedAt
        );

    private static EarningRuleDto ToDto(EarningRule r) =>
        new(
            r.Id,
            r.Source.ToString(),
            r.IsEnabled,
            r.Rate,
            r.UnitWindowSeconds,
            r.PerWindowCap,
            r.PerStreamCap,
            r.MinRoleLevel,
            r.ConfigSchemaVersion,
            (r.BonusConfigJson is null) switch
            {
                true => null,
                false => JsonConvert.DeserializeObject<Dictionary<string, object?>>(
                    r.BonusConfigJson
                ),
            }
        );
}
