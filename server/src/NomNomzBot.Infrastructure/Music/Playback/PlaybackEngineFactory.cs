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

using Microsoft.Extensions.DependencyInjection;
using NomNomzBot.Application.Contracts.Security;
using NomNomzBot.Domain.Music.Interfaces;

namespace NomNomzBot.Infrastructure.Music.Playback;

/// <summary>
/// Builds the Spotify and YouTube engines of a channel. The factory is a singleton; the providers and the
/// dispatcher are scoped, so each engine command resolves them in a scope of its own (see
/// <see cref="EngineLease"/>) and the factory holds none of them.
/// The director sends engine commands on its own task, with no user action in flight, so the lease also
/// claims the channel's configured playback basis for as long as the command runs. That is the one place the
/// engine writes get their sanction.
/// </summary>
public sealed class PlaybackEngineFactory(
    IServiceScopeFactory scopes,
    IYouTubePlayerStateStore store,
    IOutboundSanctionAccessor sanctions
) : IPlaybackEngineFactory
{
    private const string PlaybackBasis = "music:playback_engine";
    private const string SpotifyKey = "spotify";
    private const string YouTubeKey = "youtube";

    public IReadOnlyList<IPlaybackEngine> Create(Guid broadcasterId) =>
        [
            new SpotifyPlaybackEngine(broadcasterId, () => Open(SpotifyKey, false)),
            new YouTubePlaybackEngine(broadcasterId, () => Open(YouTubeKey, true), store),
        ];

    /// <summary>
    /// A user action already in force (a viewer's or the owner's skip) stays the recorded basis; only a
    /// director-driven command with no sanction in force claims the channel's playback configuration.
    /// </summary>
    private IDisposable? ClaimPlaybackBasis() =>
        (sanctions.Current is not null) switch
        {
            true => null,
            false => sanctions.Begin(OutboundSanction.ChannelConfiguration(PlaybackBasis)),
        };

    private EngineLease Open(string providerKey, bool withDispatcher)
    {
        AsyncServiceScope scope = scopes.CreateAsyncScope();
        try
        {
            IMusicProvider provider = scope
                .ServiceProvider.GetServices<IMusicProvider>()
                .Single(candidate => candidate.Provider == providerKey);
            IYouTubePlayerDispatcher? dispatcher = withDispatcher switch
            {
                true => scope.ServiceProvider.GetRequiredService<IYouTubePlayerDispatcher>(),
                false => null,
            };

            return new(provider, dispatcher, scope, ClaimPlaybackBasis());
        }
        catch
        {
            scope.Dispose();
            throw;
        }
    }
}
