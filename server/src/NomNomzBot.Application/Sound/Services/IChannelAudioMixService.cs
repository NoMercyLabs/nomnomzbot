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

using NomNomzBot.Application.Common.Models;
using NomNomzBot.Domain.Sound.Entities;

namespace NomNomzBot.Application.Sound.Services;

/// <summary>The channel's overlay audio balance: a master volume and a text-to-speech volume, each 0..100.</summary>
public interface IChannelAudioMixService
{
    /// <summary>The per-channel configuration key that exists while the channel's bot sounds are muted.</summary>
    public const string MutedConfigKey = "overlay.audioMuted";

    /// <summary>
    /// The setting (0..100) for a widget that plays its own sounds: the master volume, or 0 while muted. A widget
    /// whose code names it receives it when it is below full volume; without it the widget plays at full volume.
    /// </summary>
    public const string MasterVolumeSettingKey = "channelMasterVolume";

    /// <summary>The channel's mix; a channel with no stored row gets the defaults and nothing is written.</summary>
    Task<Result<ChannelAudioMixDto>> GetAsync(Guid broadcasterId, CancellationToken ct = default);

    /// <summary>
    /// Stores the mix, creating the row on first write. A volume outside the limits is refused with a
    /// localized key (<c>audio_mix_master_volume_out_of_range</c> / <c>audio_mix_tts_volume_out_of_range</c>).
    /// </summary>
    Task<Result<ChannelAudioMixDto>> UpdateAsync(
        Guid broadcasterId,
        UpdateChannelAudioMixRequest request,
        CancellationToken ct = default
    );
}

/// <summary>
/// <paramref name="MusicDuckPercent"/> left out keeps the stored value, so a client that predates ducking
/// never resets it. <paramref name="IsMuted"/> left out keeps the stored mute the same way.
/// </summary>
public sealed record UpdateChannelAudioMixRequest(
    int MasterVolume,
    int TtsVolume,
    int? MusicDuckPercent = null,
    bool? IsMuted = null
);

public sealed record ChannelAudioMixDto(
    int MasterVolume,
    int TtsVolume,
    int MusicDuckPercent = AudioMixDefaults.MusicDuckPercent,
    bool IsMuted = false
)
{
    /// <summary>The master volume that plays now: 0 while muted, else <see cref="MasterVolume"/>.</summary>
    public int EffectiveMasterVolume => IsMuted ? AudioMixDefaults.MinVolume : MasterVolume;

    /// <summary>The music duck share a channel with no saved mix gets (100 = no ducking).</summary>
    public int DefaultMusicDuckPercent => AudioMixDefaults.MusicDuckPercent;

    /// <summary>The master volume a channel with no saved mix gets; the dashboard shows it, never its own copy.</summary>
    public int DefaultMasterVolume => AudioMixDefaults.MasterVolume;

    /// <summary>The TTS volume a channel with no saved mix gets.</summary>
    public int DefaultTtsVolume => AudioMixDefaults.TtsVolume;

    /// <summary>Lowest accepted volume.</summary>
    public int MinVolume => AudioMixDefaults.MinVolume;

    /// <summary>Highest accepted volume.</summary>
    public int MaxVolume => AudioMixDefaults.MaxVolume;

    /// <summary>A clip's own 0..100 volume scaled by the master volume; 0 while muted.</summary>
    public int ApplyToClipVolume(int clipVolume) =>
        (int)Math.Round(clipVolume * EffectiveMasterVolume / 100.0, MidpointRounding.AwayFromZero);

    /// <summary>The 0..1 gain for text-to-speech playback: tts volume times master volume; 0 while muted.</summary>
    public double TtsPlaybackVolume => TtsVolume * EffectiveMasterVolume / 10000.0;
}
