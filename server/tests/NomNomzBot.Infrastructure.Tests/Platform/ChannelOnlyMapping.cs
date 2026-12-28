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
using NomNomzBot.Domain.Identity.Entities;

namespace NomNomzBot.Infrastructure.Tests.Platform;

/// <summary>
/// Maps the channels without anything they link to, for a small test context whose service only asks which main
/// channel a channel belongs to.
/// </summary>
internal static class ChannelOnlyMapping
{
    public static void MapChannelOnly(this ModelBuilder model) =>
        model.Entity<Channel>(channel =>
        {
            channel.HasKey(row => row.Id);
            channel.Ignore(row => row.Tags);
            channel.Ignore(row => row.ContentLabels);
            channel.Ignore(row => row.User);
            channel.Ignore(row => row.Moderators);
            channel.Ignore(row => row.Streams);
            channel.Ignore(row => row.Events);
        });
}
