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

namespace NomNomzBot.Infrastructure.Moderation;

/// <summary>
/// The <c>Records</c> kinds whose <c>UserId</c> is the staff member who acted, not the person the row belongs to.
/// An erasure keeps these rows without that member, so a new kind must join <see cref="All"/>.
/// </summary>
internal static class StaffRecordTypes
{
    public const string Rule = "moderation_rule";
    public const string RuleAction = "moderation_rule_action";
    public const string Note = "user_note";
    public const string CommandAction = "command_action";

    public static readonly string[] All =
    [
        ChatAuditActionData.RecordType,
        ModerationActionRecord.RecordType,
        Rule,
        RuleAction,
        CommandAction,
        Note,
    ];
}
