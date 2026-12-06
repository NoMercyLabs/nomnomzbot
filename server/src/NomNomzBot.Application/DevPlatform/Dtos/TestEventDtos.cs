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

namespace NomNomzBot.Application.DevPlatform.Dtos;

/// <summary>
/// One event type in the test-event library (<c>GET test-events</c>).
/// </summary>
/// <param name="EventType">The catalog wire name, for example <c>stream.raid</c>.</param>
/// <param name="Category">One of <c>chat</c>, <c>community</c>, <c>money</c>, <c>moderation</c>, <c>stream</c>, <c>custom</c>, <c>other</c>.</param>
/// <param name="Platform">The platform that delivers the event: <c>twitch</c>, <c>discord</c>, <c>youtube</c>, <c>kick</c> or <c>bot</c> (raised by the bot itself).</param>
/// <param name="LabelKey">The translation key of the event's name.</param>
/// <param name="Variants">The named samples. The first is always <c>default</c>.</param>
public sealed record TestEventEntryDto(
    string EventType,
    string Category,
    string Platform,
    string LabelKey,
    IReadOnlyList<TestEventVariantDto> Variants
);

/// <summary>One named sample of an event: the official sample with named field changes.</summary>
/// <param name="Id">Stable within the event type.</param>
/// <param name="LabelKey">The translation key of the variant's name.</param>
/// <param name="PayloadJson">The domain event as the JSON a script receives.</param>
public sealed record TestEventVariantDto(string Id, string LabelKey, string PayloadJson);
