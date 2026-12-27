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
using NomNomzBot.Domain.Moderation.RaidDefence;

namespace NomNomzBot.Infrastructure.Moderation.RaidDefence;

/// <summary>One line in the window, with the time the bot saw it.</summary>
public sealed record TimedRaidObservation(DateTime At, RaidObservation Line);

/// <summary>
/// What the raid defence remembers about one channel between chat lines: the recent lines, who is known,
/// and the cached open wave and settings. Lost on restart on purpose: the wave and its members are stored,
/// so release still works, and a missed burst reopens from the next lines.
/// </summary>
public sealed class RaidChannelWindow
{
    public const int MaxLines = 3000;

    public SemaphoreSlim Gate { get; } = new(1, 1);

    public List<TimedRaidObservation> Lines { get; } = [];

    public Dictionary<string, bool> Known { get; } = [];

    public HashSet<string> AlertsSent { get; } = [];

    public bool WaveLoaded { get; set; }

    public Guid? WaveId { get; set; }

    public DateTime? WaveOpenedAt { get; set; }

    public bool Hostile { get; set; }

    public DateTime HostileCheckedAt { get; set; }

    public RaidDefenceSettings? Settings { get; set; }

    public DateTime SettingsLoadedAt { get; set; }

    public void Trim(DateTime keepFrom)
    {
        Lines.RemoveAll(l => l.At < keepFrom);
        if (Lines.Count > MaxLines)
            Lines.RemoveRange(0, Lines.Count - MaxLines);
    }

    /// <summary>Forget the cached wave so the next line reads the stored one.</summary>
    public void ForgetWave()
    {
        WaveLoaded = false;
        WaveId = null;
        WaveOpenedAt = null;
        Hostile = false;
        HostileCheckedAt = default;
        Lines.Clear();
        Known.Clear();
    }
}

/// <summary>The raid defence settings of one channel, copied from its spam defence policy.</summary>
/// <param name="Enabled">Both the raid defence and the spam defence it belongs to are on.</param>
/// <param name="WatchOnly">The bot records and warns, and changes nothing in the channel.</param>
public sealed record RaidDefenceSettings(
    bool Enabled,
    bool WatchOnly,
    bool ShieldAuto,
    bool BurstOpensWave,
    int WatchMinutes,
    int QuietCloseMinutes
);

/// <summary>The per-channel windows of the raid defence. One instance for the whole process.</summary>
public sealed class RaidObservationWindow
{
    private readonly ConcurrentDictionary<Guid, RaidChannelWindow> _channels = new();

    public RaidChannelWindow For(Guid broadcasterId) =>
        _channels.GetOrAdd(broadcasterId, _ => new RaidChannelWindow());
}
