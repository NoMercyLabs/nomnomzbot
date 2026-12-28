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
using NomNomzBot.Application.Contracts.Twitch;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Identity;

/// <summary>
/// Twitch knows an account for every id and every name, as the real one mostly does. So a test that hands it a
/// person from another platform always finds a stranger, and only "Twitch was not asked" is safe.
/// An id answers with the login <see cref="LoginFoundById"/>, a name with the id <see cref="IdFoundByName"/>.
/// </summary>
internal static class EveryNameTwitchDirectory
{
    public const string IdFoundByName = "9999";
    public const string LoginFoundById = "found_by_id";

    public static ITwitchUsersApi Create()
    {
        ITwitchUsersApi users = Substitute.For<ITwitchUsersApi>();
        users
            .GetUsersByIdsAsync(Arg.Any<IReadOnlyList<string>>(), Arg.Any<CancellationToken>())
            .Returns(call => Found(call.Arg<IReadOnlyList<string>>()[0], LoginFoundById));
        users
            .GetUsersByLoginsAsync(Arg.Any<IReadOnlyList<string>>(), Arg.Any<CancellationToken>())
            .Returns(call => Found(IdFoundByName, call.Arg<IReadOnlyList<string>>()[0]));
        return users;
    }

    public static TwitchUser Account(string id, string login) =>
        new(
            Id: id,
            Login: login,
            DisplayName: login,
            Type: "",
            BroadcasterType: "",
            Description: "",
            ProfileImageUrl: "",
            OfflineImageUrl: "",
            ViewCount: 0,
            CreatedAt: DateTimeOffset.UnixEpoch
        );

    private static Result<IReadOnlyList<TwitchUser>> Found(string id, string login) =>
        Result.Success<IReadOnlyList<TwitchUser>>([Account(id, login)]);
}
