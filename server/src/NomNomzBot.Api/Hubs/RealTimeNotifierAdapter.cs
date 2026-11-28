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

using NomNomzBot.Application.Abstractions.Eventing;

namespace NomNomzBot.Api.Hubs;

/// <summary>
/// Lets Infrastructure push a channel event to the streamer's dashboard without seeing the Api's hubs: it forwards
/// to the dashboard's generic <c>ChannelEvent</c>. There is no global dashboard group, so <c>NotifyAllAsync</c> is a no-op.
/// </summary>
public sealed class RealTimeNotifierAdapter(IDashboardNotifier dashboard) : IRealTimeNotifier
{
    public Task NotifyChannelAsync(
        string channelId,
        string eventName,
        object payload,
        CancellationToken ct = default
    ) => dashboard.NotifyChannelAsync(channelId, eventName, payload, ct);

    /// <summary>
    /// A deliberate no-op: the dashboard has no global group to broadcast to, so a call here reaches nobody.
    /// Use <see cref="NotifyChannelAsync"/>.
    /// </summary>
    public Task NotifyAllAsync(string eventName, object payload, CancellationToken ct = default) =>
        Task.CompletedTask;
}
