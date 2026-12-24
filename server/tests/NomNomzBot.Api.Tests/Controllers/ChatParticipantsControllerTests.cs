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

using System.Reflection;
using FluentAssertions;
using NomNomzBot.Api.Authorization;
using NomNomzBot.Api.Controllers.V1;

namespace NomNomzBot.Api.Tests.Controllers;

public sealed class ChatParticipantsControllerTests
{
    // The list names people who said nothing, so it must stay behind the moderator-level community read.
    [Fact]
    public void Only_someone_who_may_read_the_community_gets_the_list()
    {
        RequireActionAttribute? gate = typeof(ChatParticipantsController)
            .GetMethod(nameof(ChatParticipantsController.GetChatters))!
            .GetCustomAttribute<RequireActionAttribute>();

        gate!.ActionKey.Should().Be("community:read");
    }
}
