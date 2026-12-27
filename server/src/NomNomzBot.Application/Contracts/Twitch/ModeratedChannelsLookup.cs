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
using NomNomzBot.Application.Identity.Services;

namespace NomNomzBot.Application.Contracts.Twitch;

/// <summary>Which Twitch channels a person moderates, whether they have a channel of their own or not.</summary>
public static class ModeratedChannelsLookup
{
    /// <summary>
    /// Asks Twitch with the grant of the person's own channel. Without such a channel, or when its grant does not
    /// work (a Kick or YouTube channel has none), it asks with the person's own grant. Empty when neither works.
    /// </summary>
    public static async Task<IReadOnlyList<TwitchModeratedChannel>> ModeratedChannelsOfAsync(
        this ITwitchModeratorsApi moderators,
        Guid personId,
        IChannelAccessService channelAccess,
        CancellationToken cancellationToken
    )
    {
        Guid ownChannelId = await channelAccess.ResolveOwnChannelAsync(
            personId.ToString(),
            cancellationToken
        );
        if (ownChannelId != Guid.Empty)
        {
            Result<TwitchPage<TwitchModeratedChannel>> asChannel =
                await moderators.GetModeratedChannelsAsync(ownChannelId, new(), cancellationToken);
            if (asChannel.IsSuccess)
                return asChannel.Value.Items;
        }

        Result<TwitchPage<TwitchModeratedChannel>> asPerson =
            await moderators.GetModeratedChannelsAsPersonAsync(personId, new(), cancellationToken);
        return asPerson.IsSuccess ? asPerson.Value.Items : [];
    }
}
