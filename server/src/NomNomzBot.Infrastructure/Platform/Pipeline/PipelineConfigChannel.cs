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

using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Domain.Platform.Interfaces;

namespace NomNomzBot.Infrastructure.Platform.Pipeline;

/// <summary>
/// The channel that holds the settings of a run (counters, timers, commands, rewards): the main channel of a
/// linked Kick or YouTube chat, or the run's own channel.
/// </summary>
internal static class PipelineConfigChannel
{
    internal static Guid Of(IChannelRegistry? channels, PipelineExecutionContext ctx) =>
        channels?.Get(ctx.BroadcasterId)?.ConfigBroadcasterId ?? ctx.BroadcasterId;
}
