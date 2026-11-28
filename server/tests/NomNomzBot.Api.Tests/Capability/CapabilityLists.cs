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

namespace NomNomzBot.Api.Tests.Capability;

/// <summary>Every raw list, built once and shared by the per-list tests and the counts ledger.</summary>
public static class CapabilityLists
{
    private static readonly Lazy<Task<IReadOnlyList<RawList>>> Built = new(BuildAsync);

    public static Task<IReadOnlyList<RawList>> AllAsync() => Built.Value;

    public static async Task<RawList> GetAsync(string name) =>
        (await AllAsync()).Single(l => l.Name == name);

    private static async Task<IReadOnlyList<RawList>> BuildAsync() =>
        [
            RestSurfaceExtractor.Extract(),
            await HubSurfaceExtractor.ExtractAsync(),
            EventSurfaceExtractor.Extract(),
            ActionSurfaceExtractor.Extract(),
            ConditionTriggerExtractor.Extract(),
            OptionProviderExtractor.Extract(),
            HelperSurfaceExtractor.Extract(),
            BuiltinCommandExtractor.Extract(),
            await ScriptGrantExtractor.ExtractAsync(),
            WebhookEventSubExtractor.Extract(),
        ];
}
