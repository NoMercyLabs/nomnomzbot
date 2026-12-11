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

namespace NomNomzBot.Application.Contracts.YouTube;

/// <summary>
/// The YouTube Data API quota of the whole deployment, counted per Pacific-time day (the quota resets at
/// midnight Pacific). Moderation may spend only its share, so chat polling and other reads keep the rest.
/// </summary>
public interface IYouTubeQuotaBudget
{
    /// <summary>Units left today, as far as this bot counted them; 0 once YouTube said the quota is gone.</summary>
    int RemainingUnits { get; }

    /// <summary>
    /// Spends <paramref name="units"/> from the moderation share. False, with nothing spent, when the share
    /// or the day's quota is used up; the caller must then not call YouTube.
    /// </summary>
    bool TryReserveModeration(int units);

    /// <summary>Counts units a non-moderation call spends (polling, reads, chat sends).</summary>
    void Record(int units);

    /// <summary>YouTube answered quotaExceeded: the day's quota is gone until the next Pacific midnight.</summary>
    void NoteQuotaExceeded();
}

/// <summary>Documented YouTube Data API quota numbers and the share moderation may use.</summary>
public static class YouTubeQuotaLimits
{
    /// <summary>Documented: the default quota is 10,000 units a day for the app.</summary>
    public const int DailyUnits = 10_000;

    /// <summary>Ours: moderation (ban, unban, delete) may spend at most this much a day; the rest is for polling.</summary>
    public const int ModerationDailyUnits = 7_000;

    /// <summary>Documented: liveChatBans.insert and liveChatBans.delete cost 200 units each.</summary>
    public const int BanOrUnbanCost = 200;

    /// <summary>Documented: liveChatMessages.delete and liveChatMessages.insert cost 20 units each.</summary>
    public const int MessageWriteCost = 20;

    /// <summary>Documented: liveChatMessages.list and liveChatModerators.list cost 5 units each.</summary>
    public const int ListCost = 5;

    /// <summary>Documented: liveChatModerators.insert and liveChatModerators.delete cost 50 units each.</summary>
    public const int ModeratorWriteCost = 50;

    /// <summary>Documented: a list or channels read of the lighter kind costs 1 unit.</summary>
    public const int LightReadCost = 1;
}
