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

using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Moderation.Dtos;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Infrastructure.Identity;

namespace NomNomzBot.Infrastructure.Moderation;

/// <summary>
/// The shape of one <c>moderation_action</c> row's JSON payload — what the dashboard's action log, the
/// banned-viewers list and the user-context card read back.
/// </summary>
internal sealed class ModerationActionData
{
    public string Action { get; set; } = string.Empty;
    public string? TargetUserId { get; set; }
    public string? Provider { get; set; }
    public string? TargetUsername { get; set; }
    public string? Reason { get; set; }
    public int? DurationSeconds { get; set; }
}

/// <summary>
/// Writes the one <c>moderation_action</c> row every moderation action leaves in the mod log. The dashboard
/// (<c>ModerationService</c>) and the pipeline actions on a non-Twitch tenant share this single writer, so a
/// ban looks the same in the log whichever surface issued it. Call it only AFTER the platform accepted the
/// action — a row for an action that was only attempted is a fake the dashboard then displays.
/// </summary>
internal static class ModerationActionRecord
{
    public const string RecordType = "moderation_action";

    public static async Task<Result<ModerationActionResult>> WriteAsync(
        IApplicationDbContext db,
        Guid tenantId,
        string action,
        string platform,
        string targetUserId,
        string? reason,
        int? durationSeconds,
        string? moderatorId,
        CancellationToken cancellationToken
    )
    {
        bool channelExists = await db.Channels.AnyAsync(c => c.Id == tenantId, cancellationToken);
        if (!channelExists)
            return Errors.ChannelNotFound<ModerationActionResult>(tenantId.ToString());

        User? targetUser = await db.UsersOnPlatform(platform, targetUserId)
            .FirstOrDefaultAsync(cancellationToken);

        ModerationActionData actionData = new()
        {
            Action = action,
            TargetUserId = targetUserId,
            Provider = platform,
            TargetUsername = targetUser?.Username,
            Reason = reason,
            DurationSeconds = durationSeconds,
        };

        db.Records.Add(
            new()
            {
                BroadcasterId = tenantId,
                RecordType = RecordType,
                Data = JsonSerializer.Serialize(actionData),
                UserId = moderatorId ?? tenantId.ToString(),
            }
        );
        await db.SaveChangesAsync(cancellationToken);

        return Result.Success(new ModerationActionResult(true, $"{action} applied successfully."));
    }
}
