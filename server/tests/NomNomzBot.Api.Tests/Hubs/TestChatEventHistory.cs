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

using NomNomzBot.Api.Hubs;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Moderation.Services;
using NSubstitute;

namespace NomNomzBot.Api.Tests.Hubs;

/// <summary>The chat event history over a test database, with nothing held and no known viewers unless given.</summary>
internal static class TestChatEventHistory
{
    public static ChatEventHistory On(
        IApplicationDbContext db,
        IHeldTextService? heldText = null,
        IHubUserEnricher? enricher = null
    ) =>
        new(
            db,
            heldText ?? Substitute.For<IHeldTextService>(),
            enricher ?? Substitute.For<IHubUserEnricher>()
        );
}
