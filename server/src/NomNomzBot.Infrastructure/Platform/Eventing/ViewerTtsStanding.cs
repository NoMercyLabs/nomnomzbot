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

using Microsoft.EntityFrameworkCore;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Infrastructure.Identity;

namespace NomNomzBot.Infrastructure.Platform.Eventing;

/// <summary>
/// The TTS standing of a viewer in a channel, the string a speak request is checked at: "broadcaster" when there
/// is no viewer or the viewer owns the channel, "viewer" for an unknown user, otherwise their standing there.
/// </summary>
internal static class ViewerTtsStanding
{
    public static async Task<string> OfAsync(
        IApplicationDbContext db,
        Guid broadcasterId,
        string viewerPlatform,
        string? viewerPlatformUserId,
        CancellationToken ct
    )
    {
        if (string.IsNullOrWhiteSpace(viewerPlatformUserId))
            return "broadcaster";

        Guid? viewerId = await db.UsersOnPlatform(viewerPlatform, viewerPlatformUserId)
            .AsNoTracking()
            .Select(u => (Guid?)u.Id)
            .FirstOrDefaultAsync(ct);
        if (viewerId is null)
            return "viewer";

        bool isOwner = await db.Channels.AnyAsync(
            c => c.Id == broadcasterId && c.OwnerUserId == viewerId,
            ct
        );
        if (isOwner)
            return "broadcaster";

        CommunityStanding standing = await db
            .ChannelCommunityStandings.AsNoTracking()
            .Where(s => s.BroadcasterId == broadcasterId && s.UserId == viewerId)
            .Select(s => s.Standing)
            .FirstOrDefaultAsync(ct);
        return standing switch
        {
            CommunityStanding.Subscriber => "subscriber",
            CommunityStanding.Vip => "vip",
            CommunityStanding.Artist => "artist",
            CommunityStanding.Moderator => "moderator",
            _ => "viewer",
        };
    }
}
