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

using NomNomzBot.Domain.Moderation.Entities;

namespace NomNomzBot.Domain.Moderation.RaidDefence;

/// <summary>One line a chatter wrote inside the watch window.</summary>
/// <param name="IsKnown">True when the chatter has been seen in this community before the window.</param>
public sealed record RaidObservation(string UserId, string Login, string Text, bool IsKnown);

/// <summary>A stranger the judge marked, with the mark and the line that carried it.</summary>
public sealed record RaidMarkedStranger(string UserId, string Login, string Mark, string Sample);

/// <summary>
/// Decides which strangers carry a shared attack pattern. A hate raid is a wave of strangers: most chatters
/// in the window are new, and several of them share one mark (a long identical line, or generated names with
/// one line) that the known members do not share. Size alone never marks anyone, a known member is never
/// marked, and a stranger who writes normal text is left alone.
/// </summary>
public static class RaidWaveJudge
{
    /// <summary>Strangers who must share one long line before it counts as a mark.</summary>
    public const int SameTextStrangers = 5;

    /// <summary>The same count when the raiding channel is hostile (banned or network blocked).</summary>
    public const int SameTextStrangersHostileOrigin = 2;

    /// <summary>Strangers with generated names who must share one line.</summary>
    public const int GeneratedNameStrangers = 3;

    /// <summary>A line shorter than this (letters only) is too common to count as a shared line.</summary>
    public const int MinimumSharedLineLength = 12;

    private const int MinimumGeneratedNameLength = 10;
    private const int MinimumNameTransitions = 4;

    public static IReadOnlyList<RaidMarkedStranger> Judge(
        IReadOnlyList<RaidObservation> window,
        bool hostileOrigin
    )
    {
        List<RaidObservation> firstLines = window
            .GroupBy(o => o.UserId)
            .Select(g => g.First())
            .ToList();
        int strangerCount = firstLines.Count(o => !o.IsKnown);
        if (strangerCount == 0 || strangerCount * 2 < firstLines.Count)
            return [];

        List<RaidMarkedStranger> marked = [];
        IEnumerable<IGrouping<string, RaidObservation>> sharedLines = window
            .Where(o => NormalizeLine(o.Text).Length > 0)
            .GroupBy(o => NormalizeLine(o.Text));

        foreach (IGrouping<string, RaidObservation> line in sharedLines)
        {
            List<RaidObservation> strangers = line.Where(o => !o.IsKnown)
                .DistinctBy(o => o.UserId)
                .ToList();
            int knownSharing = line.Where(o => o.IsKnown).DistinctBy(o => o.UserId).Count();
            if (knownSharing >= strangers.Count)
                continue;

            string? mark = MarkFor(line.Key, strangers, hostileOrigin);
            if (mark is null)
                continue;

            marked.AddRange(strangers.Select(s => ToMarked(s, mark)));
        }

        return marked.DistinctBy(m => m.UserId).ToList();
    }

    /// <summary>The comparable form of a line: lowercase letters only.</summary>
    public static string NormalizeLine(string text) =>
        new(text.Where(char.IsLetter).Select(char.ToLowerInvariant).ToArray());

    /// <summary>True for a login that looks machine made, such as a long mix of letters and digits.</summary>
    public static bool LooksGenerated(string login)
    {
        if (login.Length < MinimumGeneratedNameLength || !login.All(char.IsLetterOrDigit))
            return false;

        int transitions = 0;
        for (int i = 1; i < login.Length; i++)
            if (char.IsDigit(login[i]) != char.IsDigit(login[i - 1]))
                transitions++;

        return transitions >= MinimumNameTransitions;
    }

    private static string? MarkFor(
        string normalizedLine,
        List<RaidObservation> strangers,
        bool hostileOrigin
    )
    {
        int generated = strangers.Count(s => LooksGenerated(s.Login));
        if (strangers.Count >= GeneratedNameStrangers && generated * 2 >= strangers.Count)
            return RaidWaveMarks.GeneratedNames;

        int needed = hostileOrigin ? SameTextStrangersHostileOrigin : SameTextStrangers;
        bool longEnough = normalizedLine.Length >= MinimumSharedLineLength;
        return longEnough && strangers.Count >= needed ? RaidWaveMarks.SameText : null;
    }

    private static RaidMarkedStranger ToMarked(RaidObservation stranger, string mark) =>
        new(stranger.UserId, stranger.Login, mark, stranger.Text);
}
