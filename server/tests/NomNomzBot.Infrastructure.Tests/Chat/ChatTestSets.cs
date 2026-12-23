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

using Microsoft.Extensions.Caching.Memory;
using NomNomzBot.Application.Abstractions.Caching;
using NomNomzBot.Infrastructure.Chat;

namespace NomNomzBot.Infrastructure.Tests.Chat;

/// <summary>The real <see cref="ChatSharedSetCache"/> over a test's own cache.</summary>
internal static class ChatTestSets
{
    public static ChatSharedSetCache Over(ICacheService cache, TimeProvider? clock = null) =>
        new(cache, new MemoryCache(new MemoryCacheOptions()), clock ?? TimeProvider.System);
}
