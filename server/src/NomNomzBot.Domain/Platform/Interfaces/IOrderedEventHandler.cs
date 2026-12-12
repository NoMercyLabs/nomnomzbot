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

namespace NomNomzBot.Domain.Platform.Interfaces;

/// <summary>
/// A handler that must run before or after the others for the same event. The event bus runs handlers in
/// ascending <see cref="Order"/>; a handler without this interface has order 0, and equal orders keep their
/// registration order. Use a negative order to run first (for example a filter that decides whether later
/// handlers act at all).
/// </summary>
public interface IOrderedEventHandler
{
    int Order { get; }
}
