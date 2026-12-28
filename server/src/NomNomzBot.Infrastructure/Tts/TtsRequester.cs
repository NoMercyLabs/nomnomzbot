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

namespace NomNomzBot.Infrastructure.Tts;

/// <summary>
/// Who asked for a spoken line, and in which chat. The id is a person only together with its platform, because
/// two platforms can hand out the same number. No chat means the channel that speaks the line.
/// </summary>
internal readonly record struct TtsRequester(
    string UserId,
    string Platform,
    Guid? OriginChannelId = null
);
