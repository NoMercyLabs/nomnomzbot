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

using NomNomzBot.Application.Commands.Services;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Billing;
using NomNomzBot.Application.Sound.Services;
using NomNomzBot.Application.Widgets.Services;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Platform.Persistence;
using NomNomzBot.Infrastructure.Sound;
using NomNomzBot.Infrastructure.Tests.Platform;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Sound;

/// <summary>The real sound service over <see cref="LinkedChannelsDatabase"/>, with one saved clip per channel.</summary>
internal static class LinkedChannelSounds
{
    public const string ClipName = "airhorn";

    public static SoundClipService Service(AppDbContext db)
    {
        ISoundClipStore store = Substitute.For<ISoundClipStore>();
        store
            .GetPlaybackUrlAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(call => Result<string>.Success($"/sounds/{call.Arg<string>()}"));
        return new(
            db,
            store,
            Substitute.For<ISoundClipOverlayNotifier>(),
            Substitute.For<IChannelRegistry>(),
            Substitute.For<IResourceQuotaService>(),
            Substitute.For<IPipelineStepReferenceScanner>(),
            Substitute.For<IOverlayPresenceRegistry>(),
            new ChannelAudioMixService(db)
        );
    }

    /// <summary>Saves the clip at volume 80, and an audio mix that plays the sounds of the channel at half.</summary>
    public static async Task<Guid> SaveClipAsync(LinkedChannelsDatabase database, Guid channel)
    {
        Guid id = Guid.CreateVersion7();
        await using AppDbContext db = database.NewContext();
        db.SoundClips.Add(
            new()
            {
                Id = id,
                BroadcasterId = channel,
                Name = ClipName,
                DisplayName = "Airhorn",
                StorageKey = $"{channel:N}/airhorn.mp3",
                MimeType = "audio/mpeg",
                DurationMs = 1200,
                SizeBytes = 2048,
                DefaultVolume = 80,
                IsEnabled = true,
                CreatedByUserId = LinkedChannelsDatabase.Streamer,
            }
        );
        db.ChannelAudioMixes.Add(new() { BroadcasterId = channel, MasterVolume = 50 });
        await db.SaveChangesAsync();
        return id;
    }
}
