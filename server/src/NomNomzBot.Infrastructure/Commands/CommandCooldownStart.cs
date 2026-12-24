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

using NomNomzBot.Application.Abstractions.RateLimiting;

namespace NomNomzBot.Infrastructure.Commands;

/// <summary>
/// The waits one command run starts, for the channel and for the caller. They start before the run, so two
/// quick lines cannot both pass; a run the command refuses takes them back with <see cref="Undo"/>.
/// </summary>
internal sealed class CommandCooldownStart
{
    private readonly ICooldownManager _cooldowns;
    private readonly string _channelKey;
    private readonly string _commandName;
    private readonly List<StartedWait> _started = [];

    public CommandCooldownStart(
        ICooldownManager cooldowns,
        string channelKey,
        string commandName,
        string userId,
        int channelSeconds,
        int userSeconds
    )
    {
        _cooldowns = cooldowns;
        _channelKey = channelKey;
        _commandName = commandName;
        Start(channelSeconds, userId: null);
        Start(userSeconds, userId);
    }

    /// <summary>Puts each wait back to what it was: none, or what was left for a caller who is exempt from it.</summary>
    public void Undo()
    {
        foreach (StartedWait wait in _started)
        {
            if (wait.LeftBefore is { } left)
                _cooldowns.SetCooldown(_channelKey, _commandName, left, wait.UserId);
            else
                _cooldowns.ClearCooldown(_channelKey, _commandName, wait.UserId);
        }
    }

    private void Start(int seconds, string? userId)
    {
        if (seconds <= 0)
            return;

        _started.Add(
            new(userId, _cooldowns.GetRemainingCooldown(_channelKey, _commandName, userId))
        );
        _cooldowns.SetCooldown(_channelKey, _commandName, TimeSpan.FromSeconds(seconds), userId);
    }

    private readonly record struct StartedWait(string? UserId, TimeSpan? LeftBefore);
}
