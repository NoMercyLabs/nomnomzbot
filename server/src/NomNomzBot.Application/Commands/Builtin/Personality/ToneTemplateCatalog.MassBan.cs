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

namespace NomNomzBot.Application.Commands.Builtin.Personality;

/// <summary>
/// Reply content of the mass-ban consent flow (<c>BuiltinResponseSlots.MassBan.cs</c>). A ban request in somebody
/// else's channel is a formal moderation notice, so every tone shares one plain, professional text; a channel can
/// still override it per slot.
/// </summary>
public static partial class ToneTemplateCatalog
{
    private static void AddMassBanSlots(Dictionary<(string, string), SlotEntry> catalog)
    {
        AddFormal(
            catalog,
            BuiltinResponseSlots.Allow.Key,
            BuiltinResponseSlots.Allow.Usage,
            ["prefix"],
            "Usage: {prefix}allow massban"
        );
        AddFormal(
            catalog,
            BuiltinResponseSlots.Allow.Key,
            BuiltinResponseSlots.Allow.NothingPending,
            [],
            "There is no mass ban waiting for approval in this channel."
        );
        AddFormal(
            catalog,
            BuiltinResponseSlots.Allow.Key,
            BuiltinResponseSlots.Allow.Approved,
            ["massban.count"],
            "Approved. {massban.count} accounts will be restricted now."
        );

        AddFormal(
            catalog,
            BuiltinResponseSlots.Disallow.Key,
            BuiltinResponseSlots.Disallow.Usage,
            ["prefix"],
            "Usage: {prefix}disallow massban"
        );
        AddFormal(
            catalog,
            BuiltinResponseSlots.Disallow.Key,
            BuiltinResponseSlots.Disallow.NothingPending,
            [],
            "There is no mass ban waiting for approval in this channel."
        );
        AddFormal(
            catalog,
            BuiltinResponseSlots.Disallow.Key,
            BuiltinResponseSlots.Disallow.Declined,
            ["massban.count"],
            "Declined. The {massban.count} accounts will not be restricted in this channel."
        );

        AddFormal(
            catalog,
            BuiltinResponseSlots.MassBan.Key,
            BuiltinResponseSlots.MassBan.Request,
            ["massban.channel", "massban.moderator", "massban.count", "prefix"],
            "@{massban.channel} Moderator {massban.moderator} has asked to restrict {massban.count} accounts "
                + "linked to a bot attack. A restricted account's messages stay hidden until a moderator acts. "
                + "Because the stream is live, no action has been taken yet. The broadcaster, a lead moderator or an "
                + "editor can type {prefix}allow massban to restrict them now, or {prefix}disallow massban to "
                + "decline. Without a response, they are restricted when the stream ends."
        );
        AddFormal(
            catalog,
            BuiltinResponseSlots.MassBan.Key,
            BuiltinResponseSlots.MassBan.StartedRestrict,
            ["massban.channel", "massban.moderator", "massban.count"],
            "@{massban.channel} Moderator {massban.moderator} has started to restrict {massban.count} accounts "
                + "in this channel. A restricted account's messages stay hidden until a moderator acts. No approval "
                + "is needed here."
        );
        AddFormal(
            catalog,
            BuiltinResponseSlots.MassBan.Key,
            BuiltinResponseSlots.MassBan.CompletedRestrict,
            ["massban.banned", "massban.count"],
            "Restrict complete: {massban.banned} of {massban.count} accounts restricted."
        );
        AddFormal(
            catalog,
            BuiltinResponseSlots.MassBan.Key,
            BuiltinResponseSlots.MassBan.RestrictGrantMissing,
            ["massban.moderator", "massban.count"],
            "@{massban.moderator} The mass ban could not restrict anyone in {massban.count} other channels: the "
                + "Twitch permission to restrict accounts is missing. Grant it again on the dashboard, where it is "
                + "listed under missing permissions."
        );
        AddFormal(
            catalog,
            BuiltinResponseSlots.MassBan.Key,
            BuiltinResponseSlots.MassBan.Started,
            ["massban.channel", "massban.moderator", "massban.count"],
            "@{massban.channel} Moderator {massban.moderator} has started a ban of {massban.count} accounts in "
                + "this channel. No approval is needed here."
        );
        AddFormal(
            catalog,
            BuiltinResponseSlots.MassBan.Key,
            BuiltinResponseSlots.MassBan.Completed,
            ["massban.banned", "massban.count"],
            "Mass ban complete: {massban.banned} of {massban.count} accounts banned."
        );
    }

    private static void AddMassBanSamples(Dictionary<string, string> samples)
    {
        samples["massban.channel"] = "StreamerName";
        samples["massban.moderator"] = "HelpfulMod";
        samples["massban.count"] = "120";
        samples["massban.banned"] = "118";
    }

    private static void AddFormal(
        Dictionary<(string, string), SlotEntry> catalog,
        string builtinKey,
        string slot,
        string[] variables,
        string text
    ) =>
        Add(
            catalog,
            builtinKey,
            slot,
            variables: variables,
            informative: [text],
            friendly: [text],
            sassy: [text],
            hype: [text],
            chill: [text]
        );
}
