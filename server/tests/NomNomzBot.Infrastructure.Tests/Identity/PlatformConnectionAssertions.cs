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

using FluentAssertions;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Infrastructure.Identity;

namespace NomNomzBot.Infrastructure.Tests.Identity;

/// <summary>What a complete platform connection holds, for the tests of its writer and of its migration.</summary>
internal static class PlatformConnectionAssertions
{
    public static void ShouldHoldTheColumnsOf(this PlatformConnection connection, Channel channel)
    {
        connection.Login.Should().Be(channel.Name);
        foreach (string column in ChannelConnectionWriter.CopiedColumns)
            ColumnOf(connection, column)
                .Should()
                .BeEquivalentTo(ColumnOf(channel, column), "{0} is copied", column);
    }

    /// <summary>The connection of a main channel, or of a second channel on one platform.</summary>
    public static void ShouldStandAlone(this PlatformConnection connection, Guid channelId)
    {
        connection.ChannelId.Should().Be(channelId);
        connection.FormerChannelId.Should().BeNull();
        connection.IsPrimary.Should().BeTrue();
    }

    public static void ShouldBeLinked(
        this PlatformConnection connection,
        Guid mainChannelId,
        Guid ownChannelId
    )
    {
        connection.ChannelId.Should().Be(mainChannelId);
        connection.FormerChannelId.Should().Be(ownChannelId);
        connection.IsPrimary.Should().BeFalse();
    }

    public static object? ColumnOf(object row, string column) =>
        row.GetType().GetProperty(column)!.GetValue(row);
}
