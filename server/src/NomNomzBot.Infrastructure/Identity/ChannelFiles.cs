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

using NomNomzBot.Infrastructure.Platform;

namespace NomNomzBot.Infrastructure.Identity;

/// <summary>
/// The folders on disk that hold one channel's own files: its sound clips and its uploaded images. Both stores
/// name that folder after the channel id.
/// </summary>
internal sealed class ChannelFiles(IReadOnlyList<string> roots)
{
    public ChannelFiles()
        : this([SelfHostDataPaths.SoundClipsDirectory, SelfHostDataPaths.AssetsDirectory]) { }

    public bool Exist(Guid channelId) => FoldersOf(channelId).Any(folder => folder.Exists);

    /// <summary>Deletes the channel's own folders; a folder that is a link to another place is refused.</summary>
    public void Delete(Guid channelId)
    {
        if (channelId == Guid.Empty)
            throw new ArgumentException("A channel id is required.", nameof(channelId));

        foreach (DirectoryInfo folder in FoldersOf(channelId).Where(folder => folder.Exists))
        {
            if (folder.LinkTarget is not null)
                throw new IOException($"The folder {folder.Name} is a link, so it is left alone.");
            folder.Delete(recursive: true);
        }
    }

    private IEnumerable<DirectoryInfo> FoldersOf(Guid channelId) =>
        roots.Select(root => new DirectoryInfo(Path.Combine(root, channelId.ToString("N"))));
}
