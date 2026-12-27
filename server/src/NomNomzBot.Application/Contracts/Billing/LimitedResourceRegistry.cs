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

using NomNomzBot.Domain.Billing;

namespace NomNomzBot.Application.Contracts.Billing;

/// <summary>
/// One declared limit lever (S-BUDGETS-a). Extends scaling-qos.md §8.
/// <paramref name="SafetyBaseline"/>: NEAR_FREE only — the abuse floor applied uniformly to every
/// tenant, self-host included — never tier-scaled. COST_DRIVING resources ignore this; their limit
/// comes from the tier's <c>TierLimit</c> row via <see cref="IBillingTierService"/> (self-host resolves
/// to unlimited there).
/// <paramref name="CountedPerMonth"/>: its use adds up in the usage meter and starts again each calendar month.
/// </summary>
public sealed record LimitedResourceDescriptor(
    string LimitKey,
    ResourceClass Class,
    string DisplayName,
    long SafetyBaseline,
    bool CountedPerMonth = false
);

/// <summary>
/// The single registry of every limited resource in the system (S-BUDGETS-a). Declaring a resource here is what
/// makes the structural guard test pass — an entity carrying
/// <c>[CountedResource]</c> with no matching entry here fails loud, on purpose: a <c>TierLimit</c>/registry
/// surface that nothing enforces is a truthful-data violation, not a feature.
/// </summary>
public static class LimitedResourceRegistry
{
    public static readonly IReadOnlyList<LimitedResourceDescriptor> Resources =
    [
        // NEAR_FREE — one DB row, effectively free to serve. Capped only against abuse, at a generous floor,
        // for every tenant including self-host. Never tier-scaled, never sold as headroom.
        new("custom_commands", ResourceClass.NearFree, "Custom commands", SafetyBaseline: 1500),
        new("timers", ResourceClass.NearFree, "Timers", SafetyBaseline: 200),
        // event_responses deliberately absent (S-EVENTRESPONSE-NO-CREATE): rows are a fixed, seeded
        // catalogue keyed by event type (EventResponsePresetCatalog), never user-created, so a per-channel
        // limit here could never be reached — it would be a decorative, unenforceable number.
        new(
            "response_variations_per_trigger",
            ResourceClass.NearFree,
            "Response variations per trigger",
            SafetyBaseline: 100
        ),
        // COST_DRIVING — maps to a real bill. Tier-scaled via TierLimit; self-host resolves to unlimited there
        // (the operator pays their own hosting). SafetyBaseline is unused for this class.
        new(
            "tts_max_characters",
            ResourceClass.CostDriving,
            "TTS characters per line",
            SafetyBaseline: 0
        ),
        // A monthly counter (UsageRecord per calendar month, UTC), unlike the per-line cap above.
        new(
            "tts_monthly_characters",
            ResourceClass.CostDriving,
            "TTS characters per month",
            SafetyBaseline: 0,
            CountedPerMonth: true
        ),
        new(
            "sandbox_exec_ms",
            ResourceClass.CostDriving,
            "Script CPU time per month",
            SafetyBaseline: 0,
            CountedPerMonth: true
        ),
        // Stored bytes are a real bill (disk + egress + backup) — a live gauge (SUM of currently-live rows'
        // SizeBytes), never an event-accumulated counter: deleting a clip/asset must lower usage immediately,
        // unlike a monthly TTS/sandbox allowance. Metered via IResourceQuotaService.GetCurrentCountAsync, the
        // same seam the write-path budget check reads.
        new(
            "sound_clip_storage_bytes",
            ResourceClass.CostDriving,
            "Sound clip storage",
            SafetyBaseline: 0
        ),
        new(
            "channel_asset_storage_bytes",
            ResourceClass.CostDriving,
            "Channel asset storage",
            SafetyBaseline: 0
        ),
    ];

    private static readonly Dictionary<string, LimitedResourceDescriptor> ByKey =
        Resources.ToDictionary(r => r.LimitKey, StringComparer.Ordinal);

    public static bool TryGet(string limitKey, out LimitedResourceDescriptor descriptor) =>
        ByKey.TryGetValue(limitKey, out descriptor!);
}
