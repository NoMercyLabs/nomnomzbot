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

namespace NomNomzBot.Application.Commands.Builtin;

/// <summary>
/// Answers "is this feature area active for this channel?" for one area. Active means the channel's config
/// has the feature on and what it needs is connected. A short-lived state (closed queue, outage, rate limit)
/// is never inactive. Add a probe type to cover a new area.
/// </summary>
public interface IFeatureAreaProbe
{
    /// <summary>The <see cref="IBuiltinCommand.FeatureArea"/> key this probe answers for.</summary>
    string Area { get; }

    Task<FeatureAreaStatus> ProbeAsync(
        Guid broadcasterId,
        string builtinKey,
        CancellationToken ct = default
    );
}
