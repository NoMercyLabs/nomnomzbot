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

using NomNomzBot.Domain.Platform;

namespace NomNomzBot.Domain.Widgets.Events;

/// <summary>
/// The overlay key of a channel was replaced, and with it the token of every widget of that channel. Raised once
/// per new key. Carries no token, so no secret travels on the event bus. Every overlay page that is open on an
/// old address must close.
/// </summary>
public sealed class ChannelOverlayTokenRotatedEvent : DomainEventBase;
