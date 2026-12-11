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

using Microsoft.Extensions.Logging.Abstractions;
using NomNomzBot.Application.Commands.Builtin;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Music.Dtos;
using NomNomzBot.Application.Music.Services;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Commands;
using NomNomzBot.Infrastructure.Commands.Builtins;
using NomNomzBot.Infrastructure.Commands.FeatureAreas;
using NomNomzBot.Infrastructure.Tests.Commands.Builtins;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Commands;

/// <summary>
/// A music channel in a chosen state, with the real song-request builtin, the real music probes and the real
/// gate over it, so a dispatch test proves what the viewer sees and not what a mock was told.
/// </summary>
internal sealed class MusicChannelFixture
{
    public IMusicService Music { get; } = Substitute.For<IMusicService>();
    public IMusicConfigService Config { get; } = Substitute.For<IMusicConfigService>();
    public SongRequestBuiltin SongRequest { get; }
    public IBuiltinFeatureGate Gate { get; }

    public MusicChannelFixture(bool songRequestsOn, string? provider, string? requestFailure = null)
    {
        Config
            .GetConfigAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(
                Result.Success(
                    new MusicConfigDto(songRequestsOn, "auto", 50, 5, true, true, "everyone")
                )
            );
        Music
            .GetActiveProviderKeyAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(provider);
        Music
            .RequestTrackAsync(
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<string?>(),
                Arg.Any<int?>(),
                Arg.Any<CancellationToken>(),
                Arg.Any<string?>()
            )
            .Returns(
                Result.Failure<MusicTrack>(
                    "refused",
                    requestFailure ?? (songRequestsOn ? "SR_CLOSED" : "SR_DISABLED")
                )
            );

        SongRequest = new(Music, TestBuiltinComposer.Create(), Substitute.For<IEventBus>());
        Gate = new BuiltinFeatureGate(
            [new SongRequestsFeatureProbe(Config, Music), new MusicPlaybackFeatureProbe(Music)],
            NullLogger<BuiltinFeatureGate>.Instance
        );
    }
}
