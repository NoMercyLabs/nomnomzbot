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
using NomNomzBot.Application.Notifications.Dtos;
using NomNomzBot.Application.Notifications.Services;
using NomNomzBot.Application.Tts.Dtos;
using NomNomzBot.Domain.Platform.Events;
using NomNomzBot.Domain.Tts.Entities;
using NomNomzBot.Domain.Tts.Events;
using NomNomzBot.Infrastructure.Tts;

namespace NomNomzBot.Infrastructure.Notifications.Sources;

public sealed class TtsBudgetWarningSource(IApplicationDbContext db, TimeProvider clock)
    : IActionRequiredSource
{
    private const string Prefix = "tts-budget:";

    public string SourceKey => "tts_budgets";

    public IReadOnlyCollection<string> KeyPrefixes { get; } = [Prefix];

    public IReadOnlyCollection<string> InvalidatingEventTypes { get; } =
    [
        nameof(TtsBudgetWarningEvent),
        nameof(TtsUtteranceDispatchedEvent),
        nameof(ChannelConfigChangedEvent),
        nameof(TtsUtteranceRejectedEvent),
    ];

    public async Task<Result<List<ActionRequiredItemDto>>> GetItemsAsync(
        Guid channelId,
        IReadOnlySet<string> dismissedKeys,
        CancellationToken cancellationToken = default
    )
    {
        DateTime now = clock.GetUtcNow().UtcDateTime;
        List<ActionRequiredItemDto> items = [];
        await AddSpentAllowanceAsync(items, channelId, dismissedKeys, now, cancellationToken);

        TtsConfig? config = await db.TtsConfigs.FirstOrDefaultAsync(
            row => row.BroadcasterId == channelId,
            cancellationToken
        );
        if (config is null)
            return Result.Success(items);

        foreach (TtsProviderBudgetDto budget in TtsBudgetPlan.Parse(config.ProviderBudgetsJson))
        {
            TtsBudgetUsage usage = await TtsBudgetLedger.ReadAsync(
                db,
                channelId,
                budget.Provider,
                "default",
                now,
                cancellationToken
            );
            Add(
                items,
                dismissedKeys,
                now,
                budget.Provider,
                null,
                budget.MonthlyCharacters,
                usage.ProviderUsed
            );
            if (budget.Shares.Count == 0)
                continue;
            foreach (TtsBudgetShareDto share in TtsBudgetPlan.EffectiveShares(budget))
            {
                TtsBudgetUsage shareUsage = await TtsBudgetLedger.ReadAsync(
                    db,
                    channelId,
                    budget.Provider,
                    share.Name,
                    now,
                    cancellationToken
                );
                Add(
                    items,
                    dismissedKeys,
                    now,
                    budget.Provider,
                    share.Name,
                    share.MonthlyCharacters,
                    shareUsage.ShareUsed
                );
            }
        }
        return Result.Success(items);
    }

    public Task<Result<List<string>>> ResolveDismissalKeysAsync(
        Guid channelId,
        string itemId,
        CancellationToken cancellationToken = default
    ) => Task.FromResult(Result.Success<List<string>>([itemId]));

    // The plan's monthly characters are used up: speech is refused until next month, and nothing else says so.
    private async Task AddSpentAllowanceAsync(
        List<ActionRequiredItemDto> items,
        Guid channelId,
        IReadOnlySet<string> dismissedKeys,
        DateTime now,
        CancellationToken cancellationToken
    )
    {
        string key = $"{Prefix}{now:yyyyMM}:monthly";
        if (dismissedKeys.Contains(key))
            return;

        DateTime monthStart = new(now.Year, now.Month, 1, 0, 0, 0, DateTimeKind.Utc);
        DateTime? refusedAt = await db
            .EventJournals.AsNoTracking()
            .Where(entry =>
                entry.BroadcasterId == channelId
                && entry.EventType == nameof(TtsUtteranceRejectedEvent)
                && entry.OccurredAt >= monthStart
                && entry.Payload.Contains("\"Reason\":\"monthly_limit\"")
            )
            .OrderByDescending(entry => entry.OccurredAt)
            .Select(entry => (DateTime?)entry.OccurredAt)
            .FirstOrDefaultAsync(cancellationToken);
        if (refusedAt is null)
            return;

        items.Add(
            new(
                key,
                "tts_budget_warning",
                "critical",
                "attention_tts_monthly_title",
                "attention_tts_monthly_message",
                [],
                refusedAt.Value,
                DeepLinkRoute: DeepLinkRoutes.Tts,
                null,
                null,
                1,
                []
            )
        );
    }

    private static void Add(
        List<ActionRequiredItemDto> items,
        IReadOnlySet<string> dismissedKeys,
        DateTime now,
        string provider,
        string? share,
        int limit,
        int used
    )
    {
        if (limit <= 0 || (long)used * 100 < (long)limit * 80)
            return;
        int threshold = used >= limit ? 100 : 80;
        string key = $"{Prefix}{now:yyyyMM}:{provider}:{share ?? "all"}:{threshold}";
        if (dismissedKeys.Contains(key))
            return;
        items.Add(
            new(
                key,
                "tts_budget_warning",
                threshold == 100 ? "critical" : "warning",
                "attention_tts_budget_title",
                "attention_tts_budget_message",
                new()
                {
                    ["provider"] = provider,
                    ["share"] = share ?? "all",
                    ["threshold"] = threshold.ToString(
                        System.Globalization.CultureInfo.InvariantCulture
                    ),
                    ["used"] = used.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    ["limit"] = limit.ToString(System.Globalization.CultureInfo.InvariantCulture),
                },
                now,
                DeepLinkRoute: DeepLinkRoutes.TtsKeys,
                null,
                null,
                1,
                []
            )
        );
    }
}
