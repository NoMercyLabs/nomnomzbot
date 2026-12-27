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

namespace NomNomzBot.Infrastructure.CustomEvents;

/// <summary>
/// What one live feed connection has shown so far, as the reason the feed page reads. One lost connection is a
/// normal reconnect and says nothing; it becomes a reason only when the next one does not work either. It also
/// knows whether that reason still has to be written, so a message or a retry that changes nothing writes nothing.
/// </summary>
internal sealed class CustomDataSocketHealth
{
    private string? _written;
    private volatile bool _stale;
    private bool _proven;
    private bool _lost;
    private bool _worked;
    private int _emptyCloses;

    public CustomDataSocketHealth(string? stored)
    {
        _written = stored;
        Reason = stored;
    }

    public string? Reason { get; private set; }

    public bool NeedsWrite => _stale || !string.Equals(Reason, _written, StringComparison.Ordinal);

    public void Written()
    {
        _written = Reason;
        _stale = false;
    }

    /// <summary>The stored reason was changed by someone else; the next write looks at the row again.</summary>
    public void Seen(string? stored)
    {
        if (!string.Equals(stored, Volatile.Read(ref _written), StringComparison.Ordinal))
            _stale = true;
    }

    public void NotOpened() =>
        Fail(_lost ? CustomDataFeedFailure.Dropped : CustomDataFeedFailure.Refused);

    public void Opened()
    {
        _proven = false;
        _worked = false;
    }

    /// <summary>
    /// The connection stayed open without a message. That says nothing about an unreadable one, and nothing
    /// about a server that keeps closing: only a message or a long quiet connection ends that.
    /// </summary>
    public void StayedOpen()
    {
        Prove();
        if (_emptyCloses < 2 && Reason != CustomDataFeedFailure.Unreadable)
            Reason = null;
    }

    /// <summary>The connection stayed open long enough to count as working without a message.</summary>
    public void StayedSteady()
    {
        Worked();
        StayedOpen();
    }

    public void Received(bool readable)
    {
        Prove();
        Worked();
        Reason = readable ? null : CustomDataFeedFailure.Unreadable;
    }

    public void Closed()
    {
        if (!_worked)
            _emptyCloses++;
        if (_emptyCloses >= 2 || (!_proven && _lost))
            Fail(CustomDataFeedFailure.Dropped);
        _lost = true;
    }

    private void Worked()
    {
        _worked = true;
        _emptyCloses = 0;
    }

    private void Prove()
    {
        _proven = true;
        _lost = false;
    }

    /// <summary>The first of "refused" and "dropped" stays until the feed works, so retries do not flip it.</summary>
    private void Fail(string reason)
    {
        if (Reason is not (CustomDataFeedFailure.Refused or CustomDataFeedFailure.Dropped))
            Reason = reason;
    }
}
