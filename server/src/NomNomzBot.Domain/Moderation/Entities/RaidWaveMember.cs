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

using System.ComponentModel.DataAnnotations;
using NomNomzBot.Domain.Platform;

namespace NomNomzBot.Domain.Moderation.Entities;

/// <summary>
/// One stranger the bot marked in a <see cref="RaidWave"/>. Only marked strangers have a row; a known
/// member is never a member of a wave.
/// </summary>
public class RaidWaveMember : BaseEntity
{
    /// <summary>
    /// The <see cref="ReleasedBy"/> of a stranger the bot only recorded, because the channel was watch-only.
    /// Such a row is released from the start: nothing on Twitch or on an output was ever held back.
    /// </summary>
    public const string WatchOnly = "watch_only";

    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid WaveId { get; set; }

    public RaidWave? Wave { get; set; }

    /// <summary>The platform user id of the stranger (a Twitch id is a number as text).</summary>
    [MaxLength(50)]
    public string PlatformUserId { get; set; } = null!;

    [MaxLength(100)]
    public string Login { get; set; } = null!;

    /// <summary>The attack mark the stranger carries. One of <see cref="RaidWaveMarks"/>.</summary>
    [MaxLength(30)]
    public string Mark { get; set; } = null!;

    /// <summary>The line that carried the mark, cut to 500 characters.</summary>
    [MaxLength(500)]
    public string Sample { get; set; } = "";

    public DateTime SilencedAt { get; set; }

    /// <summary>True when Twitch accepted the restrict call. False when it refused: the output silence still holds.</summary>
    public bool RestrictApplied { get; set; }

    public DateTime? ReleasedAt { get; set; }

    /// <summary>Who released the stranger, or <see cref="WatchOnly"/> when the bot never held them back.</summary>
    [MaxLength(100)]
    public string? ReleasedBy { get; set; }
}

/// <summary>The shared attack pattern that marks a stranger.</summary>
public static class RaidWaveMarks
{
    /// <summary>Several strangers wrote the same long line.</summary>
    public const string SameText = "same_text";

    /// <summary>Several strangers with generated-looking names wrote the same line.</summary>
    public const string GeneratedNames = "generated_names";
}
