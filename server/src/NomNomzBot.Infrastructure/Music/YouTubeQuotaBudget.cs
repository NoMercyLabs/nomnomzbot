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

using NomNomzBot.Application.Contracts.YouTube;

namespace NomNomzBot.Infrastructure.Music;

/// <inheritdoc />
/// <remarks>Counts live in memory: a restart forgets the day's spend, and YouTube's own quotaExceeded answer then corrects it.</remarks>
public sealed class YouTubeQuotaBudget(IYouTubeQuotaCooldown cooldown, TimeProvider time)
    : IYouTubeQuotaBudget
{
    private readonly object _gate = new();
    private DateTimeOffset _dayEnds = DateTimeOffset.MinValue;
    private int _spentUnits;
    private int _moderationUnits;

    public int RemainingUnits
    {
        get
        {
            lock (_gate)
            {
                RollDayIfNeeded();
                return cooldown.TryGetCoolingUntil(out _) switch
                {
                    true => 0,
                    false => Math.Max(0, YouTubeQuotaLimits.DailyUnits - _spentUnits),
                };
            }
        }
    }

    public bool TryReserveModeration(int units)
    {
        lock (_gate)
        {
            RollDayIfNeeded();
            if (cooldown.TryGetCoolingUntil(out _))
                return false;
            if (_moderationUnits + units > YouTubeQuotaLimits.ModerationDailyUnits)
                return false;

            _moderationUnits += units;
            _spentUnits += units;
            return true;
        }
    }

    public void Record(int units)
    {
        lock (_gate)
        {
            RollDayIfNeeded();
            _spentUnits += units;
        }
    }

    public void NoteQuotaExceeded()
    {
        lock (_gate)
        {
            RollDayIfNeeded();
            _spentUnits = YouTubeQuotaLimits.DailyUnits;
            cooldown.CoolUntilQuotaReset();
        }
    }

    private void RollDayIfNeeded()
    {
        DateTimeOffset now = time.GetUtcNow();
        if (now < _dayEnds)
            return;

        _dayEnds = YouTubeQuotaCooldown.NextPacificMidnight(now);
        _spentUnits = 0;
        _moderationUnits = 0;
    }
}
