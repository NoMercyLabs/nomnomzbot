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

using NomNomzBot.Application.Abstractions.Localization;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Music.Services;

namespace NomNomzBot.Infrastructure.Music.PipelineActions;

/// <summary>
/// Starts a Spotify playlist: one from the list, or a playlist or album link.
///
/// Usage example:
///   { "type": "music_play_playlist", "playlistId": "37i9dQZF1DX4WYpdgoIcn6" }
/// </summary>
public sealed class MusicPlayPlaylistAction(IMusicService music) : ICommandAction
{
    private const string SpotifyHost = "open.spotify.com";

    public string ActionType => "music_play_playlist";

    public LocalizedText Category => new("pipeline.category.music");

    public LocalizedText Description => new("pipeline.music_play_playlist.description");

    public IReadOnlyList<PipelineActionFieldDescriptor> Fields =>
        [
            new(
                "playlistId",
                PipelineActionFieldKind.MusicPlaylist,
                Required: true,
                Templated: true,
                Description: new("pipeline.music_play_playlist.playlistId.help")
            ),
        ];

    public async Task<ActionResult> ExecuteAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action
    )
    {
        string? playlist = action.GetString("playlistId")?.Trim();
        if (string.IsNullOrEmpty(playlist))
            return ActionResult.Failure("Pick a playlist to start.");
        if (ContextUriOf(playlist) is not { } contextUri)
            return ActionResult.Failure("That link is not a Spotify playlist or album.");

        bool started = await music.PlayContextAsync(
            ctx.BroadcasterId.ToString(),
            contextUri,
            ctx.CancellationToken
        );
        return started switch
        {
            true => ActionResult.Success("The playlist plays"),
            false => ActionResult.Failure(
                "The playlist did not start. This needs Spotify Premium and an open Spotify player."
            ),
        };
    }

    /// <summary>The address Spotify plays from. The playlist list saves a bare id; a person pastes a link.</summary>
    private static string? ContextUriOf(string playlist)
    {
        if (playlist.StartsWith("spotify:", StringComparison.OrdinalIgnoreCase))
            return playlist;
        if (!Uri.TryCreate(playlist, UriKind.Absolute, out Uri? link))
            return $"spotify:playlist:{playlist}";

        string[] parts = link.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        return (link.Host, parts) switch
        {
            (SpotifyHost, [.., "playlist" or "album", _]) => $"spotify:{parts[^2]}:{parts[^1]}",
            _ => null,
        };
    }
}
