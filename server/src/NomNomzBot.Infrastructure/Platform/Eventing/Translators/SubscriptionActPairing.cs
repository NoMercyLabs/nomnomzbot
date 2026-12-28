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

using System.Collections.Concurrent;

namespace NomNomzBot.Infrastructure.Platform.Eventing.Translators;

/// <summary>
/// One returning subscriber is one act, but Twitch sends it twice: <c>channel.subscribe</c> and, about a second
/// later, <c>channel.subscription.message</c> (live 2026-12-03: two alerts, two TTS lines, two ticker chips). A
/// self-sub is held for a short window; a resub message for the same viewer in that window takes it over, so only
/// the resub (with its months and message) goes out. Without a resub the sub goes out when the window ends.
/// </summary>
public sealed class SubscriptionActPairing(
    TimeProvider clock,
    TimeSpan window,
    DetachedWork detached
)
{
    /// <summary>Live window: the two Twitch events arrive about one second apart.</summary>
    public static readonly TimeSpan LiveWindow = TimeSpan.FromSeconds(3);

    private readonly ConcurrentDictionary<(Guid Channel, string UserId), object> _held = new();

    /// <summary>
    /// Holds a self-sub for the window, then publishes it unless a resub took it over. A zero window publishes
    /// at once. Returns at once either way, so the EventSub reader can deliver the resub meanwhile.
    /// </summary>
    public Task HoldAsync(Guid channel, string userId, Func<Task> publish)
    {
        if (window <= TimeSpan.Zero)
            return publish();

        object ticket = new();
        _held[(channel, userId)] = ticket;
        // A stop of the bot waits for the window to end, so a held sub still goes out.
        _ = detached.RunNow(_ => ReleaseLaterAsync((channel, userId), ticket, publish));

        return Task.CompletedTask;
    }

    /// <summary>A resub message arrived: drops a held sub for the same viewer, as it is the same act.</summary>
    public void TakeOver(Guid channel, string userId) => _held.TryRemove((channel, userId), out _);

    private async Task ReleaseLaterAsync(
        (Guid Channel, string UserId) key,
        object ticket,
        Func<Task> publish
    )
    {
        await Task.Delay(window, clock);
        if (_held.TryRemove(new KeyValuePair<(Guid, string), object>(key, ticket)))
            await publish();
    }
}
