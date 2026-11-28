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

namespace NomNomzBot.Infrastructure.Widgets;

/// <summary>
/// No-op fallback for <see cref="IRealTimeNotifier"/> in contexts with no dashboard connection (worker
/// processes, tests). The API host replaces it with the SignalR-backed <c>RealTimeNotifierAdapter</c>.
/// </summary>
internal sealed class NullRealTimeNotifier : IRealTimeNotifier
{
    public Task NotifyChannelAsync(
        string channelId,
        string eventName,
        object payload,
        CancellationToken ct = default
    ) => Task.CompletedTask;

    public Task NotifyAllAsync(string eventName, object payload, CancellationToken ct = default) =>
        Task.CompletedTask;
}
