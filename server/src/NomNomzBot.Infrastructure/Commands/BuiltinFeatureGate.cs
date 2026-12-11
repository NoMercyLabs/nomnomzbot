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

using Microsoft.Extensions.Logging;
using NomNomzBot.Application.Commands.Builtin;

namespace NomNomzBot.Infrastructure.Commands;

/// <summary>
/// Dispatches the feature-area question to the probe that owns the area. A base, reserved or always-on
/// command, an area with no probe, and a probe that throws all read as active: a broken probe never mutes the bot.
/// </summary>
public sealed class BuiltinFeatureGate(
    IEnumerable<IFeatureAreaProbe> probes,
    ILogger<BuiltinFeatureGate> logger
) : IBuiltinFeatureGate
{
    private readonly Dictionary<string, IFeatureAreaProbe> _byArea = probes.ToDictionary(
        p => p.Area,
        StringComparer.Ordinal
    );

    public async Task<FeatureAreaStatus> CheckAsync(
        IBuiltinCommand builtin,
        Guid broadcasterId,
        CancellationToken ct = default
    )
    {
        if (builtin is { IsReserved: true } or { IsAlwaysOn: true })
            return FeatureAreaStatus.Active;

        if (
            builtin.FeatureArea is not { } area
            || !_byArea.TryGetValue(area, out IFeatureAreaProbe? probe)
        )
            return FeatureAreaStatus.Active;

        try
        {
            return await probe.ProbeAsync(broadcasterId, builtin.BuiltinKey, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(
                ex,
                "Feature area {Area} probe failed for {Builtin} in {Channel}; the command runs as before",
                area,
                builtin.BuiltinKey,
                broadcasterId
            );
            return FeatureAreaStatus.Active;
        }
    }
}
