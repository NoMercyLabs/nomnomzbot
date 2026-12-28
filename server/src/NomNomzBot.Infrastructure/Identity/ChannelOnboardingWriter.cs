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

using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Domain.Identity.Entities;

namespace NomNomzBot.Infrastructure.Identity;

/// <summary>
/// The one place a channel becomes installed. The owner's sign-in, the explicit onboard endpoint and the
/// startup backfill all call this, so a brand-new channel and a moderator-mode tenant whose owner finally
/// signs in end up in the same state: onboarded, a join time, and the channel's base
/// <see cref="PlatformConnection"/> (D1). Writes stay TRACKED for the caller's own <c>SaveChanges</c>.
/// Only the channel's OWNER may trigger this; callers enforce that.
/// </summary>
internal static class ChannelOnboardingWriter
{
    public static async Task OnboardAsync(
        IApplicationDbContext db,
        Channel channel,
        string displayName,
        DateTime now,
        CancellationToken cancellationToken
    )
    {
        channel.IsOnboarded = true;
        channel.BotJoinedAt ??= now;

        await ChannelConnectionWriter.SetDisplayNameAsync(
            db,
            channel,
            displayName,
            now,
            cancellationToken
        );
    }
}
