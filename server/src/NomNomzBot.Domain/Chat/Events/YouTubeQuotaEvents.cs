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

namespace NomNomzBot.Domain.Chat.Events;

/// <summary>
/// Google refused a YouTube read for this channel because the daily API quota is used up. YouTube chat,
/// commands and events pause until Google resets the quota. Published once per outage, so the
/// action-required inbox can tell the streamer without a flood.
/// </summary>
public sealed class YouTubeQuotaExhaustedEvent : DomainEventBase;

/// <summary>
/// A YouTube read worked again after a <see cref="YouTubeQuotaExhaustedEvent"/>. Published once, on the first
/// success, so the inbox item clears by itself.
/// </summary>
public sealed class YouTubeQuotaRestoredEvent : DomainEventBase;
