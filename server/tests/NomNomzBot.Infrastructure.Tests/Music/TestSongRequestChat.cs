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

using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Music.Services;
using NomNomzBot.Domain.Music.Interfaces;
using NomNomzBot.Domain.Music.ValueObjects;
using NomNomzBot.Infrastructure.Music;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Music;

/// <summary>A real <see cref="SongRequestChat"/> for the tests of a notice in a streamer's only chat.</summary>
internal static class TestSongRequestChat
{
    /// <summary>No request is known, so every notice goes to the main channel.</summary>
    public static SongRequestChat NothingKnown()
    {
        IPlaybackStateReader playbackState = Substitute.For<IPlaybackStateReader>();
        playbackState.StateOf(Arg.Any<Guid>()).Returns(PlaybackState.Idle);
        return new(
            Substitute.For<IApplicationDbContext>(),
            new SongRequestQueueStore(),
            playbackState,
            Substitute.For<IMusicHistoryReader>(),
            TimeProvider.System
        );
    }
}
